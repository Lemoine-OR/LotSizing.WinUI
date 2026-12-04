using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.ApplicationModel.DataTransfer;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private Action? refreshDemandChartMode;
    private readonly Dictionary<int, (int PeriodPage, int ArticlePage, HashSet<(int? ItemId, int Occurrence)>? ChartItems, bool Grouped, bool Labels)> demandGridViews = [];

    internal event EventHandler<DemandWorkbook>? DemandExportRequested;
    internal Func<Task<DemandWorkbookImport?>>? PickDemandWorkbook { get; set; }

    private void AddDemandGrid(XElement chain, XElement[] demands)
    {
        const int periodsPerPage = 10;
        const int articlesPerPage = 18;
        var center = current;
        var content = new StackPanel { Spacing = 9 };
        content.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Demandes par période", "Demand by period"));
        var returnToProduct = CreateProductReturnButton();
        if (returnToProduct is not null)
            content.Children.Add(returnToProduct);
        if (demands.Length == 0)
        {
            content.Children.Add(UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Aucune demande pour ce centre.", "No demand for this centre."));
            Fields.Children.Add(InspectorCard(content));
            return;
        }

        if (GuidedSupplyNetwork.Id(chain, "planningHorizon") is not (> 0 and <= 10_000))
        {
            content.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Renseignez un horizon valide pour afficher la grille.", "Set a valid planning horizon to show the grid."));
            Fields.Children.Add(InspectorCard(content));
            AddCollection("Séries de demande", demands, null);
            return;
        }

        var horizon = GuidedSupplyNetwork.Id(chain, "planningHorizon")!.Value;
        var items = GuidedSupplyNetwork.Records(chain, "items").GroupBy(item => GuidedSupplyNetwork.Id(item))
            .Where(group => group.Key is > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key!.Value, group => ProductName(group.Single()));
        var occurrences = new Dictionary<int, int>();
        var series = demands.Select(demand =>
        {
            var itemId = GuidedSupplyNetwork.Id(demand, "itemId");
            var name = itemId is int id && items.TryGetValue(id, out var title) ? title : "Référence à vérifier";
            var occurrenceIndex = itemId.GetValueOrDefault();
            var occurrence = occurrences.GetValueOrDefault(occurrenceIndex) + 1;
            occurrences[occurrenceIndex] = occurrence;
            return (Record: demand, Name: name, ItemId: itemId, ChartKey: (itemId, occurrence));
        }).ToArray();

        content.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty,
            "Maj+clic ou Maj+flèches pour sélectionner un bloc. Ctrl+C pour copier, Ctrl+V pour coller. Clic droit pour les statistiques.",
            "Use Shift+click or Shift+arrow keys to select a range. Press Ctrl+C to copy and Ctrl+V to paste. Right-click for statistics."));
        var (periodControls, periodLabel, previousPeriod, nextPeriod) = Pager("Périodes");
        var (articleControls, articleLabel, previousArticle, nextArticle) = Pager("Articles");
        if (horizon > periodsPerPage)
            content.Children.Add(periodControls);
        if (series.Length > articlesPerPage)
            content.Children.Add(articleControls);
        var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        content.Children.Add(warning);
        var table = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Left };
        content.Children.Add(table);
        var export = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Exporter vers Excel", "Export to Excel");
        var import = UiLanguage.Attach(new Button { IsEnabled = PickDemandWorkbook is not null }, ContentControl.ContentProperty, "Réimporter depuis Excel", "Import from Excel");
        var control = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Contrôle multi-dépôts", "Cross-depot review");
        control.Click += (_, _) => { if (!busy) ShowDemandControl(chain); };
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { export, import, control } };
        if (returnToProduct is not null)
        {
            content.Children.Remove(returnToProduct);
            commands.Children.Insert(0, returnToProduct);
        }
        content.Children.Insert(1, commands);
        Fields.Children.Add(InspectorCard(content));

        Button? CreateProductReturnButton()
        {
            if (productDemandReturn is not { } origin || origin.CenterId != GuidedSupplyNetwork.Id(center))
                return null;

            var button = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Retour à l’article", "Back to the item");
            button.Click += (_, _) =>
            {
                if (busy || document is null || !ReferenceEquals(current, center))
                    return;
                var candidates = GuidedSupplyNetwork.Records(chain, "items")
                    .Where(item => GuidedSupplyNetwork.Id(item) == origin.ArticleId).Take(2).ToArray();
                if (candidates.Length != 1)
                {
                    SetResult("L’article d’origine ne peut plus être identifié.", InfoBarSeverity.Warning);
                    return;
                }
                selectedProduct = candidates[0];
                productDemandPeriod = (origin.ArticleId, origin.Period);
                OpenSheet(1);
                if (DiagramHistoryButton.IsEnabled)
                    DiagramHistoryButton.Focus(FocusState.Programmatic);
            };
            return button;
        }

        var centerId = GuidedSupplyNetwork.Id(center)!.Value;
        var view = demandGridViews.GetValueOrDefault(centerId);
        var selectedItems = view.ChartItems ?? series.Take(4).Select(entry => entry.ChartKey).ToHashSet();
        var chart = new StackPanel { Spacing = 8 };
        var title = UiLanguage.Attach(new TextBlock
        {
            FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        }, TextBlock.TextProperty, "Évolution des demandes", "Demand over time");
        var chartRange = new TextBlock { FontSize = 12, Opacity = 0.75 };
        var mode = new ComboBox();
        void RefreshModeLabels()
        {
            var selected = view.Grouped ? 1 : 0;
            mode.ItemsSource = new[]
            {
                UiLanguage.Text("Courbes", "Lines"),
                UiLanguage.Text("Histogramme groupé", "Grouped bars")
            };
            mode.SelectedIndex = selected;
        }
        RefreshModeLabels();
        refreshDemandChartMode = RefreshModeLabels;
        mode.Unloaded += (_, _) =>
        {
            if (refreshDemandChartMode == RefreshModeLabels)
                refreshDemandChartMode = null;
        };
        UiLanguage.Attach(mode, AutomationProperties.NameProperty, "Type de graphique des demandes", "Demand chart type");
        var labels = UiLanguage.Attach(new CheckBox { IsChecked = view.Labels }, ContentControl.ContentProperty, "Afficher les quantités", "Show quantities");
        var chartHeader = new Grid { ColumnSpacing = 12 };
        chartHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chartHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Put(chartHeader, 0, title);
        Put(chartHeader, 1, new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children = { mode, labels }
        });
        chart.Children.Add(chartHeader);
        chart.Children.Add(chartRange);

        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var legendScroll = new ScrollViewer
        {
            Content = legend, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        chart.Children.Add(legendScroll);

        var chartBody = new Canvas { Height = 240 };
        UiLanguage.Attach(chartBody, AutomationProperties.NameProperty, "Graphique des quantités demandées par période", "Chart of demand quantities by period");
        chart.Children.Add(chartBody);
        Fields.Children.Add(InspectorCard(chart));

        var visibleInputs = new Dictionary<(int Article, int Period), TextBox>();
        (int Article, int Period)? anchor = null;
        (int Article, int Period)? active = null;
        TextBox? extendedFocusTarget = null;
        var pastePending = false;
        TextBox? rejectedInput = null;
        var periodPage = Math.Min(view.PeriodPage, (horizon - 1) / periodsPerPage);
        var articlePage = Math.Min(view.ArticlePage, (series.Length - 1) / articlesPerPage);
        var jump = demandControlTarget;
        demandControlTarget = null;
        var jumpRow = jump.HasValue ? Array.FindIndex(series, entry => ReferenceEquals(entry.Record, jump.Value.Demand)) : -1;
        if (jumpRow >= 0 && jump!.Value.Period >= 0 && jump.Value.Period < horizon)
        {
            articlePage = jumpRow / articlesPerPage;
            periodPage = jump.Value.Period / periodsPerPage;
        }
        var colors = series.Select((_, index) => DemandSeriesColor(index)).ToArray();
        import.Click += async (_, _) =>
        {
            if (busy || PickDemandWorkbook is not { } pick || document is null)
                return;

            import.IsEnabled = false;
            try
            {
                var workbook = await pick();
                if (workbook is null || !ReferenceEquals(current, center) || busy)
                    return;
                var baseline = document.Snapshot();
                var rows = series.Select(entry => (entry.Record, entry.Name, entry.ItemId)).ToArray();
                if (await PreviewDemandImport(workbook, chain, center!, horizon, rows, baseline))
                {
                    Draw();
                    Report(UiLanguage.Text("Les quantités du classeur ont été appliquées. Ctrl+Z annule l’import.", "The workbook quantities were applied. Press Ctrl+Z to undo the import."), false);
                }
            }
            finally { import.IsEnabled = true; }
        };
        export.Click += (_, _) =>
        {
            if (busy)
                return;

            var first = periodPage * periodsPerPage;
            var count = Math.Min(horizon - first, periodsPerPage);
            var rows = series.Select((entry, index) =>
            {
                var values = entry.Record.Elements("quantities").Take(horizon).Select(ReadDemandValue).ToList();
                while (values.Count < horizon)
                    values.Add(null);
                var color = colors[index].Color;
                return new DemandWorkbookRow(entry.ItemId, entry.Name, values,
                    selectedItems.Contains(entry.ChartKey), $"{color.R:X2}{color.G:X2}{color.B:X2}");
            }).ToArray();
            DemandExportRequested?.Invoke(this, new DemandWorkbook((string?)center?.Attribute("name") ?? NodeTitle(center!), horizon, first, count,
                mode.SelectedIndex == 1, labels.IsChecked == true, rows));
        };
        previousPeriod.Click += (_, _) => { periodPage--; DrawPage(); };
        nextPeriod.Click += (_, _) => { periodPage++; DrawPage(); };
        previousArticle.Click += (_, _) => { articlePage--; DrawPage(); };
        nextArticle.Click += (_, _) => { articlePage++; DrawPage(); };
        for (var index = 0; index < series.Length; index++)
        {
            var entry = series[index];
            var swatch = new Border
            {
                Background = colors[index], Width = 12, Height = 4, CornerRadius = new CornerRadius(2),
                VerticalAlignment = VerticalAlignment.Center
            };
            var toggle = new CheckBox
            {
                IsChecked = selectedItems.Contains(entry.ChartKey),
                MinWidth = 0, Padding = new Thickness(5, 4, 8, 4),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7,
                    Children = { swatch, new TextBlock { Text = entry.Name } }
                }
            };
            AutomationProperties.SetName(toggle, $"Afficher {entry.Name}, référence {entry.ItemId}");
            toggle.Click += (_, _) =>
            {
                if (toggle.IsChecked == true)
                    selectedItems.Add(entry.ChartKey);
                else
                    selectedItems.Remove(entry.ChartKey);
                DrawChart();
            };
            legend.Children.Add(toggle);
        }
        mode.SelectionChanged += (_, _) => DrawChart();
        labels.Click += (_, _) => DrawChart();
        chartBody.SizeChanged += (_, _) => DrawChart();
        Draw();
        if (jumpRow >= 0 && visibleInputs.TryGetValue((jumpRow, jump!.Value.Period), out var jumpCell))
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!ReferenceEquals(current, center) || !IsWithin(jumpCell, table))
                    return;
                jumpCell.Focus(FocusState.Programmatic);
                jumpCell.StartBringIntoView();
            });

        void DrawChart()
        {
            var first = periodPage * periodsPerPage;
            var count = Math.Min(horizon - first, periodsPerPage);
            var grouped = mode.SelectedIndex == 1;
            var showLabels = labels.IsChecked == true;
            demandGridViews[centerId] = (periodPage, articlePage, selectedItems, grouped, showLabels);
            var range = $"Périodes {first + 1} à {first + count} sur {horizon}";
            var lines = series.Select((entry, index) => (entry, index))
                .Where(row => selectedItems.Contains(row.entry.ChartKey))
                .Select(row =>
                {
                    var values = row.entry.Record.Elements("quantities").Skip(first).Take(count)
                        .Select(node => double.TryParse(node.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                            double.IsFinite(value) && value >= 0 ? value : double.NaN).ToArray();
                    var existingCount = values.Length;
                    Array.Resize(ref values, count);
                    Array.Fill(values, double.NaN, existingCount, count - existingCount);
                    return (row.entry.Name, Color: colors[row.index], Values: values);
                }).ToArray();
            var hasGaps = lines.Any(line => line.Values.Any(value => !double.IsFinite(value)));
            var rangeEnglish = $"Periods {first + 1} to {first + count} of {horizon}";
            UiLanguage.Attach(chartRange, TextBlock.TextProperty,
                hasGaps ? $"{range} · Les valeurs manquantes ou invalides interrompent la courbe."
                    : $"{range} · Cliquez sur un article pour afficher ou masquer sa courbe.",
                hasGaps ? $"{rangeEnglish} · Missing or invalid values leave gaps in the line."
                    : $"{rangeEnglish} · Select an item to show or hide its line.");
            RenderDemandChart(chartBody, first, count, lines, grouped, showLabels);
        }

        bool InSelection(int article, int period) => anchor is { } start && active is { } end &&
            article >= Math.Min(start.Article, end.Article) && article <= Math.Max(start.Article, end.Article) &&
            period >= Math.Min(start.Period, end.Period) && period <= Math.Max(start.Period, end.Period);

        IEnumerable<double?[]> SelectedRows()
        {
            if (anchor is not { } start || active is not { } end)
                yield break;
            var first = Math.Min(start.Period, end.Period);
            var count = Math.Abs(start.Period - end.Period) + 1;
            for (var article = Math.Min(start.Article, end.Article); article <= Math.Max(start.Article, end.Article); article++)
            {
                var row = series[article].Record.Elements("quantities").Skip(first).Take(count).Select(ReadDemandValue).ToList();
                while (row.Count < count)
                    row.Add(null);
                yield return row.ToArray();
            }
        }

        void RefreshSelection()
        {
            var selectionBrush = Brush(221, 237, 252);
            foreach (var (position, input) in visibleInputs)
            {
                if (InSelection(position.Article, position.Period))
                    input.Background = selectionBrush;
                else
                    input.ClearValue(Control.BackgroundProperty);
            }
        }

        void FillSelectionMenu(MenuFlyout menu, int article, int period, TextBox source)
        {
            if (!InSelection(article, period))
                SelectCell(article, period, false);

            // The TextBox may receive focus after its flyout has started opening.
            extendedFocusTarget = source;
            var selectedRows = SelectedRows().ToArray();
            menu.Items.Clear();
            var copy = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Copy) }, MenuFlyoutItem.TextProperty, "Copier la sélection");
            copy.Click += (_, _) => CopyRows(selectedRows);
            var paste = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Paste) }, MenuFlyoutItem.TextProperty, "Coller à partir de cette cellule");
            paste.Click += async (_, _) => await PasteBlock(article, period, source);
            menu.Items.Add(copy);
            menu.Items.Add(paste);
            menu.Items.Add(new MenuFlyoutSeparator());
            var gridValues = selectedRows.SelectMany(row => row).ToArray();
            var values = gridValues.OfType<double>().ToArray();
            var count = values.Length;
            var maximum = values.DefaultIfEmpty(0).Max();
            var mean = maximum == 0 ? 0 : Math.Min(1, values.Sum(value => value / maximum) / count) * maximum;
            var sum = values.Sum();
            AddStatistic("Nombre de valeurs", count.ToString("N0", CultureInfo.CurrentCulture));
            if (count > 0)
            {
                AddStatistic("Somme", double.IsFinite(sum) ? Format(sum) : "hors plage");
                AddStatistic("Moyenne", Format(mean));
                AddStatistic("Minimum", Format(values.Min()));
                AddStatistic("Maximum", Format(maximum));
            }
            if (gridValues.Length > count)
                AddStatistic("Valeurs invalides", (gridValues.Length - count).ToString("N0", CultureInfo.CurrentCulture));

            static string Format(double value) => value.ToString("G12", CultureInfo.CurrentCulture);

            void AddStatistic(string title, string value)
            {
                var item = new MenuFlyoutItem { Text = $"{UiCaptions.Get(title)}  ·  {value}" };
                UiLanguage.Attach(item, ToolTipService.ToolTipProperty, "Copier ce résultat", "Copy this result");
                item.Click += (_, _) => CopyText(value);
                menu.Items.Add(item);
            }
        }

        void CopySelection()
        {
            if (!busy && active.HasValue)
                CopyRows(SelectedRows().ToArray());
        }

        void CopyRows(double?[][] rows)
        {
            if (busy)
                return;
            var text = string.Join("\r\n", rows.Select(row => string.Join("\t",
                row.Select(value => value?.ToString("G", CultureInfo.CurrentCulture) ?? ""))));
            if (CopyText(text) && rows.Any(row => row.Any(value => !value.HasValue)))
                Report(UiLanguage.Text("Les valeurs invalides ont été copiées comme cellules vides.", "Invalid values were copied as empty cells."), true);
        }

        bool CopyText(string text)
        {
            try
            {
                var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
                data.SetText(text);
                Clipboard.SetContent(data);
                Clipboard.Flush();
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Report("Impossible d’écrire dans le presse-papiers. Réessayez.", true);
                return false;
            }
        }

        void SelectCell(int article, int period, bool extend)
        {
            active = (article, period);
            if (!extend || anchor is null)
                anchor = active;
            RefreshSelection();
        }

        void DrawPage()
        {
            anchor = null;
            active = null;
            Draw();
        }

        void Draw()
        {
            fields.RemoveAll(field => IsWithin(field.Input, table));
            table.Children.Clear();
            visibleInputs.Clear();
            warning.Visibility = Visibility.Collapsed;
            rejectedInput = null;
            var periodStart = periodPage * periodsPerPage;
            var periodCount = Math.Min(horizon - periodStart, periodsPerPage);
            var articleStart = articlePage * articlesPerPage;
            var articleCount = Math.Min(series.Length - articleStart, articlesPerPage);
            UiLanguage.Attach(periodLabel, TextBlock.TextProperty, $"Périodes {periodStart + 1} à {periodStart + periodCount} sur {horizon}",
                $"Periods {periodStart + 1} to {periodStart + periodCount} of {horizon}");
            UiLanguage.Attach(articleLabel, TextBlock.TextProperty, $"Articles {articleStart + 1} à {articleStart + articleCount} sur {series.Length}",
                $"Items {articleStart + 1} to {articleStart + articleCount} of {series.Length}");
            previousPeriod.IsEnabled = periodStart > 0;
            nextPeriod.IsEnabled = periodStart + periodCount < horizon;
            previousArticle.IsEnabled = articleStart > 0;
            nextArticle.IsEnabled = articleStart + articleCount < series.Length;

            var header = MakeRow(heading: true);
            Put(header, 0, UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(7, 0, 0, 0) }, TextBlock.TextProperty, "Article / période", "Item / period"));
            for (var column = 0; column < periodCount; column++)
                Put(header, column + 1, new TextBlock
                {
                    Text = (periodStart + column + 1).ToString(CultureInfo.CurrentCulture), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextAlignment = TextAlignment.Center
                });
            table.Children.Add(header);

            var cells = new TextBox?[articleCount, periodCount];
            for (var row = 0; row < articleCount; row++)
            {
                var entry = series[articleStart + row];
                var line = MakeRow();
                var values = entry.Record.Elements("quantities").ToArray();
                var details = new Button
                {
                    Padding = new Thickness(7, 4, 6, 4), HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel { Children =
                    {
                        new TextBlock { Text = entry.Name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                        new TextBlock { Text = entry.ItemId is int id ? $"Réf. {id}" : "Référence absente", FontSize = 11 }
                    } }
                };
                UiLanguage.Attach(details, AutomationProperties.NameProperty, $"Ouvrir la série de {entry.Name}", $"Open the series for {entry.Name}");
                UiLanguage.Attach(details, ToolTipService.ToolTipProperty,
                    values.Length == horizon ? "Ouvrir la série de demande" : $"La série contient {values.Length} période(s) sur {horizon}. Ouvrir pour corriger.",
                    values.Length == horizon ? "Open the demand series" : $"The series contains {values.Length} period(s) out of {horizon}. Open it to fix the series.");
                details.Click += (_, _) => { if (!busy) Open(entry.Record); };
                var actions = new Grid { ColumnSpacing = 4 };
                actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Put(actions, 0, details);
                Put(actions, 1, CreateCenterArticleRemoveButton(chain, center!, entry.Record, entry.ItemId, entry.Name, Report));
                Put(line, 0, actions);
                for (var column = 0; column < periodCount; column++)
                {
                    var period = periodStart + column;
                    var target = values.ElementAtOrDefault(period);
                    var missing = string.IsNullOrWhiteSpace(target?.Value);
                    var accepted = missing ? "" : double.TryParse(target!.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        ? value.ToString("G", CultureInfo.CurrentCulture) : target!.Value;
                    var input = new TextBox
                    {
                        Text = accepted, TextAlignment = TextAlignment.Right, MinWidth = 0, MinHeight = 39,
                        Padding = new Thickness(7, 7, 7, 5)
                    };
                    UiLanguage.Attach(input, TextBox.PlaceholderTextProperty, missing ? "Manquant" : "", missing ? "Missing" : "");
                    NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                    var articleIndex = articleStart + row;
                    var menu = new MenuFlyout();
                    menu.Opening += (_, _) => FillSelectionMenu(menu, articleIndex, period, input);
                    input.ContextFlyout = menu;
                    if (missing)
                        UiLanguage.Attach(input, ToolTipService.ToolTipProperty,
                            "Quantité manquante. Saisissez 0 si le dépôt ne demande rien sur cette période.",
                            "Missing quantity. Enter 0 if the depot has no demand for this period.");
                    input.Paste += async (_, args) =>
                    {
                        args.Handled = true;
                        await PasteBlock(articleIndex, period, input);
                    };
                    var cellError = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
                    cellError.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                    var gridCell = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { input, cellError } };
                    var label = $"{entry.Name} · Période {period + 1}";
                    UiLanguage.AttachDynamic(input, AutomationProperties.NameProperty, () =>
                        UiLanguage.Format("{0} · Période {1}", "{0} · Period {1}", entry.Name, period + 1));
                    var r = row;
                    var c = column;
                    var editorGroup = new object();
                    input.GotFocus += (_, _) =>
                    {
                        editorGroup = new object();
                        input.SelectAll();
                        if (ReferenceEquals(extendedFocusTarget, input))
                        {
                            extendedFocusTarget = null;
                            return;
                        }
                        if (!IsKeyPressed(VirtualKey.Shift))
                            SelectCell(articleIndex, period, false);
                    };
                    input.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
                    {
                        if (!args.GetCurrentPoint(input).Properties.IsLeftButtonPressed)
                            return;
                        var extend = IsKeyPressed(VirtualKey.Shift);
                        if (!extend)
                            extendedFocusTarget = null;
                        if (extend && input.FocusState == FocusState.Unfocused)
                            extendedFocusTarget = input;
                        SelectCell(articleIndex, period, extend);
                    }), true);
                    input.TextChanged += (_, _) =>
                    {
                        if (busy)
                            return;
                        if (input.Text == accepted)
                        {
                            cellError.Visibility = Visibility.Collapsed;
                            return;
                        }
                        if (!TryDemandQuantity(input.Text, out var amount))
                        {
                            cellError.Text = UiLanguage.Text("Nombre positif ou nul requis.", "Enter a nonnegative number.");
                            cellError.Visibility = Visibility.Visible;
                            return;
                        }
                        accepted = input.Text;
                        if (ReferenceEquals(rejectedInput, input))
                        {
                            rejectedInput = null;
                            warning.Visibility = Visibility.Collapsed;
                        }
                        cellError.Visibility = Visibility.Collapsed;
                        var xmlValue = amount.ToString("R", CultureInfo.InvariantCulture);
                        if (target is null)
                        {
                            target = SetDemandGridValue(entry.Record, period, xmlValue);
                            fields.Add((input, cellError, target));
                        }
                        else if (target.Value != xmlValue)
                            target.Value = xmlValue;
                        UiLanguage.Attach(input, TextBox.PlaceholderTextProperty, "", "");
                        Changed($"Demande · {label}", editorGroup);
                        DrawChart();
                    };
                    input.LostFocus += (_, _) =>
                    {
                        if (input.Text == accepted)
                            return;
                        rejectedInput = input;
                        input.Text = accepted;
                        cellError.Visibility = Visibility.Collapsed;
                        warning.Text = $"Saisie écartée pour {label}. La dernière valeur valide est conservée.";
                        warning.Visibility = Visibility.Visible;
                    };
                    input.PreviewKeyDown += (_, args) =>
                    {
                        if (args.Key == VirtualKey.V && IsKeyPressed(VirtualKey.Control))
                        {
                            if (active is { } caret && caret != (articleIndex, period))
                            {
                                args.Handled = true;
                                _ = PasteBlock(caret.Article, caret.Period, input);
                            }
                            return;
                        }

                        if (args.Key == VirtualKey.C && IsKeyPressed(VirtualKey.Control))
                        {
                            args.Handled = true;
                            if (active is null)
                                SelectCell(articleIndex, period, false);
                            CopySelection();
                            return;
                        }

                        var extend = IsKeyPressed(VirtualKey.Shift);
                        var nextColumn = extend ? args.Key switch
                        {
                            VirtualKey.Left => c - 1,
                            VirtualKey.Right => c + 1,
                            _ => c
                        } : c;
                        var nextRow = args.Key switch
                        {
                            VirtualKey.Up => r - 1,
                            VirtualKey.Down or VirtualKey.Enter => r + 1,
                            _ => r
                        };
                        if ((nextRow == r && nextColumn == c) || nextRow < 0 || nextRow >= articleCount ||
                            nextColumn < 0 || nextColumn >= periodCount || cells[nextRow, nextColumn] is not TextBox destination)
                            return;
                        args.Handled = true;
                        if (extend)
                        {
                            extendedFocusTarget = destination;
                            SelectCell(articleStart + nextRow, periodStart + nextColumn, true);
                        }
                        if (!destination.Focus(FocusState.Keyboard))
                            extendedFocusTarget = null;
                    };
                    cells[row, column] = input;
                    visibleInputs[(articleIndex, period)] = input;
                    if (target is not null)
                        fields.Add((input, cellError, target));
                    Put(line, column + 1, gridCell);
                }
                table.Children.Add(line);
            }

            PresentFieldIssues();
            RefreshSelection();
            DrawChart();

            Grid MakeRow(bool heading = false)
            {
                var row = TableAppearance.Row(heading, spacing: 4, horizontalInset: 0);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(225) });
                for (var column = 0; column < periodCount; column++)
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
                return row;
            }
        }

        async Task PasteBlock(int firstArticle, int firstPeriod, TextBox source)
        {
            if (busy || pastePending)
                return;
            pastePending = true;
            try
            {
                var clipboard = Clipboard.GetContent();
                if (!clipboard.Contains(StandardDataFormats.Text))
                {
                    Report(UiLanguage.Text("Le presse-papiers ne contient pas de quantités à coller.", "The clipboard contains no quantities to paste."), true);
                    return;
                }
                var text = await clipboard.GetTextAsync();
                if (busy || center is null || !ReferenceEquals(current, center) || !IsWithin(table, Fields) ||
                    GuidedSupplyNetwork.Id(chain, "planningHorizon") != horizon)
                    return;

                var parseStarted = Stopwatch.GetTimestamp();
                var matrix = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n')
                    .Split('\n').Select(line => line.Split('\t')).ToArray();
                var width = matrix[0].Length;
                if (matrix.Any(row => row.Length != width))
                {
                    Report(UiLanguage.Text("Le bloc Excel doit avoir le même nombre de colonnes sur chaque ligne.", "Each row of the Excel block must have the same number of columns."), true);
                    return;
                }
                if (matrix.Length > series.Length - firstArticle || width > horizon - firstPeriod)
                {
                    Report(UiLanguage.Text("Le bloc dépasse la grille de ce centre. Aucune quantité n’a été modifiée.", "The block extends beyond this centre’s grid. No quantities were changed."), true);
                    return;
                }

                var changes = new List<(XElement Demand, string Name, int Period, string Before, double After, string Address)>();
                var errors = new List<string>();
                for (var row = 0; row < matrix.Length; row++)
                {
                    var demand = series[firstArticle + row].Record;
                    var name = series[firstArticle + row].Name;
                    var quantities = demand.Elements("quantities").Take(horizon).ToArray();
                    for (var column = 0; column < width; column++)
                    {
                        var period = firstPeriod + column;
                        var raw = matrix[row][column].Trim();
                        var address = $"{row + 1} × {column + 1}";
                        if (!TryDemandQuantity(raw, out var value))
                        {
                            errors.Add(UiLanguage.Format("{0} · Période {1} · Quantité invalide ({2})",
                                "{0} · Period {1} · Invalid quantity ({2})", name, period + 1, raw[..Math.Min(raw.Length, 25)]));
                            continue;
                        }

                        var before = period < quantities.Length ? ReadDemandValue(quantities[period]) : null;
                        if (before != value)
                            changes.Add((demand, name, period, before?.ToString("G", CultureInfo.CurrentCulture) ??
                                UiLanguage.Text("absente ou invalide", "missing or invalid"), value, address));
                    }
                }

                var baseline = document?.Snapshot();
                if (baseline is null)
                    return;
                RecordDemandTiming("prepare", matrix.Length * width, parseStarted);
                var restoreFocus = ReferenceEquals(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot), source);
                var applied = await PreviewDemandChanges(center, baseline, changes, errors, wrongWorkbook: false, fromClipboard: true);
                if (!ReferenceEquals(current, center) || !IsWithin(table, Fields))
                    return;

                if (applied)
                {
                    RedrawAtAnchor(restoreFocus);
                    anchor = (firstArticle, firstPeriod);
                    active = (firstArticle + matrix.Length - 1, firstPeriod + width - 1);
                    RefreshSelection();
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Report(UiLanguage.Text("Impossible de lire le presse-papiers. Copiez à nouveau le bloc Excel.", "Could not read the clipboard. Copy the Excel block again."), true);
            }
            finally
            {
                pastePending = false;
            }

            void RedrawAtAnchor(bool keepFocus)
            {
                Draw();
                if (keepFocus && visibleInputs.TryGetValue((firstArticle, firstPeriod), out var input))
                {
                    extendedFocusTarget = input;
                    if (!input.Focus(FocusState.Programmatic))
                        extendedFocusTarget = null;
                }
            }
        }

        void Report(string message, bool error)
        {
            warning.Text = message;
            warning.Foreground = error
                ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
                : Brush(20, 105, 74);
            warning.Visibility = Visibility.Visible;
        }

        static (StackPanel Panel, TextBlock Label, Button Previous, Button Next) Pager(string group)
        {
            var previous = new Button { Content = "‹" };
            var next = new Button { Content = "›" };
            AutomationProperties.SetName(previous, $"{group} précédents");
            AutomationProperties.SetName(next, $"{group} suivants");
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            return (new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, label, next } }, label, previous, next);
        }
    }

    private static void RecordDemandTiming(string stage, int cells, long start)
    {
        if (Environment.GetEnvironmentVariable("LOTSIZING_DEMAND_TIMINGS") is not { Length: > 0 } path)
            return;
        var milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        try
        {
            System.IO.File.AppendAllText(path, FormattableString.Invariant($"{stage},{cells},{milliseconds:F3}\n"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(error.Message);
        }
    }

    private static bool IsKeyPressed(VirtualKey key) =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) &
            Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;

    private static double? ReadDemandValue(XElement value) =>
        double.TryParse(value.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) &&
        double.IsFinite(amount) && amount >= 0 ? amount : null;

    private static XElement SetDemandGridValue(XElement demand, int period, string value)
    {
        var cell = DemandCellsThrough(demand, period)[period];
        if (cell.Value != value)
            cell.Value = value;
        return cell;
    }

    private static List<XElement> DemandCellsThrough(XElement demand, int period)
    {
        var quantities = demand.Elements("quantities").ToList();
        while (quantities.Count <= period)
        {
            var missing = new XElement("quantities");
            demand.Add(missing);
            quantities.Add(missing);
        }
        return quantities;
    }

    private static XElement[] EnsureDemandPeriods(XElement demand, int horizon)
    {
        var quantities = demand.Elements("quantities").ToList();
        while (quantities.Count < horizon)
        {
            var element = new XElement("quantities", 0);
            demand.Add(element);
            quantities.Add(element);
        }
        return quantities.ToArray();
    }

    private static bool TryDemandQuantity(string text, out double value) =>
        NumericEntry.TryNonNegativeDouble(text, out value);
}
