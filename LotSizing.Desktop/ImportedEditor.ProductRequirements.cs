using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private enum DemandRemovalScope { CurrentPeriod, SelectedPeriods, AllPeriods }

    private Border ProductRequirementsCard(int articleId, int horizon, XElement chain, IReadOnlyDictionary<int, XElement> articles,
        IReadOnlyDictionary<int, XElement> centers, ILookup<int?, XElement> linksByComponent, bool isFinished)
    {
        const int pageSize = 6;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
            TextBlock.TextProperty, "Demande d’échelon par période", "Echelon demand by period"));
        if (horizon is < 1 or > 10_000)
        {
            panel.Children.Add(Description("Renseignez un horizon valide pour calculer les besoins."));
            return InspectorCard(panel);
        }

        // Traverse only the ancestors of the displayed article, then calculate in parent-first order.
        var ancestors = new Dictionary<int, (int Parent, int Factor)[]>();
        var visit = new Queue<int>();
        visit.Enqueue(articleId);
        while (visit.TryDequeue(out var item))
        {
            if (ancestors.ContainsKey(item))
                continue;
            var links = new List<(int Parent, int Factor)>();
            var seen = new HashSet<int>();
            foreach (var link in linksByComponent[item])
            {
                if (GuidedSupplyNetwork.Id(link, "parentItemId") is not int parent || parent <= 0 ||
                    !articles.ContainsKey(parent) || !seen.Add(parent) ||
                    GuidedSupplyNetwork.Id(link, "quantity") is not int factor || factor <= 0)
                {
                    panel.Children.Add(Description("Vérifiez les références, les doublons et les coefficients des liens parents de cet article."));
                    return InspectorCard(panel);
                }
                links.Add((parent, factor));
                visit.Enqueue(parent);
            }
            ancestors.Add(item, links.ToArray());
        }

        var requirements = new Dictionary<int, double?[]>();
        var direct = GuidedSupplyNetwork.Records(chain, "demands").ToLookup(row => GuidedSupplyNetwork.Id(row, "itemId"));
        var directByArticle = new Dictionary<int, double?[]>();
        var children = ancestors.SelectMany(pair => pair.Value.Select(link => (link.Parent, Child: pair.Key))).ToLookup(link => link.Parent);
        var remaining = ancestors.ToDictionary(pair => pair.Key, pair => pair.Value.Length);
        foreach (var root in remaining.Where(pair => pair.Value == 0))
            visit.Enqueue(root.Key);
        while (visit.TryDequeue(out var item))
        {
            var quantities = new double?[horizon];
            Array.Fill(quantities, 0d);
            foreach (var group in direct[item].GroupBy(row => GuidedSupplyNetwork.Id(row, "distributionCenterId")))
            {
                var rows = group.Take(2).ToArray();
                if (rows.Length != 1 || group.Key is not int center || !centers.ContainsKey(center))
                {
                    Array.Fill(quantities, null);
                    break;
                }
                var periods = rows[0].Elements("quantities").Take(horizon + 1).ToArray();
                if (periods.Length > horizon)
                {
                    Array.Fill(quantities, null);
                    break;
                }
                for (var period = 0; period < horizon; period++)
                    quantities[period] = Finite(quantities[period] +
                        (period < periods.Length ? ReadDemandValue(periods[period]) : null));
            }
            directByArticle.Add(item, quantities);
            var gross = (double?[])quantities.Clone();
            foreach (var (parent, factor) in ancestors[item])
                for (var period = 0; period < horizon; period++)
                    gross[period] = Finite(gross[period] + requirements[parent][period] * factor);
            requirements.Add(item, gross);
            foreach (var link in children[item])
                if (--remaining[link.Child] == 0)
                    visit.Enqueue(link.Child);
        }
        if (!requirements.ContainsKey(articleId))
        {
            panel.Children.Add(Description("Un cycle dans la nomenclature empêche le calcul des besoins induits."));
            return InspectorCard(panel);
        }

        var parentRows = ancestors[articleId].OrderBy(link => ProductName(articles[link.Parent]), StringComparer.CurrentCultureIgnoreCase)
            .Select(link => (link.Parent, link.Factor, Name: ProductName(articles[link.Parent]),
                Values: requirements[link.Parent].Select(value => Finite(value * link.Factor)).ToArray())).ToArray();
        var induced = new double?[horizon];
        Array.Fill(induced, 0d);
        foreach (var parent in parentRows)
            for (var period = 0; period < horizon; period++)
                induced[period] = Finite(induced[period] + parent.Values[period]);

        panel.Children.Add(parentRows.Length == 0
            ? NotationText("Aucun assemblage parent. Le total correspond à la demande directe des dépôts.", "No parent assembly. The total is the direct demand from distribution centres.")
            : NotationText("Demande directe et besoins induits de la période, avant stocks et délais.", "Direct demand and dependent requirements for the period, before stock and lead times."));
        if (directByArticle[articleId].Any(value => value is null) || induced.Any(value => value is null))
            panel.Children.Add(Description("— indique une quantité indéterminée. Vérifiez les demandes manquantes, invalides, hors horizon ou ambiguës."));

        var rowsPanel = new StackPanel { Spacing = 3 };
        panel.Children.Add(rowsPanel);
        var chartSeries = new[] { (Name: "Demande directe", Values: directByArticle[articleId]) }
            .Concat(parentRows.Select(parent => (parent.Name, parent.Values)))
            .Select((line, index) => (line.Name, line.Values, Color: DemandSeriesColor(index))).ToArray();
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        foreach (var line in chartSeries)
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 5, Children =
                {
                    new Border { Width = 9, Height = 9, Background = line.Color, CornerRadius = new CornerRadius(2),
                        VerticalAlignment = VerticalAlignment.Center },
                    Description(line.Name)
                }
            });
        panel.Children.Add(new ScrollViewer
        {
            Visibility = parentRows.Length > 0 ? Visibility.Visible : Visibility.Collapsed, Content = legend, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        var plot = new Canvas { Height = 240, Visibility = parentRows.Length > 0 ? Visibility.Visible : Visibility.Collapsed };
        UiLanguage.Attach(plot, AutomationProperties.NameProperty, "Graphique empilé de la demande d’échelon par période", "Stacked echelon demand chart by period");
        panel.Children.Add(plot);

        var calculationOpen = false;
        var segmentActions = new Func<int, Task>?[] { ShowDirectDemand }.Concat(parentRows.Select(parent =>
            (Func<int, Task>)(period => ShowCalculation(parent.Parent, parent.Name, parent.Factor, parent.Values, period, 1)))).ToArray();
        var highlighted = productDemandPeriod is { } target && target.ArticleId == articleId && target.Period >= 0 && target.Period < horizon
            ? (int?)target.Period : null;
        var page = highlighted.GetValueOrDefault() / pageSize;
        var periodSummary = Description("");
        if (highlighted.HasValue)
            panel.Children.Insert(panel.Children.Count - 1, periodSummary);
        var previous = new Button { Content = "‹" };
        var next = new Button { Content = "›" };
        var range = Description("");
        if (horizon > pageSize)
            panel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, range, next }
            });
        previous.Click += (_, _) => { page--; Draw(); };
        next.Click += (_, _) => { page++; Draw(); };
        plot.SizeChanged += (_, _) => DrawPlot();
        Draw();
        var periodView = parentRows.Length > 0 ? (FrameworkElement)plot : rowsPanel;
        if (highlighted.HasValue)
            periodView.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() => periodView.StartBringIntoView(new BringIntoViewOptions
            {
                AnimationDesired = false, VerticalAlignmentRatio = 1
            }));
        return InspectorCard(panel);

        void Draw()
        {
            var first = page * pageSize;
            var count = Math.Min(pageSize, horizon - first);
            UiLanguage.Attach(range, TextBlock.TextProperty, $"Périodes {first + 1} à {first + count} sur {horizon}",
                $"Periods {first + 1} to {first + count} of {horizon}");
            previous.IsEnabled = first > 0;
            next.IsEnabled = first + count < horizon;
            rowsPanel.Children.Clear();
            var header = MakeRow(count);
            Put(header, 0, NotationText("Origine / période", "Source / period"));
            for (var column = 0; column < count; column++)
                Put(header, column + 1, Description((first + column + 1).ToString(), centered: true));
            rowsPanel.Children.Add(new Border
            {
                Child = header, Background = TableAppearance.Surface(true), CornerRadius = TableAppearance.Radius,
                Padding = new Thickness(8, 6, 8, 6)
            });

            AddRow(rowsPanel, count, first, NotationText("Demande directe des dépôts", "Direct demand from distribution centres"), directByArticle[articleId], editPeriod: ShowDirectDemand);
            foreach (var parent in parentRows)
            {
                var button = new Button { Content = $"{parent.Name}  × {parent.Factor}  ›", Padding = new Thickness(5, 3, 5, 3) };
                AutomationProperties.SetName(button, $"Voir le calcul de {parent.Name}");
                button.Click += async (_, _) =>
                {
                    if (!busy)
                        await ShowCalculation(parent.Parent, parent.Name, parent.Factor, parent.Values, first, count);
                };
                AddRow(rowsPanel, count, first, button, parent.Values);
            }
            if (!isFinished || induced.Any(value => value != 0d))
                AddRow(rowsPanel, count, first, NotationText("Total des besoins induits", "Total dependent requirements"), induced);
            AddRow(rowsPanel, count, first, NotationText("Demande d’échelon · direct + induit", "Echelon demand · direct + dependent"), requirements[articleId], highlight: true);
            DrawPlot();
        }

        void DrawPlot()
        {
            var first = page * pageSize;
            var count = Math.Min(pageSize, horizon - first);
            var totals = requirements[articleId];
            var inView = highlighted is int chartPeriod && chartPeriod >= first && chartPeriod < first + count;
            periodSummary.Visibility = inView ? Visibility.Visible : Visibility.Collapsed;
            if (inView)
                periodSummary.Text = $"Période {highlighted!.Value + 1}  ·  Demande d’échelon : {Format(totals[highlighted.Value])} unités";
            if (parentRows.Length == 0)
                return;
            var visible = chartSeries.Select(line => (line.Name, line.Color,
                Values: Enumerable.Range(first, count).Select(period => totals[period].HasValue
                    ? line.Values[period].GetValueOrDefault() : double.NaN).ToArray())).ToArray();
            RenderDemandChart(plot, first, count, visible, grouped: true, showLabels: true, stacked: true,
                axisTitle: "Demande d’échelon (unités)", segmentActions: segmentActions, highlightedPeriod: highlighted);
        }

        async Task ShowDirectDemand(int period)
        {
            if (busy || calculationOpen || document is not { } instance)
                return;

            var initialSnapshot = modelSnapshot;
            var product = ProductName(articles[articleId]);
            var body = new StackPanel { Spacing = 10, MinWidth = 420 };
            body.Children.Add(Description(product));
            body.Children.Add(Description("Quantités demandées par dépôt (unités)"));
            var rows = new StackPanel { Spacing = 8 };
            var links = new List<Button>();
            var removals = new List<DropDownButton>();
            (string Name, int CenterId, DemandRemovalScope Scope, (XElement Cell, int Period, double Quantity)[] Values)? removal = null;
            var editors = new List<(XElement Demand, TextBox Input, TextBlock Error, string Initial, double? Quantity)>();
            (XElement Center, XElement Demand)? selected = null;
            (XElement Demand, string Name)? batch = null;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = $"Demande directe · Période {period + 1}",
                Content = body, CloseButtonText = UiLanguage.Text("Fermer", "Close"),
                PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), IsPrimaryButtonEnabled = false
            };
            var total = Description("");
            total.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var add = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Ajouter une demande à un dépôt", "Add demand at a depot");
            var byCenter = direct[articleId].ToLookup(demand => GuidedSupplyNetwork.Id(demand, "distributionCenterId"));
            foreach (var group in byCenter.Where(group => group.Key is int id && centers.ContainsKey(id))
                .OrderBy(group => NodeTitle(centers[group.Key!.Value]), StringComparer.CurrentCultureIgnoreCase))
            {
                var id = group.Key!.Value;
                var center = centers[id];
                var name = (string?)center.Attribute("name") ?? NodeTitle(center);
                var demand = group.First();
                if (group.Skip(1).Any())
                {
                    rows.Children.Add(Description($"{name} · Plusieurs demandes pour cet article. Corrigez le doublon dans Distribution."));
                    continue;
                }

                var quantity = demand.Elements("quantities").ElementAtOrDefault(period) is { } cell
                    ? ReadDemandValue(cell) : null;
                var input = new TextBox
                {
                    Width = 115, Text = quantity?.ToString("R", CultureInfo.CurrentCulture) ?? "",
                    PlaceholderText = UiLanguage.Text("Manquante", "Missing")
                };
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                AutomationProperties.SetName(input, $"Quantité · {name} · Période {period + 1}");
                input.GotFocus += (_, _) => input.SelectAll();
                var error = Description(UiLanguage.Text("Saisissez un nombre positif ou nul.", "Enter a nonnegative number."));
                error.Visibility = Visibility.Collapsed;
                error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                editors.Add((demand, input, error, input.Text, quantity));
                input.TextChanged += (_, _) => UpdateConfirmation();

                var open = new Button { Content = new SymbolIcon(Symbol.Forward) };
                links.Add(open);
                AutomationProperties.SetName(open, $"Ouvrir {name}, {product}, période {period + 1}");
                ToolTipService.SetToolTip(open, "Ouvrir la fiche du dépôt");
                open.Click += (_, _) =>
                {
                    selected = (center, demand);
                    dialog.Hide();
                };

                var editPeriods = new Button { Content = new SymbolIcon(Symbol.Edit) };
                var editLabel = $"Modifier plusieurs périodes · {name}";
                AutomationProperties.SetName(editPeriods, editLabel);
                ToolTipService.SetToolTip(editPeriods, editLabel);
                links.Add(editPeriods);
                editPeriods.Click += (_, _) =>
                {
                    batch = (demand, $"{name} · Réf. {id}");
                    dialog.Hide();
                };

                var positive = demand.Elements("quantities").Take(horizon)
                    .Select((value, index) => (Cell: value, Period: index, Quantity: ReadDemandValue(value).GetValueOrDefault()))
                    .Where(value => value.Quantity > 0).ToArray();
                var remove = new DropDownButton { Content = new SymbolIcon(Symbol.Delete), IsEnabled = false };
                var menu = new MenuFlyout();
                remove.Flyout = menu;
                var removeLabel = $"Supprimer des demandes · {name}";
                AutomationProperties.SetName(remove, removeLabel);
                ToolTipService.SetToolTip(remove, removeLabel);
                if (positive.Length > 0)
                    removals.Add(remove);

                AddRemoval(UiLanguage.Format("Supprimer pour la période {0}", "Remove for period {0}", period + 1), DemandRemovalScope.CurrentPeriod,
                    positive.Where(value => value.Period == period).ToArray());
                AddRemoval(UiLanguage.Text("Choisir les périodes à supprimer", "Choose periods to remove"), DemandRemovalScope.SelectedPeriods, positive);
                AddRemoval(UiLanguage.Text("Supprimer pour toutes les périodes", "Remove for all periods"), DemandRemovalScope.AllPeriods, positive);

                void AddRemoval(string label, DemandRemovalScope scope, (XElement Cell, int Period, double Quantity)[] values)
                {
                    var item = new MenuFlyoutItem { Text = label, IsEnabled = values.Length > 0 };
                    item.Click += (_, _) =>
                    {
                        removal = (name, id, scope, values);
                        dialog.Hide();
                    };
                    menu.Items.Add(item);
                }

                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Put(row, 0, Description($"{name} · Réf. {id}"));
                Put(row, 1, input);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Put(row, 2, editPeriods);
                Put(row, 3, open);
                Put(row, 4, remove);
                rows.Children.Add(new StackPanel { Children = { row, error } });
            }
            body.Children.Add(new ScrollViewer
            {
                Content = rows, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            body.Children.Add(total);
            body.Children.Add(add);
            var adding = false;
            add.Click += (_, _) =>
            {
                adding = true;
                dialog.Hide();
            };
            UpdateConfirmation();

            calculationOpen = true;
            ContentDialogResult result;
            try { result = await dialog.ShowAsync(); }
            finally { calculationOpen = false; }

            if (busy || !ReferenceEquals(document, instance) || initialSnapshot != modelSnapshot)
                return;
            if (removal is { } removed)
            {
                var choose = removed.Scope == DemandRemovalScope.SelectedPeriods;
                var labels = removed.Values.Select(value =>
                    choose ? $"Période {value.Period + 1}   ·   {Format(value.Quantity)} unités" : $"Période {value.Period + 1}   ·   {Format(value.Quantity)} → 0").ToArray();
                var affected = new ListView
                {
                    SelectionMode = choose ? ListViewSelectionMode.Multiple : ListViewSelectionMode.None,
                    IsMultiSelectCheckBoxEnabled = choose, MaxHeight = 220, ItemsSource = labels
                };
                AutomationProperties.SetName(affected, "Périodes concernées et quantités");
                var summary = Description("");
                var confirmation = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = removed.Scope switch
                    {
                        DemandRemovalScope.SelectedPeriods => "Choisir les périodes à supprimer",
                        DemandRemovalScope.AllPeriods => "Supprimer toutes ces demandes ?",
                        _ => "Supprimer cette demande ?"
                    },
                    Content = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            Description($"{product} · {removed.Name} · Réf. {removed.CenterId}"),
                            Description(choose ? "Seules les périodes cochées seront remises à zéro." : "Quantités positives ramenées à zéro (unités)"),
                            affected,
                            summary,
                            Description("L’article reste référencé dans le dépôt. Les données d’approvisionnement sont conservées.")
                        }
                    },
                    PrimaryButtonText = UiLanguage.Text("Supprimer", "Delete"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                    DefaultButton = ContentDialogButton.Close
                };
                summary.Visibility = choose ? Visibility.Visible : Visibility.Collapsed;
                affected.SelectionChanged += (_, _) => UpdateSelection();
                UpdateSelection();

                calculationOpen = true;
                ContentDialogResult confirmed;
                try { confirmed = await confirmation.ShowAsync(); }
                finally { calculationOpen = false; }

                if (confirmed != ContentDialogResult.Primary || busy || !ReferenceEquals(document, instance) ||
                    initialSnapshot != modelSnapshot)
                    return;

                var checkedLabels = affected.SelectedItems.OfType<string>().ToHashSet();
                var values = choose
                    ? removed.Values.Where((_, index) => checkedLabels.Contains(labels[index])).ToArray()
                    : removed.Values;
                if (values.Length == 0)
                    return;

                foreach (var value in values)
                    value.Cell.Value = "0";
                var scope = removed.Scope switch
                {
                    DemandRemovalScope.AllPeriods => "Toutes les périodes",
                    _ when values.Length == 1 => $"Période {values[0].Period + 1}",
                    _ => $"{values.Length} périodes sélectionnées"
                };
                RefreshProduct($"Suppression de la demande · {removed.Name} · {scope}");
                return;

                void UpdateSelection()
                {
                    var count = affected.SelectedItems.Count;
                    confirmation.IsPrimaryButtonEnabled = !choose || count > 0;
                    summary.Text = count == 0 ? "Cochez les périodes à supprimer."
                        : count == 1 ? "1 période sélectionnée" : $"{count} périodes sélectionnées";
                }
            }
            if (batch is { } targetBatch)
            {
                calculationOpen = true;
                try
                {
                    if (await EditDepotPeriods(targetBatch.Demand, product, targetBatch.Name, period, instance, initialSnapshot))
                        RefreshProduct($"Demandes · {product} · {targetBatch.Name} · Plusieurs périodes");
                }
                finally { calculationOpen = false; }
                return;
            }
            if (adding)
            {
                await CorrectMissingProductDemand(articles[articleId], centers, fixedPeriod: period);
                return;
            }
            if (selected is { } target)
            {
                OpenDemandCell(target.Center, target.Demand, period, productId: articleId);
                return;
            }
            if (result != ContentDialogResult.Primary)
                return;

            var changes = editors.Where(editor => editor.Input.Text != editor.Initial)
                .Select(editor => (Editor: editor, Valid: TryDemandQuantity(editor.Input.Text, out var amount), Amount: amount))
                .ToArray();
            if (changes.Any(change => !change.Valid))
                return;
            foreach (var change in changes.Where(change => change.Amount != change.Editor.Quantity))
                SetDemandGridValue(change.Editor.Demand, period, change.Amount.ToString("R", CultureInfo.InvariantCulture));

            RefreshProduct($"Demande · {product} · Période {period + 1}");

            void RefreshProduct(string label)
            {
                productDemandPeriod = (articleId, period);
                Changed(label);
                OpenSheet(1);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }

            void UpdateConfirmation()
            {
                var valid = true;
                var edited = false;
                double? sum = editors.Count == byCenter.Count ? 0 : null;
                foreach (var editor in editors)
                {
                    var changed = editor.Input.Text != editor.Initial;
                    double? amount = editor.Quantity;
                    if (changed)
                    {
                        amount = TryDemandQuantity(editor.Input.Text, out var parsed) ? parsed : null;
                        edited |= amount.HasValue && amount != editor.Quantity;
                    }
                    var invalid = changed && !amount.HasValue;
                    editor.Error.Visibility = invalid ? Visibility.Visible : Visibility.Collapsed;
                    valid &= !invalid;
                    sum = Finite(sum + amount);
                }
                dialog.IsPrimaryButtonEnabled = valid && edited;
                add.IsEnabled = !edited && valid;
                foreach (var open in links)
                    open.IsEnabled = !edited && valid;
                foreach (var remove in removals)
                    remove.IsEnabled = !edited && valid;
                total.Text = $"Total de la demande directe · {Format(sum)} unités";
            }
        }

        async Task ShowCalculation(int parent, string name, int factor, double?[] contribution, int first, int count)
        {
            if (busy || calculationOpen)
                return;

            var body = new StackPanel { Spacing = 8, MinWidth = 440 };
            body.Children.Add(Description($"{name} utilise {factor} unité(s) de {ProductName(articles[articleId])} par unité."));
            body.Children.Add(Description("Demande d’échelon du parent × coefficient de nomenclature = besoin induit pour l’article."));
            var calculations = new ListView { SelectionMode = ListViewSelectionMode.None, MaxHeight = 350 };
            ScrollViewer.SetHorizontalScrollMode(calculations, ScrollMode.Disabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(calculations, ScrollBarVisibility.Disabled);
            for (var period = first; period < first + count; period++)
            {
                var external = directByArticle[parent][period];
                var upstream = ancestors[parent].Aggregate((double?)0,
                    (total, link) => Finite(total + requirements[link.Parent][period] * link.Factor));
                var gross = requirements[parent][period];
                var formula = gross.HasValue
                    ? $"{Format(gross)} × {factor} = {Format(contribution[period])} unité(s)"
                    : "Calcul indéterminé";
                var lines = new StackPanel
                {
                    Spacing = 2, Margin = new Thickness(0, 3, 0, 3),
                    Children =
                    {
                        Description($"Période {period + 1}  ·  {formula}"),
                        Description($"Demande directe du parent : {Format(external)}  ·  Besoin de ses propres parents : {Format(upstream)}")
                    }
                };
                foreach (var link in ancestors[parent])
                {
                    var requirement = requirements[link.Parent][period];
                    lines.Children.Add(Description($"{ProductName(articles[link.Parent])} : {Format(requirement)} × {link.Factor} = {Format(Finite(requirement * link.Factor))}"));
                }
                calculations.Items.Add(lines);
            }
            body.Children.Add(calculations);
            await ShowRequirementsDialog(count == 1 ? $"Calcul · {name} · Période {first + 1}" : $"Calcul · {name}", body);
        }

        async Task ShowRequirementsDialog(string title, UIElement body)
        {
            if (busy || calculationOpen)
                return;

            calculationOpen = true;
            try
            {
                await new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = title, Content = body, CloseButtonText = UiLanguage.Text("Fermer", "Close")
                }.ShowAsync();
            }
            finally { calculationOpen = false; }
        }

        static double? Finite(double? value) => value is double number && double.IsFinite(number) ? number : null;
        static string Format(double? value) => value?.ToString("G12", CultureInfo.CurrentCulture) ?? "—";
        static TextBlock Description(string text, bool centered = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = centered ? TextAlignment.Center : TextAlignment.Left
        };
        static Grid MakeRow(int count)
        {
            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) });
            for (var column = 0; column < count; column++)
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return row;
        }
        static void AddRow(StackPanel parent, int count, int first, FrameworkElement title, double?[] values, bool highlight = false, Func<int, Task>? editPeriod = null)
        {
            var row = MakeRow(count);
            Put(row, 0, title);
            for (var column = 0; column < count; column++)
            {
                var period = first + column;
                var label = Format(values[period]);
                if (editPeriod is not null)
                {
                    var edit = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Center };
                    Func<string> actionName = () => UiLanguage.Format("Modifier la demande directe · Période {0}",
                        "Edit direct demand · Period {0}", period + 1);
                    UiLanguage.AttachDynamic(edit, AutomationProperties.NameProperty, actionName);
                    UiLanguage.AttachDynamic(edit, ToolTipService.ToolTipProperty, actionName);
                    edit.Click += async (_, _) => await editPeriod(period);
                    Put(row, column + 1, edit);
                    continue;
                }

                var cell = Description(label, centered: true);
                if (highlight)
                    cell.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                Put(row, column + 1, cell);
            }
            parent.Children.Add(new Border
            {
                Child = row, Padding = new Thickness(8, 5, 8, 5), CornerRadius = TableAppearance.Radius,
                Background = highlight ? Brush(229, 239, 250) : TableAppearance.Surface(false)
            });
        }
    }
}
