using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{

    private static void AddFinanceCellMenu(TextBox input)
    {
        var menu = new MenuFlyout();
        Add("Couper", "Cut", "Ctrl+X", input.CutSelectionToClipboard, () => input.SelectionLength > 0);
        Add("Copier", "Copy", "Ctrl+C", input.CopySelectionToClipboard, () => input.SelectionLength > 0);
        Add("Coller", "Paste", "Ctrl+V", input.PasteFromClipboard, () => input.CanPasteClipboardContent);
        Add("Sélectionner tout", "Select all", "Ctrl+A", input.SelectAll, () => input.Text.Length > 0);
        input.ContextFlyout = menu;

        void Add(string french, string english, string shortcut, Action action, Func<bool> enabled)
        {
            var item = new MenuFlyoutItem { KeyboardAcceleratorTextOverride = shortcut };
            menu.Opening += (_, _) =>
            {
                item.Text = UiLanguage.Text(french, english);
                item.IsEnabled = enabled();
            };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private Expander CreatePeriodSeries(GuidedInstanceDocument instance, int horizon, Func<bool> isCurrent, XElement owner,
        string memberName, string label, Func<bool>? canEdit = null, string dependency = "", Action? afterApply = null, bool expand = false, bool direct = false, bool signed = false, string? amountAxis = null, string? labelEnglish = null, string? amountAxisEnglish = null)
    {
        const int maximumPageSize = 12;
        var pageSize = maximumPageSize;
        const int overviewSize = 52;
        var body = new StackPanel { Spacing = 8 };
        var expander = new Expander { Header = label, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        if (labelEnglish is not null)
        {
            UiLanguage.Attach(expander, Expander.HeaderProperty, label, labelEnglish);
            UiLanguage.Attach(expander, AutomationProperties.NameProperty, label, labelEnglish);
        }
        else
            AutomationProperties.SetName(expander, label);
        var axis = amountAxis ?? (memberName.EndsWith("Cost", StringComparison.Ordinal) ? "Coût (monnaie du modèle)" :
            memberName.EndsWith("Time", StringComparison.Ordinal) ? "Temps" :
            memberName == "additionalCapacity" ? "Capacité supplémentaire" :
            memberName == "capacityConstraint" ? "Capacité régulière" : "Capacité consommée par unité");
        string[] Pages() => Enumerable.Range(0, (horizon + pageSize - 1) / pageSize)
            .Select(index => UiLanguage.Format("{0} à {1}", "{0} to {1}", index * pageSize + 1, Math.Min((index + 1) * pageSize, horizon))).ToArray();
        var page = UiLanguage.Attach(new ComboBox { ItemsSource = Pages(), SelectedIndex = 0 }, ComboBox.HeaderProperty, "Périodes", "Periods");
        var overview = UiLanguage.Attach(new ToggleButton { IsEnabled = horizon > pageSize,
            VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Vue d’ensemble", "Overview");
        var apply = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Appliquer les valeurs", "Apply values");
        string SeriesTitle() => labelEnglish is null ? UiCaptions.Get(label) : UiLanguage.Text(label, labelEnglish);
        UiLanguage.AttachDynamic(apply, AutomationProperties.NameProperty, () => $"{apply.Content} · {SeriesTitle()}");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        var grid = new ScrollViewer { Content = row, HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var plot = new Canvas { Height = 240 };
        var hint = CapacityText("");
        var status = CapacityText("");
        body.Children.Add(hint);
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { page, overview } });
        body.Children.Add(grid);
        body.Children.Add(InspectorCard(plot));
        body.Children.Add(apply);
        body.Children.Add(status);

        var initial = Array.Empty<string>();
        var draft = Array.Empty<string>();
        var inputs = new Dictionary<int, TextBox>();
        string? snapshot = null;
        var usable = false;
        var absent = false;
        var lengthMismatch = false;
        var importedCellCount = 0;
        var fallback = memberName == "unitCapacityConsumption" ? "1" : "0";
        var highlighted = -1;
        var isCap = memberName == "capacityConstraint";
        UiLanguage.AttachDynamic(hint, TextBlock.TextProperty, DescribeSeries);
        var startingValue = new TextBox { PlaceholderText = "Ex. 120", Width = 110 };
        NumericInput.Filter(startingValue, NumericInput.NumberKind.Decimal);
        var initialize = new Button { Content = UiLanguage.Text("Préremplir toutes les périodes", "Prefill all periods"), IsEnabled = false };
        var initializeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Visibility = Visibility.Collapsed, Children = { startingValue, initialize } };
        body.Children.Insert(1, initializeRow);
        startingValue.TextChanged += (_, _) => initialize.IsEnabled = TryDemandQuantity(startingValue.Text, out _);
        initialize.Click += (_, _) =>
        {
            if (!TryDemandQuantity(startingValue.Text, out var amount))
                return;
            Array.Fill(draft, amount.ToString("R", CultureInfo.CurrentCulture));
            BuildGrid();
        };
        var loaded = false;
        var resizingPages = false;
        var pageLanguage = UiLanguage.Code;
        UiLanguage.AttachDynamic(page, ComboBox.HeaderProperty, () =>
        {
            if (pageLanguage != UiLanguage.Code)
            {
                pageLanguage = UiLanguage.Code;
                var selected = Math.Max(0, page.SelectedIndex);
                resizingPages = true;
                try
                {
                    page.ItemsSource = Pages();
                    page.SelectedIndex = selected;
                }
                finally
                {
                    resizingPages = false;
                }
            }
            return UiLanguage.Text("Périodes", "Periods");
        });
        if (direct)
        {
            grid.SizeChanged += (_, args) =>
            {
                if (args.NewSize.Width < 74)
                    return;
                var capacity = Math.Clamp((int)((args.NewSize.Width + 5) / 79), 1, maximumPageSize);
                if (capacity == pageSize)
                    return;
                var pageStart = Math.Max(page.SelectedIndex, 0) * pageSize;
                var firstVisible = highlighted >= pageStart && highlighted < pageStart + pageSize ? highlighted : pageStart;
                pageSize = capacity;
                resizingPages = true;
                page.ItemsSource = Pages();
                page.SelectedIndex = firstVisible / pageSize;
                resizingPages = false;
                overview.IsEnabled = horizon > pageSize;
                if (usable)
                    BuildGrid();
            };
        }
        expander.Expanding += (_, _) =>
        {
            if (!loaded || draft.SequenceEqual(initial))
                Refresh();
            loaded = true;
            BuildGrid();
        };
        page.SelectionChanged += (_, _) => { if (usable && !resizingPages) BuildGrid(); };
        overview.Click += (_, _) => Draw();
        plot.SizeChanged += (_, _) => Draw();
        apply.Click += (_, _) =>
        {
            if (!isCurrent() || !usable || owner.Document != instance.Root.Document || canEdit?.Invoke() == false ||
                !TryValues(out var values) || (!absent && !lengthMismatch && draft.SequenceEqual(initial)))
                return;

            var series = direct ? owner : owner.Element(memberName);
            if ((!direct && owner.Elements(memberName).Skip(1).Any()) || snapshot != SeriesSnapshot(series))
            {
                status.Text = UiLanguage.Text("La série a changé. Rouvrez la rubrique avant de la modifier.", "The series changed. Reopen this section before editing.");
                return;
            }

            if (series is null)
            {
                var member = instance.Members(owner).FirstOrDefault(entry => !entry.IsAttribute && entry.Name == memberName);
                if (member is null)
                    return;
                series = instance.AddChild(owner, member);
            }
            if (direct && lengthMismatch)
            {
                var existing = owner.Elements(memberName).ToArray();
                foreach (var (cell, index) in existing.Take(horizon).Select((cell, index) => (cell, index)))
                {
                    if (cell.HasElements)
                        cell.RemoveNodes();
                    cell.Value = values[index];
                }
                foreach (var cell in existing.Skip(horizon))
                    cell.Remove();
                if (existing.Length < horizon)
                    existing[^1].AddAfterSelf(values.Skip(existing.Length).Select(value => new XElement(memberName, value)));
            }
            else if (absent)
            {
                if (direct)
                {
                    var member = instance.Members(owner).First(entry => !entry.IsAttribute && entry.Name == memberName);
                    var first = instance.AddChild(owner, member);
                    first.Value = values[0];
                    first.AddAfterSelf(values.Skip(1).Select(value => new XElement(memberName, value)));
                }
                else
                    series.Add(values.Select(value => new XElement("values", value)));
            }
            else
            {
                foreach (var (cell, index) in series.Elements(direct ? memberName : "values").Select((cell, index) => (cell, index)))
                {
                    if (draft[index] != initial[index] || cell.HasElements)
                        cell.Value = values[index];
                }
            }

            Changed(label + " · Valeurs par période");
            if (afterApply is not null)
            {
                afterApply();
                return;
            }

            Refresh();
            BuildGrid();
            status.Text = UiLanguage.Text("Valeurs appliquées dans la copie de travail.", "Values applied to the working copy.");
            DiagramHistoryButton.Focus(FocusState.Programmatic);
        };

        string? SeriesSnapshot(XElement? series) =>
            direct ? string.Concat(owner.Elements(memberName).Select(cell => cell.ToString(SaveOptions.DisableFormatting)))
                : series?.ToString(SaveOptions.DisableFormatting);

        void Refresh()
        {
            var matches = owner.Elements(memberName).Take(2).ToArray();
            var series = direct ? owner : matches.FirstOrDefault();
            var cells = series?.Elements(direct ? memberName : "values").ToArray() ?? [];
            importedCellCount = cells.Length;
            snapshot = SeriesSnapshot(series);
            absent = series is null || (direct && cells.Length == 0);
            lengthMismatch = direct && !absent && cells.Length != horizon;
            usable = direct || (matches.Length <= 1 && (absent || (cells.Length == horizon && cells.All(cell => !cell.HasElements))));
            initial = !usable ? [] : absent ? Enumerable.Repeat(isCap ? "" : fallback, horizon).ToArray() :
                Enumerable.Range(0, horizon).Select(index => index >= cells.Length ? fallback :
                    cells[index].HasElements ? "" :
                    TryAmount(cells[index].Value, out var number) ? number.ToString("R", CultureInfo.CurrentCulture) : cells[index].Value).ToArray();
            draft = (string[])initial.Clone();
            status.Text = "";
            initializeRow.Visibility = isCap && absent && usable ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = DescribeSeries();
        }

        string DescribeSeries() => !usable ? UiLanguage.Text("La série importée contient des doublons ou ne correspond pas à l’horizon.", "The imported series contains duplicates or does not match the horizon.") :
                canEdit?.Invoke() == false ? dependency :
                absent && isCap ? UiLanguage.Text("Sans plafond. Pour définir une capacité, renseignez chaque période ou préremplissez la série.", "Unlimited. To set a capacity, enter each period or prefill the series.") :
                absent ? UiLanguage.Format("Série non définie. La première saisie initialise les périodes non modifiées à {0}.", "Series not defined. The first edit sets unchanged periods to {0}.", fallback) :
                lengthMismatch ? UiLanguage.Format("La série contient {0} valeurs pour {1} périodes. Appliquez pour compléter par zéro ou retirer les périodes hors horizon.", "The series has {0} values for {1} periods. Apply to fill missing values with zero or remove periods outside the horizon.", importedCellCount, horizon) :
                UiLanguage.Text("Cliquez sur un point du graphique pour sélectionner sa cellule.", "Click a point on the chart to select its cell.");

        void BuildGrid()
        {
            row.Children.Clear();
            inputs.Clear();
            var enabled = usable && canEdit?.Invoke() != false;
            page.IsEnabled = usable;
            if (usable)
            {
                var start = Math.Max(page.SelectedIndex, 0) * pageSize;
                for (var index = start; index < Math.Min(start + pageSize, horizon); index++)
                {
                    var position = index;
                    var input = new TextBox { Text = draft[position], Width = 66, IsEnabled = enabled, TextAlignment = TextAlignment.Right };
                    NumericInput.Filter(input, NumericInput.NumberKind.Decimal, signed: signed, scientific: true);
                    if (direct)
                        AddFinanceCellMenu(input);
                    UiLanguage.AttachDynamic(input, AutomationProperties.NameProperty, () =>
                        UiLanguage.Format("{0} · Période {1}", "{0} · Period {1}", SeriesTitle(), position + 1));
                    var header = new TextBlock { Text = (position + 1).ToString(), HorizontalAlignment = HorizontalAlignment.Center };
                    row.Children.Add(TableAppearance.CellSurface(new StackPanel { Spacing = 4, Children = { header, input } },
                    true, new Thickness(4)));
                    inputs.Add(position, input);
                    input.TextChanged += (_, _) =>
                    {
                        draft[position] = input.Text;
                        UpdateStatus();
                        Draw();
                    };
                }
            }
            UpdateStatus();
            Draw();
        }

        bool TryAmount(string value, out double amount) =>
            signed ? TryFinanceAmount(value, true, out amount) : TryDemandQuantity(value, out amount);

        bool TryValues(out string[] values)
        {
            values = new string[draft.Length];
            for (var index = 0; index < draft.Length; index++)
            {
                if (!TryAmount(draft[index], out var amount))
                    return false;
                values[index] = amount.ToString("R", CultureInfo.InvariantCulture);
            }
            return true;
        }

        void UpdateStatus()
        {
            var invalid = usable ? Array.FindIndex(draft, entry => !TryAmount(entry, out _)) : -1;
            UiLanguage.AttachDynamic(status, TextBlock.TextProperty, () => invalid < 0 || (isCap && absent && draft.SequenceEqual(initial)) ? "" : signed ? UiLanguage.Format("Période {0} : saisissez une valeur numérique.", "Period {0}: enter a numeric value.", invalid + 1) : UiLanguage.Format("Période {0} : saisissez une valeur positive ou nulle.", "Period {0}: enter a non-negative value.", invalid + 1));
            var (applyFrench, applyEnglish) = absent ? ("Définir la série", "Define series")
                : lengthMismatch ? ("Ajuster la série à l’horizon", "Fit series to horizon") : ("Appliquer les valeurs", "Apply values");
            UiLanguage.Attach(apply, ContentControl.ContentProperty, applyFrench, applyEnglish);
            apply.IsEnabled = usable && canEdit?.Invoke() != false && invalid < 0 && (absent || lengthMismatch || !draft.SequenceEqual(initial));
        }

        void Draw()
        {
            if (!usable)
            {
                plot.Children.Clear();
                return;
            }
            var first = Math.Max(page.SelectedIndex, 0) * pageSize;
            var range = overview.IsChecked == true ? overviewSize : pageSize;
            if (overview.IsChecked == true)
                first = first / overviewSize * overviewSize;
            var count = Math.Min(range, horizon - first);
            var plotted = draft.Skip(first).Take(count)
                .Select(value => TryAmount(value, out var number) ? number : double.NaN).ToArray();
            RenderDemandChart(plot, first, count, [(label, DemandSeriesColor(0), plotted)], grouped: false,
                showLabels: count <= pageSize, axisTitle: axis, axisTitleEnglish: amountAxisEnglish, highlightedPeriod: highlighted, pointUnit: null,
                signedAxis: signed, pointLabelFormat: amountAxis is null ? null : "N2", pointActionVerb: UiLanguage.Text("Aller à la période", "Go to period"), sparsePeriodLabels: count > pageSize, selectPeriod: position =>
                {
                    highlighted = position;
                    overview.IsChecked = false;
                    page.SelectedIndex = position / pageSize;
                    Draw();
                    if (inputs.TryGetValue(position, out var input) && input.IsEnabled)
                    {
                        input.StartBringIntoView();
                        input.Focus(FocusState.Programmatic);
                        input.SelectAll();
                    }
                    return Task.CompletedTask;
                });
        }

        if (direct)
            financeSeriesFocus[memberName] = (index, message) =>
            {
                highlighted = Math.Clamp(index, 0, horizon - 1);
                expander.IsExpanded = true;
                overview.IsChecked = false;
                Fields.UpdateLayout();
                page.SelectedIndex = highlighted / pageSize;
                BuildGrid();
                if (inputs.TryGetValue(highlighted, out var input))
                {
                    AttachFinanceDiagnostic(input, message);
                    input.Focus(FocusState.Programmatic);
                    input.SelectAll();
                    input.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0.25 });
                }
            };

        if (expand)
            expander.IsExpanded = true;
        return expander;
    }

}
