using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System.Globalization;
using Windows.Foundation;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private const double PlotAxisLeft = 70;
    private const double PlotAxisRight = 23;

    private static SolidColorBrush DemandSeriesColor(int index)
    {
        (byte R, byte G, byte B)[] palette =
        [
            (23, 100, 180), (181, 75, 10), (13, 125, 101), (129, 76, 154),
            (157, 51, 91), (96, 108, 18), (42, 76, 142), (126, 92, 61)
        ];
        if (index < palette.Length)
        {
            var color = palette[index];
            return Brush(color.R, color.G, color.B);
        }

        var hue = index * 2.399963229728653;
        byte Channel(double phase) => (byte)(105 + 75 * Math.Cos(hue + phase));
        return Brush(Channel(0), Channel(2.094395102), Channel(4.188790205));
    }

    private static SolidColorBrush DemandCumulativeColor() => Brush(103, 47, 146);

    private static double DemandAxisMaximum(double max, int ticks)
    {
        if (max == 0)
            return ticks;
        var roughStep = max / ticks;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(roughStep)));
        var ratio = roughStep / magnitude;
        var step = (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 2.5 ? 2.5 : ratio <= 5 ? 5 : 10) * magnitude;
        var upper = ticks * step;
        return upper > 0 && double.IsFinite(upper) ? upper : max;
    }

    private enum CapacityPeriodBand { None, Closed, Unlimited }

    private static void RenderDemandChart(Canvas canvas, int first, int count,
        (string Name, SolidColorBrush Color, double[] Values)[] series, bool grouped, bool showLabels, bool stacked = false, string axisTitle = "Quantité demandée (unités)",
        double? scaleMaximum = null, double[]? runningTotals = null, double? runningAxisMaximum = null, bool showRunningLabels = false,
        IReadOnlyList<Func<int, Task>?>? segmentActions = null, int? highlightedPeriod = null, string? pointUnit = "unités", string pointActionVerb = "Voir le détail", bool sparsePeriodLabels = false, Func<int, Task>? selectPeriod = null, Action<int, int>? dragRange = null,
        IReadOnlyList<CapacityPeriodBand>? capacityBands = null,
        Func<int, int, (Brush Color, string Label)?>? pointAlert = null, bool signedAxis = false, string? pointLabelFormat = null, string? axisTitleEnglish = null)
    {
        canvas.Children.Clear();
        var width = canvas.ActualWidth;
        if (width < 160)
            return;

        const double left = PlotAxisLeft;
        const double top = 47;
        const double bottom = 193;
        var right = width - (runningTotals is null ? PlotAxisRight : 67);
        var periodWidth = (right - left) / count;
        var foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        var grid = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];
        var max = scaleMaximum ?? (stacked
            ? Enumerable.Range(0, count).Max(index => series.Sum(line => double.IsFinite(line.Values[index]) ? line.Values[index] : 0))
            : series.SelectMany(line => line.Values).Where(double.IsFinite).DefaultIfEmpty().Max());
        var tickCount = scaleMaximum.HasValue ? 5 : 4;
        var upper = DemandAxisMaximum(max, tickCount);
        var minimum = signedAxis ? series.SelectMany(line => line.Values).Where(double.IsFinite).DefaultIfEmpty().Min() : 0;
        var lower = minimum < 0 ? -DemandAxisMaximum(-minimum, tickCount) : 0;
        var span = upper - lower;
        var culture = CultureInfo.CurrentCulture;

        if (highlightedPeriod is int chartPeriod && chartPeriod >= first && chartPeriod < first + count)
        {
            var band = new Border
            {
                Width = periodWidth, Height = bottom - top, Background = Brush(232, 243, 253),
                CornerRadius = new CornerRadius(4), IsHitTestVisible = false
            };
            Canvas.SetLeft(band, left + (chartPeriod - first) * periodWidth);
            Canvas.SetTop(band, top);
            canvas.Children.Add(band);
        }
        if (capacityBands is not null)
        {
            for (var index = 0; index < count; index++)
            {
                var state = capacityBands[index];
                if (state == CapacityPeriodBand.None)
                    continue;
                var unlimited = state == CapacityPeriodBand.Unlimited;
                var stripe = new Border
                {
                    Width = periodWidth, Height = bottom - top,
                    Background = unlimited ? Brush(210, 240, 224) : Brush(226, 231, 237),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(stripe, left + index * periodWidth);
                Canvas.SetTop(stripe, top);
                canvas.Children.Add(stripe);
                if (periodWidth >= 24)
                    Text(unlimited ? "∞" : "⛔", left + index * periodWidth, pointAlert is null ? top + 7 : bottom - 25, periodWidth,
                        TextAlignment.Center, unlimited ? Brush(10, 92, 60) : Brush(52, 62, 77));
            }
        }

        var axisLabel = Text(axisTitle, 0, 1);
        if (axisTitleEnglish is not null)
            UiLanguage.Attach(axisLabel, TextBlock.TextProperty, axisTitle, axisTitleEnglish);
        for (var tick = 0; tick <= tickCount; tick++)
        {
            var fraction = (double)tick / tickCount;
            var y = bottom - (bottom - top) * fraction;
            Rule(left, y, right, y, tick == 0 ? foreground : grid);
            Text((lower + span * fraction).ToString("G5", culture), 0, y - 9, left - 9, TextAlignment.Right);
        }
        if (lower < 0)
        {
            var zeroY = bottom - (bottom - top) * (-lower / span);
            Rule(left, zeroY, right, zeroY, foreground);
        }
        Rule(left, top, left, bottom, foreground);
        var labelStep = sparsePeriodLabels ? Math.Max(1, (int)Math.Ceiling(28 / periodWidth)) : 1;
        var labelWidth = sparsePeriodLabels ? Math.Max(24, periodWidth) : periodWidth;
        for (var index = 0; index < count; index++)
        {
            if (labelStep > 1 && index != 0 && index != count - 1 &&
                (index % labelStep != 0 || count - 1 - index < labelStep))
                continue;
            Text((first + index + 1).ToString(culture), left + (index + 0.5) * periodWidth - labelWidth / 2,
                bottom + 6, labelWidth, TextAlignment.Center);
        }
        Text("Période", left, bottom + 25, right - left, TextAlignment.Center);

        if (series.Length == 0)
            Text("Sélectionnez un article dans la légende.", left, 90, right - left, TextAlignment.Center);

        var barSlot = Math.Min(36, periodWidth * 0.76 / Math.Max(1, series.Length));
        var labelBounds = new List<Rect>();
        var outsideStackLabels = new List<(Point Position, double Value, Brush Color, Func<Task>? Open, string Name)>();
        var stackedValues = new double[count];
        for (var seriesIndex = 0; seriesIndex < series.Length; seriesIndex++)
        {
            var line = series[seriesIndex];
            Point? previous = null;
            var points = new List<(Point Position, double Value, int Period, double Height)>();
            for (var index = 0; index < count; index++)
            {
                var amount = line.Values[index];
                if (!double.IsFinite(amount))
                {
                    previous = null;
                    continue;
                }
                var offset = grouped && !stacked ? (seriesIndex - (series.Length - 1) / 2.0) * barSlot : 0;
                if (stacked)
                    stackedValues[index] += amount;
                var barHeight = (bottom - top) * (amount / upper);
                var y = bottom - (bottom - top) * (((stacked ? stackedValues[index] : amount) - lower) / span);
                var point = new Point(left + (index + 0.5) * periodWidth + offset, y);
                if (!grouped && previous is Point from)
                    Rule(from.X, from.Y, point.X, point.Y, line.Color, 2.5);
                previous = point;
                points.Add((point, amount, first + index + 1, barHeight));
            }

            foreach (var (position, value, period, barHeight) in points)
            {
                Shape mark = grouped ? new Rectangle
                {
                    Width = stacked ? Math.Min(58, periodWidth * 0.72) : barSlot * 0.84, Height = barHeight,
                    RadiusX = stacked ? 0 : 2, RadiusY = stacked ? 0 : 2, Fill = line.Color
                } : new Ellipse { Width = 8, Height = 8, Fill = line.Color };
                var alert = pointAlert?.Invoke(seriesIndex, period);
                if (alert is { } warning)
                {
                    mark.Fill = warning.Color;
                    mark.Width = mark.Height = 12;
                    Canvas.SetZIndex(mark, 2);
                    mark.IsHitTestVisible = false;
                    var label = new TextBlock
                    {
                        Text = warning.Label, Foreground = warning.Color,
                        FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Width = periodWidth, TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false
                    };
                    Canvas.SetLeft(label, position.X - periodWidth / 2);
                    Canvas.SetTop(label, position.Y - 25);
                    Canvas.SetZIndex(label, 2);
                    canvas.Children.Add(label);
                }
                var quantity = value.ToString("G", culture);
                var detail = $"{line.Name} · Période {period} · {quantity}{(pointUnit is null ? "" : $" {pointUnit}")}";
                var englishUnit = pointUnit == "unités" ? "units" : pointUnit;
                var detailEnglish = $"{line.Name} · Period {period} · {quantity}{(englishUnit is null ? "" : $" {englishUnit}")}";
                if (alert is { } pointWarning)
                {
                    detail += $" · Surcharge {pointWarning.Label}";
                    detailEnglish += $" · Overload {pointWarning.Label}";
                }
                UiLanguage.Attach(mark, ToolTipService.ToolTipProperty, detail, detailEnglish);
                UiLanguage.Attach(mark, AutomationProperties.NameProperty, detail, detailEnglish);
                Canvas.SetLeft(mark, position.X - mark.Width / 2);
                Canvas.SetTop(mark, grouped ? position.Y : position.Y - mark.Height / 2);
                canvas.Children.Add(mark);
                var actionName = $"Voir le détail · {line.Name} · période {period}";
                var action = selectPeriod is null ? segmentActions?[seriesIndex] : null;
                Func<Task>? open = action is null ? null : () => action(period - 1);
                if (!grouped && open is not null)
                {
                    var hit = SegmentButton(open, $"{pointActionVerb} · {detail}");
                    hit.Width = Math.Min(34, periodWidth);
                    hit.Height = 32;
                    var actionEnglish = pointActionVerb == "Voir le détail" ? "View details" : pointActionVerb;
                    UiLanguage.Attach(hit, ToolTipService.ToolTipProperty, $"{detail} · {pointActionVerb}", $"{detailEnglish} · {actionEnglish}");
                    UiLanguage.Attach(hit, AutomationProperties.NameProperty, $"{pointActionVerb} · {detail}", $"{actionEnglish} · {detailEnglish}");
                    Canvas.SetLeft(hit, position.X - hit.Width / 2);
                    Canvas.SetTop(hit, position.Y - hit.Height / 2);
                    Canvas.SetZIndex(hit, 1);
                    canvas.Children.Add(hit);
                }
                if (grouped && stacked && barHeight > 0 && open is not null)
                {
                    var hit = SegmentButton(open, actionName);
                    hit.Width = mark.Width;
                    var thinBaseline = seriesIndex == 0 && barHeight < 4;
                    hit.Height = thinBaseline ? 8 : mark.Height;
                    UiLanguage.Attach(hit, ToolTipService.ToolTipProperty, $"{detail} · Voir le détail", $"{detailEnglish} · View details");
                    UiLanguage.Attach(hit, AutomationProperties.NameProperty, actionName, $"View details · {line.Name} · period {period}");
                    Canvas.SetLeft(hit, position.X - hit.Width / 2);
                    Canvas.SetTop(hit, thinBaseline ? position.Y - 2 : position.Y);
                    if (thinBaseline)
                        Canvas.SetZIndex(hit, 1);
                    canvas.Children.Add(hit);
                }
                if (!showLabels || (stacked && value == 0))
                    continue;
                if (!stacked)
                    AddQuantityLabel(position, value, line.Color);
                else if (!AddStackLabel(position, mark.Width, barHeight, value))
                    outsideStackLabels.Add((new Point(position.X + mark.Width / 2 + 12, position.Y + barHeight / 2 + 11),
                        value, line.Color, open, actionName));
            }
        }

        if (selectPeriod is not null)
        {
            for (var index = 0; index < count; index++)
            {
                var period = first + index;
                var name = $"Sélectionner la période {period + 1}";
                var hit = SegmentButton(() => selectPeriod(period), name);
                hit.Tag = period;
                hit.Width = periodWidth;
                hit.Height = bottom - top + 28;
                ToolTipService.SetToolTip(hit, name);
                Canvas.SetLeft(hit, left + index * periodWidth);
                Canvas.SetTop(hit, top);
                Canvas.SetZIndex(hit, 2);
                canvas.Children.Add(hit);
            }
        }

        if (selectPeriod is not null && dragRange is not null)
            AddRangeGesture(selectPeriod, dragRange);

        if (stacked && showLabels)
            for (var index = 0; index < count; index++)
            {
                if (!series.Any(line => double.IsFinite(line.Values[index])))
                    continue;
                var total = stackedValues[index];
                var position = new Point(left + (index + 0.5) * periodWidth, bottom - (bottom - top) * (total / upper));
                AddQuantityLabel(position, total, foreground);
            }

        foreach (var label in outsideStackLabels)
            AddQuantityLabel(label.Position, label.Value, label.Color, open: label.Open, actionName: label.Name);

        if (runningTotals is not null)
        {
            var accent = DemandCumulativeColor();
            var cumulativeUpper = DemandAxisMaximum(runningAxisMaximum ?? runningTotals[^1], tickCount);
            Text("Cumul depuis la période 1 (unités)", 0, 1, width, TextAlignment.Right, accent);
            Rule(right, top, right, bottom, accent);
            for (var tick = 0; tick <= tickCount; tick++)
            {
                var fraction = (double)tick / tickCount;
                var y = bottom - (bottom - top) * fraction;
                Text((cumulativeUpper * fraction).ToString("G5", culture), right + 8, y - 9, width - right - 8,
                    color: accent);
            }

            Point? preceding = null;
            for (var index = 0; index < count; index++)
            {
                var total = runningTotals[index];
                var position = new Point(left + (index + 0.5) * periodWidth, bottom - (bottom - top) * (total / cumulativeUpper));
                if (preceding is Point from)
                {
                    var segment = new Line
                    {
                        X1 = from.X, Y1 = from.Y, X2 = position.X, Y2 = position.Y, Stroke = accent,
                        StrokeThickness = 2.5, StrokeDashArray = new DoubleCollection { 3, 2 }, IsHitTestVisible = false
                    };
                    Canvas.SetZIndex(segment, 2);
                    canvas.Children.Add(segment);
                }

                var marker = new Ellipse
                {
                    Width = 8, Height = 8, Fill = accent,
                    Stroke = Brush(255, 255, 255), StrokeThickness = 1.5
                };
                var detail = $"Cumul depuis la période 1 · Période {first + index + 1} · {total.ToString("G", culture)} unités";
                var detailEnglish = $"Cumulative from period 1 · Period {first + index + 1} · {total.ToString("G", culture)} units";
                UiLanguage.Attach(marker, AutomationProperties.NameProperty, detail, detailEnglish);
                UiLanguage.Attach(marker, ToolTipService.ToolTipProperty, detail, detailEnglish);
                Canvas.SetLeft(marker, position.X - 4);
                Canvas.SetTop(marker, position.Y - 4);
                Canvas.SetZIndex(marker, 3);
                canvas.Children.Add(marker);
                if (showRunningLabels)
                    AddQuantityLabel(position, total, accent, onCurve: true);
                preceding = position;
            }
        }

        void AddRangeGesture(Func<int, Task> choosePeriod, Action<int, int> chooseRange)
        {
            var highlight = new Border
            {
                Height = bottom - top, Background = Brush(187, 217, 251), Opacity = 0.45,
                IsHitTestVisible = false, Visibility = Visibility.Collapsed
            };
            var caption = new TextBlock
            {
                Foreground = foreground, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextAlignment = TextAlignment.Right, Width = Math.Max(0, right - left),
                IsHitTestVisible = false, Visibility = Visibility.Collapsed
            };
            var gesture = new Border
            {
                Width = right - left, Height = bottom - top + 28,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
            };
            Canvas.SetTop(highlight, top);
            Canvas.SetLeft(caption, left);
            Canvas.SetTop(caption, 23);
            Canvas.SetLeft(gesture, left);
            Canvas.SetTop(gesture, top);
            Canvas.SetZIndex(highlight, 3);
            Canvas.SetZIndex(caption, 3);
            Canvas.SetZIndex(gesture, 4);
            canvas.Children.Add(highlight);
            canvas.Children.Add(caption);
            canvas.Children.Add(gesture);

            uint? pointer = null;
            var start = 0;
            var startX = 0d;
            var dragged = false;
            gesture.PointerPressed += (_, args) =>
            {
                var point = args.GetCurrentPoint(gesture);
                if (pointer.HasValue || !point.Properties.IsLeftButtonPressed || !gesture.CapturePointer(args.Pointer))
                    return;
                pointer = args.Pointer.PointerId;
                startX = point.Position.X;
                start = PeriodAt(startX);
                dragged = false;
                Preview(start);
                args.Handled = true;
            };
            gesture.PointerMoved += (_, args) =>
            {
                if (pointer != args.Pointer.PointerId)
                    return;
                var x = args.GetCurrentPoint(gesture).Position.X;
                dragged |= Math.Abs(x - startX) >= 4;
                Preview(PeriodAt(x));
                args.Handled = true;
            };
            gesture.PointerReleased += async (_, args) =>
            {
                if (pointer != args.Pointer.PointerId)
                    return;
                var end = PeriodAt(args.GetCurrentPoint(gesture).Position.X);
                var selectRange = dragged || start != end;
                ClearPreview();
                gesture.ReleasePointerCapture(args.Pointer);
                args.Handled = true;
                if (selectRange)
                    chooseRange(start, end);
                else
                    await choosePeriod(end);
            };
            gesture.PointerCanceled += (_, args) =>
            {
                if (pointer == args.Pointer.PointerId)
                    ClearPreview();
            };
            gesture.PointerCaptureLost += (_, args) =>
            {
                if (pointer == args.Pointer.PointerId)
                    ClearPreview();
            };

            int PeriodAt(double x) => first + Math.Clamp((int)Math.Floor(x / periodWidth), 0, count - 1);

            void Preview(int period)
            {
                var from = Math.Min(start, period);
                var through = Math.Max(start, period);
                highlight.Width = (through - from + 1) * periodWidth;
                Canvas.SetLeft(highlight, left + (from - first) * periodWidth);
                UiLanguage.Attach(caption, TextBlock.TextProperty,
                    from == through ? $"Période {from + 1}" : $"Périodes {from + 1} à {through + 1}",
                    from == through ? $"Period {from + 1}" : $"Periods {from + 1} to {through + 1}");
                highlight.Visibility = caption.Visibility = Visibility.Visible;
            }

            void ClearPreview()
            {
                pointer = null;
                highlight.Visibility = caption.Visibility = Visibility.Collapsed;
            }
        }

        static Button SegmentButton(Func<Task> open, string name)
        {
            var button = new Button
            {
                MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(button, name);
            button.Click += async (_, _) => await open();
            return button;
        }

        bool AddStackLabel(Point topCenter, double width, double height, double value)
        {
            var label = new TextBlock
            {
                Text = value.ToString("G5", culture), Foreground = Brush(255, 255, 255), FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsHitTestVisible = false
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = label.DesiredSize;
            if (size.Width + 6 > width || size.Height + 4 > height)
                return false;

            var x = topCenter.X - size.Width / 2;
            var y = topCenter.Y + (height - size.Height) / 2;
            labelBounds.Add(new Rect(x - 2, y, size.Width + 4, size.Height));
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, y);
            Canvas.SetZIndex(label, 1);
            canvas.Children.Add(label);
            return true;
        }

        void AddQuantityLabel(Point position, double value, Brush color, bool onCurve = false, Func<Task>? open = null, string actionName = "")
        {
            var label = new TextBlock
            {
                Text = pointLabelFormat is null ? value.ToString(onCurve ? "G12" : "G5", culture)
                    : value.ToString(pointLabelFormat, CultureInfo.GetCultureInfo("fr-FR")), Foreground = color, FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsHitTestVisible = false
            };
            FrameworkElement element = onCurve ? new Border
            {
                Child = label, Background = Brush(249, 243, 255), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4, 1, 4, 1), IsHitTestVisible = false
            } : label;
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = open is null ? element.DesiredSize : new Size(Math.Max(18, element.DesiredSize.Width),
                Math.Max(16, element.DesiredSize.Height));
            var x = Math.Clamp(position.X - size.Width / 2, left, Math.Max(left, right - size.Width));
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var y = position.Y - size.Height - 6 - attempt * size.Height;
                if (onCurve && attempt % 2 == 1)
                    y = position.Y + 6 + (attempt / 2) * size.Height;
                else if (onCurve)
                    y = position.Y - size.Height - 6 - (attempt / 2) * size.Height;
                if (y < 19 || (onCurve && y + size.Height > bottom))
                    continue;
                var bounds = new Rect(x - 2, y, size.Width + 4, size.Height);
                if (labelBounds.Any(other => bounds.Left < other.Right && bounds.Right > other.Left &&
                    bounds.Top < other.Bottom && bounds.Bottom > other.Top))
                    continue;
                labelBounds.Add(bounds);
                if (open is not null)
                {
                    var hit = SegmentButton(open, actionName);
                    hit.Content = element;
                    hit.Width = size.Width;
                    hit.Height = size.Height;
                    ToolTipService.SetToolTip(hit, actionName);
                    element = hit;
                }
                Canvas.SetLeft(element, x);
                Canvas.SetTop(element, y);
                Canvas.SetZIndex(element, onCurve ? 4 : 1);
                canvas.Children.Add(element);
                return;
            }
        }

        void Rule(double x1, double y1, double x2, double y2, Brush stroke, double thickness = 1)
        {
            canvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = stroke, StrokeThickness = thickness, IsHitTestVisible = false
            });
        }

        TextBlock Text(string value, double x, double y, double textWidth = double.NaN, TextAlignment alignment = TextAlignment.Left, Brush? color = null)
        {
            var label = new TextBlock
            {
                Foreground = color ?? foreground, FontSize = 12, Width = textWidth, TextAlignment = alignment
            };
            UiCaptions.Attach(label, TextBlock.TextProperty, value);
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, y);
            canvas.Children.Add(label);
            return label;
        }
    }
}
