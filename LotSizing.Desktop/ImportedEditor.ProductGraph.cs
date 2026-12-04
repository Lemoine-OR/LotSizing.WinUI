using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using LotSizingDataModel.Core;
using LotSizing.Validation;
using LotSizingDataModel.Core.Analysis;
using LotSizingDataModel.Core.LogicalModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Size = Windows.Foundation.Size;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private FrameworkElement BuildProductGraph(int rootId, IReadOnlyDictionary<int, XElement> items, SupplyChain model)
    {
        var analysis = new BillOfMaterialsAnalyzer(model);
        IReadOnlyDictionary<int, long> coefficients;
        try
        {
            coefficients = analysis.GetCumulativeRequirementCoefficients(rootId);
        }
        catch (InvalidOperationException error) when (error.InnerException is OverflowException)
        {
            return UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Le graphe dépasse la capacité de calcul des quantités.", "The graph exceeds the supported quantity range.");
        }

        var layers = analysis.CalculateLevels();
        var children = model.ComponentRequirements.ToLookup(link => link.ParentItemId);
        var parents = model.ComponentRequirements.ToLookup(link => link.ComponentItemId);

        const double cardWidth = 148, cardHeight = 60, rowGap = 49, margin = 12, columnGap = 14, gutter = 70;
        var rows = layers.GroupBy(pair => pair.Value).OrderBy(group => group.Key)
            .Select(group => group.Select(pair => pair.Key).OrderBy(id => parents[id].Count() > 1)
                .ThenByDescending(id => children[id].Any())
                .ThenBy(id => ProductName(items[id]), StringComparer.CurrentCultureIgnoreCase).ToArray()).ToArray();
        // Align each row with its parents before routing the horizontal branch lines.
        var ranks = new Dictionary<int, double>();
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            if (index > 0)
            {
                var sharedRow = row.Any(id => parents[id].Count(link => layers[link.ParentItemId] == index - 1) > 1);
                row = rows[index] = row.OrderBy(id => sharedRow && parents[id].Any(link =>
                    layers[link.ParentItemId] < index - 1) ? 0 : 1).ThenBy(id => ParentRank(id, index)).ToArray();
            }
            for (var position = 0; position < row.Length; position++)
                ranks[row[position]] = (position + .5) / row.Length;
        }

        double ParentRank(int id, int level)
        {
            var adjacent = parents[id].Where(link => layers[link.ParentItemId] == level - 1).ToArray();
            var candidates = adjacent.Length > 0 ? adjacent : parents[id].ToArray();
            return candidates.Length == 0 ? .5 : candidates.Average(link => ranks[link.ParentItemId]);
        }

        var longLinks = model.ComponentRequirements.Count(link => layers[link.ComponentItemId] - layers[link.ParentItemId] > 1);
        var railWidth = longLinks > 0 ? 23 + Math.Min(5, longLinks - 1) * 8 : 0;
        var span = rows.Max(row => row.Length) * (cardWidth + columnGap) - columnGap;
        var boardWidth = Math.Max(545, gutter + span + railWidth + margin);
        var canvas = new Canvas
        {
            Width = boardWidth,
            Height = margin * 2 + rows.Length * cardHeight + (rows.Length - 1) * rowGap,
            Background = Brush(244, 248, 253)
        };
        var points = new Dictionary<int, Point>();
        var startLevel = Math.Max(0, GuidedSupplyNetwork.Id(items[rootId], "billOfMaterialsLevel") ?? 0);
        for (var rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            var top = margin + rowIndex * (cardHeight + rowGap);
            var level = (long)startLevel + rowIndex;
            var heading = new StackPanel { Spacing = 3 };
            heading.Children.Add(new TextBlock { Text = $"Niveau {level}", FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Brush(53, 83, 119) });
            PutAt(heading, margin, top + 15);

            var row = rows[rowIndex];
            var rowSpan = row.Length * (cardWidth + columnGap) - columnGap;
            var left = gutter + (boardWidth - gutter - railWidth - margin - rowSpan) / 2;
            for (var column = 0; column < row.Length; column++)
                points.Add(row[column], new Point(left + column * (cardWidth + columnGap), top));
        }

        var routes = new List<(ComponentRequirement Link, Polyline Line, Polygon Arrow, Border Label, TextBlock Text)>();
        var rightBypass = 0;
        var leftBypass = 0;
        foreach (var link in model.ComponentRequirements)
        {
            var from = points[link.ParentItemId];
            var to = points[link.ComponentItemId];
            var useLeft = to.X + cardWidth / 2 < gutter + (boardWidth - gutter) / 2 - cardWidth / 3;
            var incoming = parents[link.ComponentItemId].OrderBy(item =>
                layers[item.ComponentItemId] - layers[item.ParentItemId] > 1
                    ? useLeft ? double.NegativeInfinity : double.PositiveInfinity
                    : points[item.ParentItemId].X).ToArray();
            var start = new Point(from.X + cardWidth / 2, from.Y + cardHeight);
            var end = new Point(to.X + Port(incoming, link), to.Y);
            var parentRow = rows[layers[link.ParentItemId]];
            var positionInRow = Array.IndexOf(parentRow, link.ParentItemId);
            var branchFraction = parentRow.Length == 1 ? .42
                : .58 - .32 * positionInRow / (parentRow.Length - 1);
            var branchY = start.Y + rowGap * branchFraction;
            PointCollection route;
            Point labelPosition;
            if (layers[link.ComponentItemId] - layers[link.ParentItemId] > 1)
            {
                var side = new Point(useLeft ? from.X : from.X + cardWidth, from.Y + cardHeight / 2);
                var clear = (useLeft ? end.X < side.X - 12 : end.X > side.X + 12) && !points.Any(candidate =>
                {
                    if (candidate.Key == link.ParentItemId || candidate.Key == link.ComponentItemId)
                        return false;

                    var position = candidate.Value;
                    const double clearance = 6;
                    return (side.Y >= position.Y - clearance && side.Y <= position.Y + cardHeight + clearance &&
                            position.X - clearance <= Math.Max(end.X, side.X) && position.X + cardWidth + clearance >= Math.Min(end.X, side.X))
                        || (end.X >= position.X - clearance && end.X <= position.X + cardWidth + clearance &&
                            position.Y - clearance < end.Y && position.Y + cardHeight + clearance > side.Y);
                });
                if (clear)
                {
                    route = new PointCollection { side, new(end.X, side.Y), end };
                    labelPosition = new Point(end.X, side.Y + (end.Y - side.Y) * .5);
                }
                else
                {
                    var rail = useLeft ? gutter - 5 - Math.Min(leftBypass++, 2) * 7
                        : boardWidth - margin - Math.Min(rightBypass++, 5) * 8;
                    var approach = end.Y - rowGap * .25;
                    route = new PointCollection { start, new(start.X, branchY), new(rail, branchY),
                        new(rail, approach), new(end.X, approach), end };
                    labelPosition = new Point(rail, (branchY + approach) / 2);
                }
            }
            else
            {
                route = new PointCollection { start, new(start.X, branchY), new(end.X, branchY), end };
                labelPosition = new Point(end.X, end.Y - 23);
            }

            var line = new Polyline { Points = route, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
            var arrow = new Polygon
            {
                Points = new PointCollection { end, new(end.X - 4, end.Y - 7), new(end.X + 4, end.Y - 7) },
                IsHitTestVisible = false
            };
            var text = new TextBlock { Text = $"×{link.Quantity:N0}", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            var label = new Border
            {
                Child = text, Background = Brush(255, 255, 255), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(3, 0, 3, 1),
                IsHitTestVisible = false, MaxWidth = 56
            };
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            canvas.Children.Add(line);
            canvas.Children.Add(arrow);
            PutAt(label, labelPosition.X - label.DesiredSize.Width / 2, labelPosition.Y - 9);
            routes.Add((link, line, arrow, label, text));
        }

        var cards = new Dictionary<int, Button>();
        var selected = rootId;
        var inspector = new StackPanel { Spacing = 8 };
        var input = new TextBox
        {
            Header = UiLanguage.Text("Quantité à fabriquer", "Production quantity"), Width = 160, HorizontalAlignment = HorizontalAlignment.Left,
            Text = flatProductionQuantities.GetValueOrDefault(rootId, 1).ToString(CultureInfo.CurrentCulture)
        };
        UiLanguage.Attach(input, TextBox.HeaderProperty, "Quantité à fabriquer", "Production quantity");
        UiLanguage.Attach(input, AutomationProperties.NameProperty, "Quantité à fabriquer", "Production quantity");
        NumericInput.Filter(input, NumericInput.NumberKind.Integer);
        input.TextChanged += (_, _) => ShowDetails();
        foreach (var (id, point) in points)
        {
            var item = items[id];
            var title = new TextBlock
            {
                Text = ProductName(item), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis
            };
            var subtitle = new TextBlock
            {
                Text = parents[id].Count() > 1 ? $"{ProductReference(item)} · Partagé" : ProductReference(item),
                FontSize = 10, Foreground = Brush(65, 94, 127), TextTrimming = TextTrimming.CharacterEllipsis
            };
            var content = new Grid { ColumnSpacing = 5 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.Children.Add(BomIllustration(item, 42));
            var labels = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { title, subtitle } };
            Grid.SetColumn(labels, 1);
            content.Children.Add(labels);
            var card = new Button
            {
                Content = content, Width = cardWidth, Height = cardHeight, CornerRadius = new CornerRadius(8),
                Padding = new Thickness(5), HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(card, $"{ProductName(item)} · {ProductReference(item)}");
            ToolTipService.SetToolTip(card, ProductName(item));
            card.Click += (_, _) => Select(id);
            cards.Add(id, card);
            PutAt(card, point.X, point.Y);
            Canvas.SetZIndex(card, 4);
        }

        var graphWindow = new ScrollViewer
        {
            Content = canvas, HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ZoomMode = ZoomMode.Enabled, MinZoomFactor = .65f, MaxZoomFactor = 2,
            MaxWidth = 548,
            Height = Math.Min(canvas.Height + 2, 425)
        };
        var graphFrame = new Border
        {
            Background = Brush(244, 248, 253), BorderBrush = Brush(214, 227, 241),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Child = graphWindow
        };
        var view = new Grid { ColumnSpacing = 11 };
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(235) });
        view.Children.Add(graphFrame);
        var detailCard = InspectorCard(inspector);
        Grid.SetColumn(detailCard, 1);
        view.Children.Add(detailCard);
        Select(rootId);
        var fit = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Ajuster le graphe", "Fit graph");
        fit.Click += (_, _) => Fit();
        graphWindow.Loaded += (_, _) => Fit();
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, fit } };
        return new StackPanel { Spacing = 9, Children = { toolbar, view } };

        void Fit()
        {
            var availableWidth = graphWindow.ViewportWidth;
            var availableHeight = graphWindow.ViewportHeight;
            if (availableWidth <= 0 || availableHeight <= 0)
                return;
            var ratio = Math.Min(availableWidth / canvas.Width, availableHeight / canvas.Height);
            graphWindow.ChangeView(0, 0, (float)Math.Clamp(ratio, .65, 1), disableAnimation: true);
        }

        void Select(int id)
        {
            if (busy)
                return;
            selected = id;
            foreach (var (key, card) in cards)
            {
                card.Background = key == id ? Brush(221, 245, 238) : key == rootId ? Brush(226, 239, 255) : Brush(255, 255, 255);
                card.BorderBrush = key == id ? Brush(10, 120, 103) : Brush(183, 203, 225);
                card.BorderThickness = new Thickness(key == id ? 2 : 1);
            }
            foreach (var (link, line, arrow, label, text) in routes)
            {
                var related = link.ParentItemId == id || link.ComponentItemId == id;
                var color = related ? Brush(10, 120, 103) : Brush(133, 159, 190);
                line.Stroke = arrow.Fill = label.BorderBrush = text.Foreground = color;
                line.StrokeThickness = related ? 3 : 1.7;
                Canvas.SetZIndex(line, related ? 1 : 0);
                Canvas.SetZIndex(arrow, 2);
                Canvas.SetZIndex(label, related ? 3 : 2);
            }
            ShowDetails();
        }

        void ShowDetails()
        {
            var valid = TryQuantity(input.Text, out var count);
            if (valid)
                flatProductionQuantities[rootId] = count;
            var item = items[selected];
            inspector.Children.Clear();
            inspector.Children.Add(BomIllustration(item, 54));
            inspector.Children.Add(new TextBlock { Text = ProductName(item), FontSize = 19, TextWrapping = TextWrapping.Wrap,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            inspector.Children.Add(new TextBlock { Text = ProductReference(item), Foreground = Brush(65, 94, 127) });
            if (valid)
            {
                var total = (BigInteger)PerUnit(selected) * count;
                var meter = new StackPanel { Spacing = 2 };
                meter.Children.Add(new TextBlock { Text = $"{total:N0} unité{(total == 1 ? "" : "s")}", FontSize = 24,
                    Foreground = Brush(8, 105, 92), TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                meter.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty,
                    $"Pour {count:N0} × {ProductName(items[rootId])}", $"For {count:N0} × {ProductName(items[rootId])}"));
                inspector.Children.Add(new Border { Background = Brush(229, 247, 242), Padding = new Thickness(9),
                    CornerRadius = new CornerRadius(7), Child = meter });
            }
            else
                inspector.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Saisissez une quantité entière positive.", "Enter a positive whole number."));

            var incoming = parents[selected].ToArray();
            if (incoming.Length > 0)
            {
                AddHeading("Origine des besoins");
                foreach (var link in incoming)
                {
                    var origin = link.ParentItemId;
                    var contribution = (BigInteger)PerUnit(origin) * link.Quantity;
                    var description = origin == rootId ? $"Directement dans {ProductName(items[origin])}" : $"Via {ProductName(items[origin])}";
                    AddLink(origin, description, valid ? $"{contribution * count:N0} au total · ×{link.Quantity:N0} par parent" : $"×{link.Quantity:N0} par parent");
                }
            }

            var outgoing = children[selected].ToArray();
            if (outgoing.Length > 0)
            {
                AddHeading("Composants directs");
                foreach (var link in outgoing)
                    AddLink(link.ComponentItemId, ProductName(items[link.ComponentItemId]), $"×{link.Quantity:N0} par parent");
            }

            void AddHeading(string text) => inspector.Children.Add(new TextBlock
            {
                Text = text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0)
            });

            void AddLink(int id, string title, string sub)
            {
                var body = new StackPanel
                {
                    Spacing = 2,
                    Children = { new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = sub, FontSize = 11, Foreground = Brush(65, 94, 127), TextWrapping = TextWrapping.Wrap } }
                };
                var button = new Button { Content = body, HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 4, 6, 4) };
                AutomationProperties.SetName(button, $"{title} · {sub}");
                button.Click += (_, _) => Select(id);
                inspector.Children.Add(button);
            }
        }

        long PerUnit(int id) => id == rootId ? 1 : coefficients[id];

        static double Port(ComponentRequirement[] group, ComponentRequirement link) =>
            group.Length <= 1 ? cardWidth / 2 : 34 + (cardWidth - 68) * Array.IndexOf(group, link) / (group.Length - 1);

        void PutAt(FrameworkElement element, double left, double top)
        {
            Canvas.SetLeft(element, left);
            Canvas.SetTop(element, top);
            canvas.Children.Add(element);
        }
    }

    private static FrameworkElement BomIllustration(XElement item, double width)
    {
        // Technical illustrations are illustrative assets for the sample, not article master data.
        var image = ProductName(item) switch
        {
            "Kit Atlas" => "kit",
            "Carte de commande" => "board",
            "Faisceau d’alimentation" => "cable",
            "Connecteur verrouillable" => "connector",
            "Visserie M4" => "hardware",
            "Composant standard" => "insert",
            _ => null
        };
        if (image is null)
            return new Viewbox { Width = width, Height = width, Child = NetworkDiagram.Illustration(LotSizing.Validation.SiteKind.Supplier) };
        return new Image
        {
            Width = width, Height = width, HorizontalAlignment = HorizontalAlignment.Left,
            Source = new BitmapImage(new Uri($"ms-appx:///Assets/BomIllustrations/{image}.png"))
        };
    }
}