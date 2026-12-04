using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private readonly Dictionary<string, PlantCapacityView> plantCapacityViews = new(StringComparer.Ordinal);

    private sealed class PlantCapacityView
    {
        public bool Expanded { get; set; }
        public double HorizontalOffset { get; set; }
        public bool Overview { get; set; }
        public bool SelectingRange { get; set; }
        public int? RangeAnchor { get; set; }
        public (int First, int Count)? ZoomRange { get; set; }
        public int ChartPage { get; set; }
        public int? ActivePeriod { get; set; }
        public SortedSet<int> SelectedPeriods { get; } = new();
        public Dictionary<int, string> Draft { get; } = new();
        public HashSet<int> InvalidPaste { get; } = new();
        public HashSet<int> PastedPeriods { get; } = new();
        public HashSet<int> ExcludedPeriods { get; } = new();
    }

    private void AddPlantCapacityCard(XElement plant, XElement? warehouse, XElement[] centers,
        Dictionary<XElement, FrameworkElement> editors, Dictionary<XElement, Action<string>> names,
        Func<XElement, double?> inspectorWidth)
    {
        if (document is not { } instance)
            return;

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(SiteSectionTitle("Capacités par période", Symbol.Calendar, "Capacity by period"));
        var horizon = GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon");
        if (horizon is not (> 0 and <= 10_000))
            content.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Renseignez l’horizon de planification pour modifier les capacités.", "Set the planning horizon to edit capacity."));
        else
        {
            if (warehouse is not null)
                AddEditor(warehouse, horizon.Value);
            foreach (var center in centers)
                AddEditor(center, horizon.Value);
            if (warehouse is null && centers.Length == 0)
                content.Children.Add(CapacityCaption("Ajoutez un entrepôt ou un poste de charge à l’usine.", "Add a warehouse or a work centre to the plant."));
        }
        Fields.Children.Add(InspectorCard(content));

        void AddEditor(XElement resource, int periods)
        {
            var editor = ResourceCapacityEditor(instance, plant, resource, periods,
                () => inspectorWidth(resource), update => names.Add(resource, update));
            editors.Add(resource, editor);
            content.Children.Add(editor);
        }
    }

    private FrameworkElement ResourceCapacityEditor(GuidedInstanceDocument instance, XElement plant,
        XElement resource, int horizon, Func<double?>? inspectorWidth = null,
        Action<Action<string>>? registerName = null)
    {
        var name = SiteName(resource);
        var isStorage = resource.Name == "warehouse";
        var unlimitedPeriods = !isStorage || resource.Element("fixedUsageCost") is null;
        var reference = SiteReference(resource);
        var key = isStorage ? "warehouse" : $"center/{reference}";
        if (!isStorage && resource.Parent!.Elements("workCenter").Count(center => SiteReference(center) == reference) > 1)
            key += $"/{resource.ElementsBeforeSelf("workCenter").Count()}";
        if (!plantCapacityViews.TryGetValue(key, out var view))
            plantCapacityViews.Add(key, view = new PlantCapacityView());

        view.SelectedPeriods.RemoveWhere(period => period < 0 || period >= horizon);

        var accent = isStorage ? Brush(0, 122, 115) : Brush(66, 88, 181);
        var title = CapacityText(name);
        title.FontSize = 16;
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var type = isStorage ? CapacityCaption("Stockage", "Storage") : CapacityCaption("Production", "Production");
        type.FontSize = 12;
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10,
            Children =
            {
                new Border
                {
                    Background = accent, CornerRadius = new CornerRadius(8), Width = 34, Height = 34,
                    Child = new SymbolIcon(isStorage ? Symbol.Home : Symbol.Setting) { Foreground = Brush(255, 255, 255) }
                },
                new StackPanel { Spacing = 2, Children = { title, type } }
            }
        };
        var body = new StackPanel { Spacing = 10 };
        var expander = new Expander
        {
            Header = header, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(expander, UiLanguage.Text($"Capacité par période · {name}", $"Capacity by period · {name}"));

        var constraints = resource.Elements("capacityConstraint").Take(2).ToArray();
        var constraint = constraints.FirstOrDefault();
        // The model serializes one scalar <values> element per planning period.
        var cells = constraint?.Elements("values").Take(horizon + 1).ToArray() ?? [];
        if (constraints.Length > 1 || cells.Length > horizon || cells.Any(cell => cell.HasElements))
        {
            body.Children.Add(CapacityCaption("La série importée ne correspond pas à l’horizon ou contient des doublons. Vérifiez les paramètres de la ressource.", "The imported series does not match the horizon or contains duplicates. Check the resource settings."));
            return expander;
        }

        var original = new string[horizon];
        Array.Fill(original, "");
        for (var index = 0; index < cells.Length; index++)
            original[index] = unlimitedPeriods && cells[index].Value == "INF" ? "" : ReadDemandValue(cells[index]) is double capacity
                ? capacity.ToString("R", CultureInfo.CurrentCulture) : cells[index].Value;
        var draft = (string[])original.Clone();
        var originalValid = Enumerable.Range(0, horizon).Select(index => index < cells.Length ? ReadDemandValue(cells[index]).HasValue || (unlimitedPeriods && cells[index].Value == "INF") : unlimitedPeriods).ToArray();
        var valid = (bool[])originalValid.Clone();
        foreach (var (index, text) in view.Draft)
        {
            if (index >= horizon)
                continue;
            draft[index] = text;
            valid[index] = ValidCapacity(text, view.InvalidPaste.Contains(index));
        }
        var sourceSnapshot = constraint?.ToString(SaveOptions.DisableFormatting);
        var description = UiLanguage.AttachDynamic(CapacityText(""), TextBlock.TextProperty, CapacityDescription);
        string CapacityDescription() => constraint is null || (unlimitedPeriods && original.All(string.IsNullOrEmpty))
            ? UiLanguage.Text("Sans plafond (∞) sur tout l’horizon.", "Unlimited (∞) across the entire horizon.") + " " + (unlimitedPeriods ? UiLanguage.Text("Saisissez une limite pour les périodes à plafonner.", "Enter a limit for the periods to cap.") : UiLanguage.Text("Pour définir un plafond, saisissez une valeur pour chaque période.", "To set a limit, enter a value for each period."))
            : unlimitedPeriods ? (isStorage
                ? UiLanguage.Text("∞ : sans plafond · 0 : capacité nulle. Clic droit pour retirer une limite.", "∞: unlimited · 0: zero capacity. Right-click to remove a limit.")
                : UiLanguage.Text("∞ : sans plafond · 0 : fermé. Clic droit pour retirer une limite.", "∞: unlimited · 0: closed. Right-click to remove a limit."))
                : UiLanguage.Text("Capacité maximale par période. Une valeur de 0 indique une période indisponible.", "Maximum capacity by period. Zero indicates an unavailable period.");
        var gridHost = new StackPanel();
        var periodInputs = new Dictionary<int, TextBox>();
        var status = CapacityText("");
        var pasteStatus = CapacityText("");
        pasteStatus.Visibility = Visibility.Collapsed;
        var pasteInProgress = false;
        var draftRevision = 0;
        var apply = UiLanguage.Attach(new Button { IsEnabled = false }, ContentControl.ContentProperty, "Appliquer les capacités", "Apply capacity");
        AutomationProperties.SetName(apply, UiLanguage.Text($"Appliquer les capacités · {name}", $"Apply capacities · {name}"));

        var removeLimit = UiLanguage.Attach(new Button { Visibility = Visibility.Collapsed }, ContentControl.ContentProperty, "Sans plafond", "Unlimited");

        const int chartPageSize = 52;
        const double minimumPeriodWidth = 60;
        var chartPageCount = (horizon + chartPageSize - 1) / chartPageSize;
        var chartPage = Math.Clamp(view.ChartPage, 0, chartPageCount - 1);
        var windowStart = chartPage * chartPageSize;
        var windowEnd = Math.Min(windowStart + chartPageSize, horizon);
        if (view.ZoomRange is { } previousRange &&
            (previousRange.First < windowStart || previousRange.First + previousRange.Count > windowEnd))
            view.ZoomRange = null;
        if (view.RangeAnchor is int previousAnchor && (previousAnchor < windowStart || previousAnchor >= windowEnd))
            view.RangeAnchor = null;
        var chartRange = new ComboBox
        {
            ItemsSource = Enumerable.Range(0, chartPageCount).Select(index =>
                $"Périodes {index * chartPageSize + 1} à {Math.Min((index + 1) * chartPageSize, horizon)}").ToArray(),
            SelectedIndex = chartPage
        };
        UiLanguage.Attach(chartRange, ComboBox.HeaderProperty, "Plage des périodes", "Period range");
        AutomationProperties.SetName(chartRange, $"Plage des périodes · {name}");
        var plot = new Canvas { Height = 240 };
        var overviewPlot = new Canvas { Height = 240 };
        var overviewCard = InspectorCard(overviewPlot);
        var zoom = new Button();
        var rangeSelection = new Button();
        var zoomLabel = CapacityText("");
        zoomLabel.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var commonCapacity = new TextBox
        {
            Width = 128
        };
        UiLanguage.Attach(commonCapacity, TextBox.HeaderProperty, "Capacité commune", "Shared capacity");
        NumericInput.Filter(commonCapacity, NumericInput.NumberKind.Decimal, scientific: true);
        AutomationProperties.SetName(commonCapacity, $"Capacité commune · {name}");
        var fillRange = new Button
        {
            IsEnabled = false, VerticalAlignment = VerticalAlignment.Bottom
        };
        UiLanguage.Attach(fillRange, ContentControl.ContentProperty, "Remplir la plage", "Fill range");
        AutomationProperties.SetName(fillRange, $"Remplir la plage · {name}");
        var pasteRange = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Coller une ligne Excel", "Paste an Excel row");
        AutomationProperties.SetName(pasteRange, $"Coller une ligne Excel · {name}");
        var fillCommands = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Children = { commonCapacity, fillRange, pasteRange }
        };
        var chartCommands = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Children = { zoom, rangeSelection }
        };
        var choosePeriods = UiLanguage.Attach(new Button { Visibility = Visibility.Collapsed }, ContentControl.ContentProperty, "Sélectionner des périodes…", "Select periods…");
        body.Children.Add(choosePeriods);
        var gridSelection = CapacityText("");
        gridSelection.Visibility = Visibility.Collapsed;
        var plotStatus = CapacityText("");
        plotStatus.FontSize = 12;
        var chartHint = CapacityCaption("Cliquez sur un point pour modifier la valeur au-dessus. Faites défiler la ligne pour voir les autres périodes.", "Select a point to edit its value above. Scroll along the row to see other periods.");
        chartHint.FontSize = 12;
        var line = new StackPanel { Spacing = 8, Children = { gridHost, plot } };
        var strip = new ScrollViewer
        {
            Content = line, HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxWidth = AvailableWidth()
        };
        AutomationProperties.SetName(strip, $"Ligne et graphique des capacités · {name}");
        if (!isStorage)
            body.Children.Add(CreateCapacityLoadButton(instance, plant, resource, horizon));
        body.Children.Add(description);
        body.Children.Add(removeLimit);
        if (chartPageCount > 1)
            body.Children.Add(chartRange);
        body.Children.Add(chartCommands);
        body.Children.Add(zoomLabel);
        body.Children.Add(fillCommands);
        body.Children.Add(pasteStatus);
        body.Children.Add(chartHint);
        body.Children.Add(gridSelection);
        var detailCard = InspectorCard(strip);
        if (inspectorWidth is not null)
            body.Children.Add(apply);
        body.Children.Add(detailCard);
        body.Children.Add(overviewCard);
        body.Children.Add(plotStatus);
        if (inspectorWidth is null)
            body.Children.Add(apply);
        body.Children.Add(status);
        choosePeriods.Click += async (_, _) =>
        {
            var (first, count) = FullRange();
            var start = NumericInput.IntegerBox(UiLanguage.Text("De la période", "From period"), first + 1);
            var end = NumericInput.IntegerBox(UiLanguage.Text("À la période", "To period"), first + count);
            var picker = new ContentDialog
            {
                XamlRoot = choosePeriods.XamlRoot, Title = UiLanguage.Text("Sélectionner des périodes", "Select periods"),
                Content = new StackPanel { Spacing = 10, Children = { start, end } },
                PrimaryButtonText = UiLanguage.Text("Sélectionner", "Select"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel")
            };
            start.TextChanged += (_, _) => picker.IsPrimaryButtonEnabled = ReadBounds(out _, out _);
            end.TextChanged += (_, _) => picker.IsPrimaryButtonEnabled = ReadBounds(out _, out _);
            if (await picker.ShowAsync() == ContentDialogResult.Primary && !busy && document == instance &&
                current == plant && ReadBounds(out var from, out var to))
                ShowCapacityRange(from - 1, to - 1);

            bool ReadBounds(out int from, out int to)
            {
                var firstValid = int.TryParse(start.Text, out from);
                var lastValid = int.TryParse(end.Text, out to);
                return firstValid && lastValid && from >= first + 1 && to <= first + count && from <= to;
            }
        };
        plot.SizeChanged += (_, _) => DrawChart();
        zoom.Click += (_, _) =>
        {
            var resetRange = view.ZoomRange.HasValue;
            view.ZoomRange = null;
            view.SelectingRange = false;
            view.RangeAnchor = null;
            view.Overview = !view.Overview;
            UpdateZoom();
            if (resetRange)
                DrawPage();
            if (!view.Overview)
                RestoreOffset(view.HorizontalOffset);
        };
        rangeSelection.Click += (_, _) =>
        {
            view.SelectingRange = !view.SelectingRange;
            view.RangeAnchor = null;
            UpdateZoom();
        };
        overviewPlot.SizeChanged += (_, _) => DrawChart();
        strip.SizeChanged += (_, _) => AdjustLineWidth();
        var restoringOffset = true;
        strip.Loaded += (_, _) =>
        {
            FieldsScroll.SizeChanged += ResizeStrip;
            var offset = view.HorizontalOffset;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!strip.IsLoaded)
                    return;
                ResizeStrip(null, null);
                strip.UpdateLayout();
                strip.ChangeView(offset, null, null, true);
                restoringOffset = false;
            });
        };
        strip.Unloaded += (_, _) =>
        {
            FieldsScroll.SizeChanged -= ResizeStrip;
            restoringOffset = true;
        };
        strip.ViewChanged += (_, _) =>
        {
            if (!restoringOffset && !view.Overview)
                view.HorizontalOffset = strip.HorizontalOffset;
        };
        chartRange.SelectionChanged += (_, _) =>
        {
            if (chartRange.SelectedIndex < 0)
                return;
            view.ChartPage = chartPage = chartRange.SelectedIndex;
            view.ZoomRange = null;
            view.SelectingRange = false;
            view.RangeAnchor = null;
            view.HorizontalOffset = 0;
            UpdateZoom();
            DrawPage();
            strip.ChangeView(0, null, null, true);
        };
        pasteRange.Click += async (_, _) =>
        {
            if (view.ZoomRange is { } range)
                await PasteCapacityRow(range.First);
        };
        commonCapacity.TextChanged += (_, _) => UpdateFillCommand();
        fillRange.Click += (_, _) =>
        {
            if (busy || !ReferenceEquals(current, plant) || view.Overview || view.ZoomRange is not { } range ||
                !TryDemandQuantity(commonCapacity.Text, out var amount))
                return;

            var value = amount.ToString("R", CultureInfo.CurrentCulture);
            for (var index = range.First; index < range.First + range.Count; index++)
                SetDraftCapacity(index, value);
            DrawPage();
        };
        apply.Click += (_, _) =>
        {
            if (busy || !ReferenceEquals(document, instance) || !ReferenceEquals(current, plant) ||
                resource.Document != instance.Root.Document || pasteInProgress || FirstInvalidForCommit() >= 0 || !HasDraft())
                return;
            var (first, count) = CommitRange();
            var currentConstraint = resource.Element("capacityConstraint");
            if (sourceSnapshot != currentConstraint?.ToString(SaveOptions.DisableFormatting) ||
                GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon") != horizon)
            {
                status.Visibility = Visibility.Visible;
                status.Text = UiLanguage.Text("La capacité ou l’horizon a changé. Rouvrez la fiche pour charger les valeurs à jour.", "Capacity or the planning horizon changed. Reopen the record to load the latest values.");
                return;
            }
            if (currentConstraint is null)
            {
                if (instance.Members(resource).FirstOrDefault(member => !member.IsAttribute &&
                    member.Name == "capacityConstraint") is not GuidedMember declaration)
                {
                    status.Visibility = Visibility.Visible;
                    status.Text = UiLanguage.Text("Le modèle ne prévoit pas de capacité pour cette ressource.", "The model does not define capacity for this resource.");
                    return;
                }
                currentConstraint = instance.AddChild(resource, declaration);
            }

            var existing = currentConstraint.Elements("values").ToArray();
            var ignored = Enumerable.Range(first, count).Count(CanKeepOriginal);
            for (var index = first; index < first + count; index++)
            {
                if (KeepOriginalOnCommit(index) || (index < existing.Length && originalValid[index] && original[index] == draft[index]))
                    continue;
                TryDemandQuantity(draft[index], out var amount);
                var xml = unlimitedPeriods && draft[index].Length == 0 ? "INF" : amount.ToString("R", CultureInfo.InvariantCulture);
                if (index < existing.Length)
                    existing[index].Value = xml;
                else
                {
                    if (unlimitedPeriods)
                    {
                        for (var missing = currentConstraint.Elements("values").Count(); missing < index; missing++)
                            currentConstraint.Add(new XElement("values", "INF"));
                    }
                    currentConstraint.Add(new XElement("values", xml));
                }
            }

            for (var index = first; index < first + count; index++)
            {
                if (KeepOriginalOnCommit(index))
                    draft[index] = original[index];
                else
                    original[index] = draft[index];
                valid[index] = originalValid[index] = true;
                view.Draft.Remove(index);
                view.InvalidPaste.Remove(index);
                view.PastedPeriods.Remove(index);
                view.ExcludedPeriods.Remove(index);
            }
            if (unlimitedPeriods)
            {
                for (var missing = currentConstraint.Elements("values").Count(); missing < horizon; missing++)
                    currentConstraint.Add(new XElement("values", "INF"));
            }
            sourceSnapshot = currentConstraint.ToString(SaveOptions.DisableFormatting);
            constraint = currentConstraint;
            description.Text = CapacityDescription();
            ReportPaste("");
            Changed($"Capacités · {SiteName(resource)}");
            DrawPage();
            DiagramHistoryButton.Focus(FocusState.Programmatic);
            status.Visibility = Visibility.Visible;
            status.Text = view.ZoomRange.HasValue ? UiLanguage.Text("Capacités de la plage appliquées à la copie de travail.", "Capacity for the range applied to the working copy.")
                : UiLanguage.Text("Capacités appliquées à la copie de travail.", "Capacity applied to the working copy.");
            if (ignored > 0)
                status.Text += ignored == 1 ? " Une valeur collée invalide a été écartée."
                    : $" {ignored} valeurs collées invalides ont été écartées.";
        };
        removeLimit.Click += async (_, _) =>
        {
            if (busy || pasteInProgress || constraint is null || document != instance || current != plant || !removeLimit.IsEnabled)
                return;

            var confirmation = new ContentDialog
            {
                XamlRoot = removeLimit.XamlRoot,
                Title = $"Retirer le plafond de {SiteName(resource)} ?",
                Content = "Toutes les périodes passeront sans plafond (∞). Vous pourrez restaurer les capacités avec Ctrl+Z.",
                PrimaryButtonText = UiLanguage.Text("Sans plafond", "Unlimited"),
                CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary || busy || pasteInProgress ||
                document != instance || current != plant || resource.Document != instance.Root.Document ||
                constraint.Parent != resource || sourceSnapshot != constraint.ToString(SaveOptions.DisableFormatting))
                return;

            constraint.Remove();
            constraint = null;
            view.ZoomRange = null;
            view.Overview = false;
            view.SelectingRange = false;
            view.RangeAnchor = null;
            sourceSnapshot = null;
            Array.Fill(original, "");
            Array.Fill(draft, "");
            Array.Fill(originalValid, unlimitedPeriods);
            Array.Fill(valid, unlimitedPeriods);
            view.Draft.Clear();
            view.InvalidPaste.Clear();
            view.PastedPeriods.Clear();
            view.ExcludedPeriods.Clear();
            description.Text = CapacityDescription();
            ReportPaste("");
            Changed($"Sans plafond · {SiteName(resource)}");
            DrawPage();
            DiagramHistoryButton.Focus(FocusState.Programmatic);
        };
        registerName?.Invoke(value =>
        {
            name = value;
            title.Text = value;
            AutomationProperties.SetName(expander, UiLanguage.Text($"Capacité par période · {value}", $"Capacity by period · {value}"));
            AutomationProperties.SetName(apply, UiLanguage.Text($"Appliquer les capacités · {value}", $"Apply capacities · {value}"));
            foreach (var (index, input) in periodInputs)
                AutomationProperties.SetName(input, $"{value} · Capacité · Période {index + 1}");
        });
        expander.Expanding += (_, _) =>
        {
            view.Expanded = true;
            name = SiteName(resource);
            title.Text = name;
            AutomationProperties.SetName(expander, UiLanguage.Text($"Capacité par période · {name}", $"Capacity by period · {name}"));
            AutomationProperties.SetName(apply, UiLanguage.Text($"Appliquer les capacités · {name}", $"Apply capacities · {name}"));
            DrawPage();
        };
        expander.Collapsed += (_, _) => view.Expanded = false;
        if (view.Expanded)
        {
            expander.IsExpanded = true;
            if (gridHost.Children.Count == 0)
                DrawPage();
        }
        UpdateStatus();
        UpdateZoom();
        return expander;

        void DrawPage()
        {
            gridHost.Children.Clear();
            periodInputs.Clear();
            ShowGridSelection();
            var (first, count) = view.ZoomRange ?? FullRange();
            var end = first + count;
            var updateSelectionBorders = new List<Action>();
            var canClose = !isStorage && (unlimitedPeriods || constraint?.Elements("values").Count() == horizon);
            var table = new Grid();
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PlotAxisLeft) });
            Put(table, 0, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Période", "Period"));
            for (var index = first; index < end; index++)
            {
                var target = index;
                table.ColumnDefinitions.Add(new ColumnDefinition());
                var label = $"Période {target + 1}";
                var input = new TextBox
                {
                    Text = draft[target], MinWidth = 0, PlaceholderText = unlimitedPeriods || constraint is null ? "∞" : UiLanguage.Text("À saisir", "To enter"),
                    TextAlignment = TextAlignment.Right
                };
                periodInputs.Add(target, input);
                AutomationProperties.SetName(input, $"{name} · Capacité · {label}");
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                var error = CapacityText("");
                error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                var periodLabel = CapacityText((target + 1).ToString(CultureInfo.CurrentCulture));
                periodLabel.TextAlignment = TextAlignment.Center;
                periodLabel.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                var hasPaste = view.PastedPeriods.Contains(target);
                var before = CapacityText($"Avant : {(originalValid[target] ? original[target] : "—")}");
                before.FontSize = 12;
                before.Visibility = hasPaste ? Visibility.Visible : Visibility.Collapsed;
                var include = new CheckBox { MinWidth = 0, Content = UiLanguage.Text("Appliquer", "Apply"), Visibility = before.Visibility };
                AutomationProperties.SetName(include, $"Appliquer la capacité · {label}");
                var updatingSelection = false;
                if (hasPaste)
                    input.Header = UiLanguage.Text("Nouvelle", "New");
                include.Checked += (_, _) => SetIncluded(true);
                include.Unchecked += (_, _) => SetIncluded(false);
                var field = new Border
                {
                    Background = TableAppearance.Surface(true),
                    BorderThickness = new Thickness(1), CornerRadius = TableAppearance.Radius, Padding = new Thickness(3), Margin = new Thickness(2, 0, 2, 0),
                    Child = new StackPanel { Spacing = 5, Children = { periodLabel, before, input, include, error } }
                };
                var periodMenu = new MenuFlyout();
                if (unlimitedPeriods)
                    AddPeriodCommand(UiLanguage.Text("Sans plafond", "Unlimited"), "");
                if (canClose)
                    AddPeriodCommand(UiLanguage.Text("Fermé", "Closed"), "0");
                if (periodMenu.Items.Count > 0)
                {
                    input.ContextFlyout = periodMenu;
                    field.ContextFlyout = periodMenu;
                }

                void AddPeriodCommand(string title, string value)
                {
                    var item = new MenuFlyoutItem();
                    periodMenu.Opening += (_, _) =>
                    {
                        var periods = TargetPeriods();
                        item.Text = periods.Length == 1
                            ? value.Length == 0 ? UiLanguage.Text("Sans plafond pour cette période", "Unlimited for this period") : UiLanguage.Text("Fermer cette période", "Close this period")
                            : $"{title} · {PeriodSelectionLabel(periods)}";
                    };
                    item.Click += (_, _) => ApplyCapacityState(TargetPeriods(), title, value);
                    periodMenu.Items.Add(item);
                }

                int[] TargetPeriods()
                {
                    if (view.SelectedPeriods.Count > 0)
                        return view.SelectedPeriods.Contains(target) ? view.SelectedPeriods.ToArray() : [target];
                    var range = view.ZoomRange ?? (target, 1);
                    return Enumerable.Range(range.Item1, range.Item2).ToArray();
                }
                updateSelectionBorders.Add(ShowError);
                field.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
                {
                    if (!args.GetCurrentPoint(field).Properties.IsLeftButtonPressed)
                        return;
                    if ((args.KeyModifiers & Windows.System.VirtualKeyModifiers.Control) != 0 ||
                        IsKeyPressed(Windows.System.VirtualKey.Control))
                    {
                        TogglePeriod();
                        args.Handled = true;
                        return;
                    }
                    else if (view.SelectedPeriods.Count > 0)
                        view.SelectedPeriods.Clear();
                    else
                        return;
                    RefreshSelection();
                }), true);
                input.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler((_, args) =>
                {
                    if (args.Key != Windows.System.VirtualKey.Space || !IsKeyPressed(Windows.System.VirtualKey.Control))
                        return;
                    TogglePeriod();
                    args.Handled = true;
                }), true);

                void TogglePeriod()
                {
                    if (!view.SelectedPeriods.Add(target))
                        view.SelectedPeriods.Remove(target);
                    RefreshSelection();
                }

                void RefreshSelection()
                {
                    foreach (var update in updateSelectionBorders)
                        update();
                    ShowGridSelection();
                    DrawChart();
                }
                Put(table, index - first + 1, field);
                ShowError();
                input.Paste += async (_, args) =>
                {
                    if (view.ZoomRange is null)
                        return;
                    args.Handled = true;
                    await PasteCapacityRow(target);
                };
                input.TextChanged += (_, _) =>
                {
                    SetDraftCapacity(target, input.Text);
                    ShowError();
                    UpdateStatus();
                    DrawChart();
                };

                void SetIncluded(bool selected)
                {
                    if (updatingSelection || !include.IsEnabled)
                        return;
                    if (selected)
                        view.ExcludedPeriods.Remove(target);
                    else
                        view.ExcludedPeriods.Add(target);
                    draftRevision++;
                    UpdateStatus();
                    DrawChart();
                }

                void ShowError()
                {
                    updatingSelection = true;
                    include.IsEnabled = valid[target] && (!originalValid[target] || draft[target] != original[target]);
                    include.IsChecked = include.IsEnabled && !view.ExcludedPeriods.Contains(target);
                    updatingSelection = false;
                    var blank = string.IsNullOrWhiteSpace(draft[target]);
                    var showInvalid = !valid[target] && (constraint is not null || !blank || view.InvalidPaste.Contains(target));
                    var zero = valid[target] && TryDemandQuantity(draft[target], out var quantity) && quantity == 0;
                    error.Text = CanKeepOriginal(target) ? UiLanguage.Text("Valeur invalide. Capacité d’origine conservée.", "Invalid value. Original capacity retained.")
                        : showInvalid ? (blank ? UiLanguage.Text("À renseigner", "To enter") : UiLanguage.Text("Valeur invalide", "Invalid value"))
                        : zero ? (isStorage ? UiLanguage.Text("Cap. nulle", "Zero capacity") : UiLanguage.Text("Fermé", "Closed")) : "";
                    var critical = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                    error.Foreground = showInvalid ? critical : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
                    error.Visibility = showInvalid || zero ? Visibility.Visible : Visibility.Collapsed;
                    var selected = view.SelectedPeriods.Contains(target);
                    field.BorderThickness = new Thickness(selected ? 2 : 1);
                    field.BorderBrush = selected ? accent : showInvalid ? critical
                        : draft[target] != original[target] ? accent
                        : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
                }
            }
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PlotAxisRight) });
            gridHost.Children.Add(table);
            AdjustLineWidth();
            UpdateStatus();
            DrawChart();
        }

        double AvailableWidth() => Math.Max(150, inspectorWidth?.Invoke() is double width ? width - 94 : FieldsScroll.ActualWidth - 66);

        void ResizeStrip(object? _, SizeChangedEventArgs? __)
        {
            strip.MaxWidth = AvailableWidth();
            overviewCard.MaxWidth = AvailableWidth() + 20;
            AdjustLineWidth();
        }

        void AdjustLineWidth()
        {
            var (_, count) = view.ZoomRange ?? FullRange();
            line.Width = Math.Max(PlotAxisLeft + count * minimumPeriodWidth + PlotAxisRight, strip.ActualWidth);
        }

        void UpdateZoom()
        {
            detailCard.Visibility = view.Overview ? Visibility.Collapsed : Visibility.Visible;
            overviewCard.Visibility = view.Overview ? Visibility.Visible : Visibility.Collapsed;
            string ZoomCaption() => view.Overview ? UiLanguage.Text("Saisie détaillée", "Detailed entry")
                : view.ZoomRange.HasValue ? UiLanguage.Format("Revenir aux {0} périodes", "Back to {0} periods", FullRange().Count)
                : UiLanguage.Text("Vue d’ensemble", "Overview");
            string SelectionCaption() => view.SelectingRange
                ? UiLanguage.Text("Annuler la sélection", "Cancel selection") : UiLanguage.Text("Sélectionner une plage", "Select a range");
            UiLanguage.AttachDynamic(zoom, ContentControl.ContentProperty, ZoomCaption);
            UiLanguage.AttachDynamic(zoom, AutomationProperties.NameProperty, () => $"{ZoomCaption()} · {name}");
            rangeSelection.Visibility = view.Overview && FullRange().Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            UiLanguage.AttachDynamic(rangeSelection, ContentControl.ContentProperty, SelectionCaption);
            UiLanguage.AttachDynamic(rangeSelection, AutomationProperties.NameProperty, () => $"{SelectionCaption()} · {name}");
            zoomLabel.Visibility = view.ZoomRange.HasValue ? Visibility.Visible : Visibility.Collapsed;
            ReportPaste("");
            fillCommands.Visibility = !view.Overview && view.ZoomRange.HasValue ? Visibility.Visible : Visibility.Collapsed;
            UpdateFillCommand();
            if (view.ZoomRange is { } range)
                zoomLabel.Text = $"Zoom · Périodes {range.First + 1} à {range.First + range.Count}";
            DrawChart();
        }

        void RestoreOffset(double offset)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (view.Overview || !strip.IsLoaded)
                    return;
                strip.UpdateLayout();
                strip.ChangeView(offset, null, null, true);
            });
        }

        double ReadDraftCapacity(int index) =>
            TryDemandQuantity(KeepOriginalOnCommit(index) ? original[index] : valid[index] ? draft[index] : "", out var amount) ? amount : double.NaN;

        (int First, int Count) FullRange()
        {
            var first = chartPage * chartPageSize;
            return (first, Math.Min(chartPageSize, horizon - first));
        }

        void DrawChart()
        {
            var (first, count) = view.Overview ? FullRange() : view.ZoomRange ?? FullRange();
            var plotted = Enumerable.Range(first, count).Select(ReadDraftCapacity).ToArray();
            var states = Enumerable.Range(first, count).Select(index =>
            {
                var keepOriginal = KeepOriginalOnCommit(index);
                var value = keepOriginal ? original[index] : draft[index];
                return unlimitedPeriods && value.Length == 0 && (keepOriginal ? originalValid[index] : valid[index])
                    ? CapacityPeriodBand.Unlimited
                    : !isStorage && plotted[index - first] == 0 ? CapacityPeriodBand.Closed : CapacityPeriodBand.None;
            }).ToArray();
            double? scale = chartPageCount > 1
                ? Enumerable.Range(0, horizon).Select(ReadDraftCapacity).Where(double.IsFinite).DefaultIfEmpty(0).Max() : null;
            var hasChangesOnPage = Enumerable.Range(first, count)
                .Any(index => view.Draft.ContainsKey(index));
            var anyValue = plotted.Any(double.IsFinite);
            var hasChart = anyValue || (constraint is not null &&
                (!unlimitedPeriods || original.Any(value => value.Length > 0)));
            plot.Visibility = hasChart ? Visibility.Visible : Visibility.Collapsed;
            choosePeriods.Visibility = !hasChart && view.ZoomRange is null && !isStorage
                ? Visibility.Visible : Visibility.Collapsed;
            chartCommands.Visibility = hasChart || view.Overview || view.ZoomRange.HasValue
                ? Visibility.Visible : Visibility.Collapsed;
            if (!hasChart && !view.Overview)
            {
                chartHint.Text = view.SelectedPeriods.Count > 0 ? UiLanguage.Text("Clic droit sur une cellule sélectionnée pour modifier la sélection.", "Right-click a selected cell to change the selection.")
                    : view.SelectedPeriods.Count > 0 ? UiLanguage.Text("Clic droit sur une cellule sélectionnée pour modifier la sélection.", "Right-click a selected cell to change the selection.")
                : view.ZoomRange is { Count: > 1 } ? "Ctrl+clic pour choisir des périodes. Clic droit pour modifier la plage."
                    : "Faites défiler la ligne pour accéder aux autres périodes.";
                plotStatus.Visibility = Visibility.Collapsed;
                return;
            }

            var chart = view.Overview ? overviewPlot : plot;
            var scope = view.Overview ? UiLanguage.Text("Vue d’ensemble des capacités", "Capacity overview") : UiLanguage.Text("Capacités", "Capacity");
            AutomationProperties.SetName(chart, $"{scope} · {name} · Périodes {first + 1} à {first + count}");
            RenderDemandChart(chart, first, count, [(name, accent, plotted)], grouped: false, showLabels: !view.Overview,
                axisTitle: UiLanguage.Text("Capacité maximale", "Maximum capacity"), scaleMaximum: scale, segmentActions: [FocusCapacityPeriod],
                highlightedPeriod: view.SelectingRange ? view.RangeAnchor : view.ActivePeriod,
                pointUnit: null, pointActionVerb: view.Overview ? UiLanguage.Text("Ouvrir la saisie", "Open editor") : UiLanguage.Text("Modifier la capacité", "Edit capacity"),
                sparsePeriodLabels: view.Overview, selectPeriod: view.SelectingRange ? SelectRangePeriod : null,
                dragRange: view.SelectingRange ? ZoomCapacityRange : null,
                capacityBands: states);
            chartHint.Text = view.SelectingRange
                ? view.RangeAnchor is int anchor ? $"Période {anchor + 1} sélectionnée. Cliquez sur l’autre borne."
                    : "Faites glisser la souris sur la plage ou cliquez sur ses deux bornes."
                : view.Overview
                ? anyValue ? "Cliquez sur un point pour ouvrir sa saisie détaillée." : UiLanguage.Text("Ouvrez la saisie détaillée pour renseigner les capacités.", "Open detailed entry to enter capacity.")
                : view.SelectedPeriods.Count > 0 ? UiLanguage.Text("Clic droit sur une cellule sélectionnée pour modifier la sélection.", "Right-click a selected cell to change the selection.")
                : view.ZoomRange is { Count: > 1 } ? "Ctrl+clic pour choisir des périodes. Clic droit pour modifier la plage."
                : anyValue ? UiLanguage.Text("Cliquez sur un point pour modifier la valeur au-dessus. Faites défiler la ligne si nécessaire.", "Select a point to edit its value above. Scroll along the row if needed.")
                : "Faites défiler la ligne si nécessaire pour renseigner les autres périodes.";
            var legend = new List<string>();
            if (states.Contains(CapacityPeriodBand.Unlimited))
                legend.Add(UiLanguage.Text("∞ Sans plafond", "∞ Unlimited"));
            if (states.Contains(CapacityPeriodBand.Closed))
                legend.Add(UiLanguage.Text("⛔ Fermé", "⛔ Closed"));
            var gaps = string.Join("    ", legend);
            var preview = hasChangesOnPage ? "Aperçu de la saisie en cours." : "";
            plotStatus.Text = string.Join(" ", new[] { preview, gaps }.Where(text => text.Length > 0));
            plotStatus.Visibility = plotStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        Task SelectRangePeriod(int index)
        {
            if (busy || !ReferenceEquals(current, plant) || !view.Overview || !view.SelectingRange)
                return Task.CompletedTask;

            if (view.RangeAnchor is not int anchor)
            {
                view.RangeAnchor = index;
                DrawChart();
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (view.SelectingRange && view.RangeAnchor == index && ReferenceEquals(current, plant))
                        overviewPlot.Children.OfType<Button>().FirstOrDefault(button => button.Tag is int period && period == index)
                            ?.Focus(FocusState.Programmatic);
                });
                return Task.CompletedTask;
            }

            ZoomCapacityRange(anchor, index);
            return Task.CompletedTask;
        }

        void ZoomCapacityRange(int from, int to)
        {
            if (busy || !ReferenceEquals(current, plant) || !view.Overview || !view.SelectingRange)
                return;

            ShowCapacityRange(from, to);
        }

        void ShowCapacityRange(int from, int to)
        {
            view.ZoomRange = (Math.Min(from, to), Math.Abs(from - to) + 1);
            view.RangeAnchor = null;
            view.SelectingRange = false;
            view.Overview = false;
            view.ActivePeriod = to;
            view.HorizontalOffset = 0;
            UpdateZoom();
            DrawPage();
            RestoreOffset(0);
            DispatcherQueue.TryEnqueue(() => SelectCapacityField(to));
        }

        Task FocusCapacityPeriod(int index)
        {
            if (busy || !ReferenceEquals(current, plant) || index < 0 || index >= horizon)
                return Task.CompletedTask;

            view.ActivePeriod = index;
            if (view.Overview)
            {
                var first = chartPage * chartPageSize;
                var count = Math.Min(chartPageSize, horizon - first);
                var width = Math.Max(line.Width, PlotAxisLeft + count * minimumPeriodWidth + PlotAxisRight);
                var center = PlotAxisLeft + (index - first + 0.5) * (width - PlotAxisLeft - PlotAxisRight) / count;
                var viewport = strip.ViewportWidth > 0 ? strip.ViewportWidth : AvailableWidth();
                var offset = Math.Clamp(center - viewport / 2, 0, Math.Max(0, width - viewport));
                view.HorizontalOffset = offset;
                view.Overview = false;
                UpdateZoom();
                DispatcherQueue.TryEnqueue(() =>
                {
                    strip.UpdateLayout();
                    strip.ChangeView(offset, null, null, true);
                    SelectCapacityField(index);
                });
            }
            else
            {
                DrawChart();
                SelectCapacityField(index);
            }
            return Task.CompletedTask;
        }

        void SelectCapacityField(int index)
        {
            if (ReferenceEquals(current, plant) && !view.Overview && periodInputs.TryGetValue(index, out var input) &&
                input.Focus(FocusState.Programmatic))
            {
                input.SelectAll();
                input.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }
        }

        void SetDraftCapacity(int index, string text, bool pasted = false)
        {
            draftRevision++;
            draft[index] = text;
            valid[index] = ValidCapacity(text, pasted);
            if (pasted)
                view.PastedPeriods.Add(index);
            if (pasted && !valid[index])
                view.InvalidPaste.Add(index);
            else
                view.InvalidPaste.Remove(index);
            if (draft[index] == original[index] && (originalValid[index] || (constraint is null && !pasted)))
                view.Draft.Remove(index);
            else
                view.Draft[index] = text;
        }

        async Task PasteCapacityRow(int first)
        {
            if (busy || pasteInProgress || view.Overview || view.ZoomRange is not { } range ||
                first < range.First || first >= range.First + range.Count)
                return;

            pasteInProgress = true;
            var revision = draftRevision;
            UpdateStatus();
            ReportPaste("");
            try
            {
                var clipboard = Clipboard.GetContent();
                var text = clipboard.Contains(StandardDataFormats.Text) ? await clipboard.GetTextAsync() : "";
                if (!ReferenceEquals(current, plant) || !pasteRange.IsLoaded || view.Overview || view.ZoomRange != range)
                    return;
                if (draftRevision != revision)
                {
                    ReportPaste("La saisie a changé. Collez de nouveau votre ligne Excel.");
                    return;
                }

                var row = text.Replace("\r\n", "\n").Replace('\r', '\n');
                if (row.EndsWith('\n'))
                    row = row[..^1];
                if (row.Length == 0 || row.Contains('\n'))
                {
                    ReportPaste(UiLanguage.Text("Copiez une seule ligne de capacités dans Excel.", "Copy a single row of capacity values from Excel."));
                    return;
                }

                var remaining = range.First + range.Count - first;
                var cells = row.Split('\t', remaining + 1);
                if (cells.Length > remaining)
                {
                    ReportPaste($"La ligne dépasse la plage à partir de la période {first + 1}.");
                    return;
                }

                for (var offset = 0; offset < cells.Length; offset++)
                    SetDraftCapacity(first + offset, cells[offset].Trim(), pasted: true);
                var invalid = Enumerable.Range(first, cells.Length).FirstOrDefault(index => !valid[index], -1);
                var focus = invalid >= 0 ? invalid : first;
                view.ActivePeriod = focus;
                DrawPage();
                ReportPaste($"Ligne collée à partir de la période {first + 1}.");
                DispatcherQueue.TryEnqueue(() => SelectCapacityField(focus));
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                ReportPaste(UiLanguage.Text("Impossible de lire le presse-papiers. Copiez de nouveau la ligne Excel.", "Could not read the clipboard. Copy the Excel row again."));
            }
            finally
            {
                pasteInProgress = false;
                UpdateStatus();
            }
        }

        void ReportPaste(string message)
        {
            pasteStatus.Text = message;
            pasteStatus.Visibility = message.Length == 0 || !view.ZoomRange.HasValue ? Visibility.Collapsed : Visibility.Visible;
        }

        bool ValidCapacity(string value, bool pasted) =>
            (unlimitedPeriods && !pasted && value.Length == 0) || TryDemandQuantity(value, out _);

        void ApplyCapacityState(int[] periods, string title, string value)
        {
            if (busy || pasteInProgress || document != instance || current != plant ||
                resource.Document != instance.Root.Document || constraint != resource.Element("capacityConstraint") ||
                sourceSnapshot != constraint?.ToString(SaveOptions.DisableFormatting) ||
                GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon") != horizon)
                return;

            if (periods.Length == 0 || periods[0] < 0 || periods[^1] >= horizon)
                return;

            var changed = periods.Any(index => !originalValid[index] || original[index] != value);
            if (changed)
            {
                var stored = constraint?.Elements("values").ToArray() ?? [];
                if (!unlimitedPeriods && stored.Length != horizon)
                    return;
                if (constraint is null)
                {
                    var declaration = instance.Members(resource).FirstOrDefault(member =>
                        !member.IsAttribute && member.Name == "capacityConstraint");
                    if (declaration is null)
                        return;
                    constraint = instance.AddChild(resource, declaration);
                }
                foreach (var index in periods)
                    if (index < stored.Length)
                        stored[index].Value = value.Length == 0 ? "INF" : value;
                for (var index = stored.Length; index < horizon; index++)
                    constraint.Add(new XElement("values",
                        Array.BinarySearch(periods, index) >= 0 && value.Length > 0 ? value : "INF"));
            }

            foreach (var index in periods)
            {
                original[index] = draft[index] = value;
                originalValid[index] = valid[index] = true;
                view.Draft.Remove(index);
                view.InvalidPaste.Remove(index);
                view.PastedPeriods.Remove(index);
                view.ExcludedPeriods.Remove(index);
            }
            draftRevision++;
            if (changed)
            {
                sourceSnapshot = constraint!.ToString(SaveOptions.DisableFormatting);
                description.Text = CapacityDescription();
                var label = PeriodSelectionLabel(periods);
                Changed($"{title} · {SiteName(resource)} · {label}");
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }
            ReportPaste("");
            DrawPage();
        }

        void ShowGridSelection()
        {
            gridSelection.Visibility = view.SelectedPeriods.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            gridSelection.Text = view.SelectedPeriods.Count == 0 ? "" : PeriodSelectionLabel(view.SelectedPeriods.ToArray());
        }

        static string PeriodSelectionLabel(int[] periods)
        {
            if (periods.Length == 1)
                return $"Période {periods[0] + 1}";
            if (periods[^1] - periods[0] + 1 == periods.Length)
                return $"Périodes {periods[0] + 1} à {periods[^1] + 1}";
            return $"Périodes {string.Join(", ", periods.Select(period => period + 1))}";
        }

        void UpdateFillCommand() => fillRange.IsEnabled =
            !busy && !view.Overview && view.ZoomRange.HasValue && TryDemandQuantity(commonCapacity.Text, out _);

        (int First, int Count) CommitRange() => view.ZoomRange ?? (0, horizon);

        bool CanKeepOriginal(int index) => !valid[index] && originalValid[index] && view.InvalidPaste.Contains(index);

        bool KeepOriginalOnCommit(int index) => CanKeepOriginal(index) ||
            (originalValid[index] && view.ExcludedPeriods.Contains(index));

        int FirstInvalidForCommit()
        {
            var (first, count) = CommitRange();
            for (var index = 0; index < horizon; index++)
            {
                var inSelection = index >= first && index < first + count && !view.ExcludedPeriods.Contains(index);
                if (!(inSelection ? valid[index] || CanKeepOriginal(index) : originalValid[index]))
                    return index;
            }
            return -1;
        }

        bool HasDraft()
        {
            var (first, count) = CommitRange();
            return Enumerable.Range(first, count).Any(index => valid[index] && !view.ExcludedPeriods.Contains(index) && (!originalValid[index] || original[index] != draft[index]));
        }

        void UpdateStatus()
        {
            var (first, count) = CommitRange();
            var firstInvalid = FirstInvalidForCommit();
            var hasDraft = HasDraft();
            var ignored = Enumerable.Range(first, count).Count(CanKeepOriginal);
            var reviewing = Enumerable.Range(first, count).Any(view.PastedPeriods.Contains);
            var (applyFrench, applyEnglish) = reviewing ? ("Appliquer la sélection", "Apply selection")
                : ("Appliquer les capacités", "Apply capacities");
            UiLanguage.Attach(apply, ContentControl.ContentProperty, applyFrench, applyEnglish);
            UiLanguage.Attach(apply, AutomationProperties.NameProperty, $"{applyFrench} · {name}", $"{applyEnglish} · {name}");
            removeLimit.Visibility = isStorage && constraint is not null ? Visibility.Visible : Visibility.Collapsed;
            removeLimit.IsEnabled = !pasteInProgress && unlimitedPeriods && resource.Element("additionalCapacity") is null;
            if (!removeLimit.IsEnabled && removeLimit.Visibility == Visibility.Visible)
                ToolTipService.SetToolTip(removeLimit, UiLanguage.Text("Un plafond est requis pour la capacité supplémentaire ou le coût fixe d’utilisation.", "A limit is required for additional capacity or a fixed usage cost."));
            apply.IsEnabled = !pasteInProgress && firstInvalid < 0 && hasDraft;
            status.Text = constraint is null && view.Draft.Count == 0 ? "" : firstInvalid < 0 ? (hasDraft ? UiLanguage.Text("Appliquez les capacités avant de quitter la fiche.", "Apply the capacities before leaving the record.") : "")
                : firstInvalid < first || firstInvalid >= first + count
                    ? $"La capacité de la période {firstInvalid + 1} doit être renseignée hors de la plage. Revenez à la vue d’ensemble pour la corriger."
                    : $"Première capacité à renseigner ou à corriger : période {firstInvalid + 1}.";
            if (constraint is null)
            {
                var placeholder = unlimitedPeriods || view.Draft.Count == 0 ? "∞" : UiLanguage.Text("À saisir", "To enter");
                foreach (var input in periodInputs.Values)
                    input.PlaceholderText = placeholder;
                if (view.Draft.Count > 0 && firstInvalid >= 0)
                    status.Text = $"Plafond en préparation. {status.Text}";
            }
            if (ignored > 0)
                status.Text = (status.Text + $" Valeurs collées invalides ignorées à l’application : {ignored}.").Trim();
            var excluded = Enumerable.Range(first, count).Count(index => valid[index] && view.ExcludedPeriods.Contains(index));
            if (excluded > 0)
                status.Text = (status.Text + $" Capacités décochées : {excluded}.").Trim();
            if (view.Draft.Keys.Any(index => index < first || index >= first + count))
                status.Text = (status.Text + " Les brouillons hors plage sont conservés.").Trim();
            status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static TextBlock CapacityCaption(string french, string english) =>
        UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, french, english);

    private static TextBlock CapacityText(string text) => UiCaptions.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, text);
}
