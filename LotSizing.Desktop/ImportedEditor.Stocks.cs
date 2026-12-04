using Windows.ApplicationModel.DataTransfer;
using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private XElement? stockDetailReturn;
    private (int PlantId, int? ItemId)? inspectedPlantStock;
    private (SiteKind Kind, int Site, int? Article, bool Global)? inspectedWarehouseStock;
    private bool warehouseStockSheetOpen;
    private string? inspectedStockSeries;
    private int inspectedStockPeriod;
    private Action<bool>? replayStockDraft;

    private static SiteKind? WarehouseSiteKind(XElement record) => record switch
    {
        { Name.LocalName: "standaloneWarehouse", Parent.Name.LocalName: "standaloneWarehouses" } => SiteKind.StandaloneWarehouse,
        { Name.LocalName: "warehouse", Parent.Name.LocalName: "plant" } => SiteKind.PlantWarehouse,
        _ => null
    };

    private void RenderWarehouseStockSheet(XElement warehouse, SiteKind kind)
    {
        warehouseStockSheetOpen = true;
        var chain = document?.Root.Element("supplyChain");
        if (chain is null)
            return;
        var owner = kind == SiteKind.PlantWarehouse ? warehouse.Parent! : warehouse;
        var reference = GuidedSupplyNetwork.Id(owner);
        var referenceKind = kind == SiteKind.PlantWarehouse ? "plantWarehouse" : "standaloneWarehouse";
        var collection = kind == SiteKind.PlantWarehouse ? "plants" : "standaloneWarehouses";
        var stocks = reference is int id && GuidedSupplyNetwork.Records(chain, collection).Count(entry => GuidedSupplyNetwork.Id(entry) == id) == 1
            ? GuidedSupplyNetwork.Records(chain, "inventories").Where(record => record.Element("warehouse") is { } target &&
                (string?)target.Attribute("kind") == referenceKind && GuidedSupplyNetwork.Id(target) == id).ToArray()
            : [];
        UiLanguage.Attach(Location, TextBlock.TextProperty, $"Sites et ressources  /  {SiteName(warehouse)}", $"Sites and resources  /  {SiteName(warehouse)}");
        var label = kind == SiteKind.PlantWarehouse ? $"Entrepôt rattaché · {SiteName(owner)}" : UiLanguage.Text("Site de stockage · Entrepôt autonome", "Storage site · Standalone warehouse");
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14,
            Children = { SiteIllustration(kind, 58), new StackPanel
            {
                Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = $"{label} · Réf. {SiteReference(owner)}", Foreground = Brush(175, 216, 249) },
                    new TextBlock { Text = SiteName(warehouse), FontSize = 26,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Brush(255, 255, 255) }
                }
            } }
        };
        Fields.Children.Add(new Border { Background = Brush(18, 41, 70), Padding = new Thickness(16),
            CornerRadius = new CornerRadius(10), Child = content });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var settings = SiteSettingsButton(UiLanguage.Text("Paramètres de l’entrepôt", "Warehouse settings"), UiLanguage.Text("Paramètres", "Settings"));
        settings.Click += (_, _) => { if (!busy) Render(usePlantSheet: false); };
        actions.Children.Add(settings);
        if (chain.Element("inventories") is { } inventory)
        {
            var all = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tous les stocks", "All inventory");
            all.Click += (_, _) => { if (!busy) Open(inventory); };
            actions.Children.Add(all);
        }
        if (kind == SiteKind.PlantWarehouse)
        {
            var back = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, $"Retour à {SiteName(owner)}", $"Back to plant {SiteName(owner)}");
            back.Click += (_, _) => { if (!busy) Open(owner); };
            actions.Children.Add(back);
        }
        Fields.Children.Add(actions);
        AddStockTable(chain, stocks, warehouse);
    }

    private static bool IsStockWarehouse(XElement record, string kind, int id) =>
        record.Element("warehouse") is { } reference &&
        (string?)reference.Attribute("kind") == kind && GuidedSupplyNetwork.Id(reference) == id;

    private (Button Manage, Func<XElement, string, Task> Remove) CreateStockManagement(
        XElement stockChain, XElement warehouse, SiteKind kind, XElement sheet, int siteId, XElement[] existingStocks)
    {
        var stockDocument = document!;
        var owner = kind == SiteKind.PlantWarehouse ? warehouse.Parent! : warehouse;
        var referenceKind = kind == SiteKind.PlantWarehouse ? "plantWarehouse" : "standaloneWarehouse";
        var stockItems = GuidedSupplyNetwork.Records(stockChain, "items").ToLookup(item => GuidedSupplyNetwork.Id(item));
        var manage = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Gérer les articles stockés", "Manage stored items");
        var actions = new MenuFlyout();
        var add = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Add) }, MenuFlyoutItem.TextProperty, "Ajouter un article");
        actions.Items.Add(add);
        var removals = UiCaptions.Attach(new MenuFlyoutSubItem { IsEnabled = existingStocks.Length > 0 }, MenuFlyoutSubItem.TextProperty, "Retirer un article");
        foreach (var stock in existingStocks)
        {
            var candidates = stockItems[GuidedSupplyNetwork.Id(stock, "itemId")].Take(2).ToArray();
            var name = candidates.Length == 1 ? ProductName(candidates[0]) : UiLanguage.Text("Article à vérifier", "Check item");
            var remove = new MenuFlyoutItem { Text = name };
            remove.Click += async (_, _) => await RemoveStock(stock, name);
            removals.Items.Add(remove);
        }
        actions.Items.Add(removals);
        manage.Flyout = actions;
        var eligible = stockItems.Where(group => group.Key.HasValue && group.Count() == 1 &&
                !existingStocks.Any(stock => GuidedSupplyNetwork.Id(stock, "itemId") == group.Key))
            .Select(group => group.Single()).OrderBy(ProductName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        add.IsEnabled = eligible.Length > 0;
        add.Click += async (_, _) =>
        {
            if (!IsCurrent())
                return;
            var picker = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 320 };
            AutomationProperties.SetName(picker, UiLanguage.Text("Articles du catalogue disponibles", "Available items from the catalogue"));
            foreach (var article in eligible)
            {
                var name = ProductName(article);
                var option = new ListViewItem { Tag = article, Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { BomIllustration(article, 24), CapacityText(name) }
                } };
                AutomationProperties.SetName(option, name);
                picker.Items.Add(option);
            }
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = UiDataEntryFeedbackCatalog.Format("Ajouter un article à {0}", "Add item to warehouse {0}", SiteName(warehouse)),
                Content = picker, PrimaryButtonText = UiLanguage.Text("Ajouter", "Add"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                IsPrimaryButtonEnabled = false
            };
            picker.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = picker.SelectedItem is not null;
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                picker.SelectedItem is not ListViewItem { Tag: XElement selected } ||
                GuidedSupplyNetwork.Id(selected) is not int id ||
                !ReferenceEquals(selected.Parent, stockChain.Element("items")) ||
                GuidedSupplyNetwork.Records(stockChain, "items").Count(item => GuidedSupplyNetwork.Id(item) == id) != 1 ||
                GuidedSupplyNetwork.Records(stockChain, "inventories").Any(stock =>
                    AtThisWarehouse(stock) && GuidedSupplyNetwork.Id(stock, "itemId") == id))
                return;

            var collection = stockChain.Element("inventories");
            if (collection is null)
            {
                var collectionMember = stockDocument.Members(stockChain).FirstOrDefault(member =>
                    !member.IsAttribute && member.Name == "inventories");
                if (collectionMember is null)
                    return;
                collection = stockDocument.AddChild(stockChain, collectionMember);
            }
            var stockMember = stockDocument.Members(collection).FirstOrDefault(member =>
                !member.IsAttribute && member.Name == "inventory");
            if (stockMember is null)
                return;
            var stock = stockDocument.AddChild(collection, stockMember);
            stock.SetAttributeValue("itemId", id);
            stock.SetAttributeValue("initialInventory", 0);
            stock.Add(new XElement("warehouse", new XAttribute("kind", referenceKind), new XAttribute("id", siteId)));
            Changed($"Ajout du stock · {ProductName(selected)}");
            Render();
        };
        return (manage, RemoveStock);

        bool IsCurrent() => !busy && document == stockDocument && current == sheet &&
            ReferenceEquals(warehouse.Document, stockDocument.Root.Document) &&
            WarehouseSiteKind(warehouse) == kind && GuidedSupplyNetwork.Id(owner) == siteId;

        bool AtThisWarehouse(XElement record) => IsStockWarehouse(record, referenceKind, siteId);

        bool IsRequired(XElement stock) =>
            GuidedSupplyNetwork.Records(stockChain, "inventories").Count(other =>
                AtThisWarehouse(other) && GuidedSupplyNetwork.Id(other, "itemId") == GuidedSupplyNetwork.Id(stock, "itemId")) <= 1 &&
            stockChain.Elements().SelectMany(group => group.Elements()).Any(other =>
                (other.Name == "sourcing" || other.Name == "supplierDelivery") &&
                AtThisWarehouse(other) && GuidedSupplyNetwork.Id(other, "itemId") == GuidedSupplyNetwork.Id(stock, "itemId"));

        async Task RemoveStock(XElement stock, string name)
        {
            if (!IsCurrent() || stock.Parent != stockChain.Element("inventories"))
                return;
            var required = IsRequired(stock);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = $"Retirer « {name} » ?",
                Content = CapacityText(required
                    ? $"Un approvisionnement ou une livraison utilise encore ce stock à {SiteName(warehouse)}. Modifiez cette référence avant de retirer le stock."
                    : $"Le stock et ses paramètres seront retirés de {SiteName(warehouse)}. L’article restera dans le catalogue. Ctrl+Z restaure le stock."),
                PrimaryButtonText = required ? "" : UiLanguage.Text("Retirer", "Remove"), CloseButtonText = required ? UiLanguage.Text("Fermer", "Close") : UiLanguage.Text("Annuler", "Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                stock.Parent != stockChain.Element("inventories") || IsRequired(stock))
                return;
            stock.Remove();
            Changed($"Retrait du stock · {name}");
            Render();
        }
    }

    private void AddStockTable(XElement chain, XElement[] records, XElement? warehouseSite = null, ContentControl? plantStockEditor = null,
        Action? closePlantStock = null)
    {
        const int pageSize = 20;
        var page = 0;
        var instance = document!;
        var items = UniqueById(GuidedSupplyNetwork.Records(chain, "items"));
        var plants = UniqueById(GuidedSupplyNetwork.Records(chain, "plants"));
        var warehouses = UniqueById(GuidedSupplyNetwork.Records(chain, "standaloneWarehouses"));
        var entries = records.Select(record =>
        {
            var itemId = GuidedSupplyNetwork.Id(record, "itemId");
            var reference = record.Element("warehouse");
            var warehouseId = GuidedSupplyNetwork.Id(reference);
            var plantWarehouse = (string?)reference?.Attribute("kind") == "plantWarehouse";
            var item = itemId is int i ? items.GetValueOrDefault(i) : null;
            var warehouse = warehouseId is not int w ? null : (string?)reference?.Attribute("kind") switch
            {
                "plantWarehouse" => plants.GetValueOrDefault(w)?.Element("warehouse"),
                "standaloneWarehouse" => warehouses.GetValueOrDefault(w),
                _ => null
            };
            return (Record: record, Item: item is null ? UiLanguage.Text("Article introuvable", "Item not found") : SiteName(item),
                Warehouse: warehouse is null ? UiLanguage.Text("Entrepôt introuvable", "Warehouse not found") : SiteName(warehouse),
                ItemId: itemId, WarehouseId: warehouseId, Attached: plantWarehouse, CatalogItem: item);
        }).ToArray();

        var search = new TextBox { PlaceholderText = warehouseSite is null ? UiLanguage.Text("Nom ou référence d’article ou d’entrepôt", "Item or warehouse name or reference") : UiLanguage.Text("Nom ou référence d’article", "Item name or reference"), Width = 340 };
        AutomationProperties.SetName(search, UiLanguage.Text("Rechercher un stock", "Search inventory"));
        var count = CapacityText("");
        count.VerticalAlignment = VerticalAlignment.Center;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { search, count } };
        var rows = new StackPanel { Spacing = 4 };
        var grid = new StackPanel { Spacing = 4 };
        var previous = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Précédent", "Previous");
        var next = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Suivant", "Next");
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, next } };
        var card = new StackPanel
        {
            Spacing = 12,
            Children = { SiteSectionTitle(warehouseSite is null ? UiLanguage.Text("Stocks par article et entrepôt", "Inventory by item and warehouse") : UiLanguage.Text("Articles stockés", "Stored items"), Symbol.Home),
                CapacityText(warehouseSite is null
                    ? UiLanguage.Text("Modifiez le stock initial dans la grille ou ouvrez les paramètres de chaque article.", "Change opening inventory in the grid or open the settings for an item.")
                    : UiLanguage.Text("Sélectionnez un article pour modifier son stock initial, ses capacités et ses coûts.", "Select an item to edit its opening inventory, capacity and costs.")),
                header, grid, navigation }
        };
        var useStockHistory = plantStockEditor is not null || warehouseSite is not null;
        var siteKind = warehouseSite is null ? null : WarehouseSiteKind(warehouseSite);
        var siteId = GuidedSupplyNetwork.Id(siteKind == SiteKind.PlantWarehouse ? warehouseSite?.Parent : warehouseSite);
        var costEditor = plantStockEditor ?? new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        if (plantStockEditor is not null)
        {
            if (entries.Length == 1)
            {
                var stock = entries[0];
                if (costEditor.Content is DependencyObject previousContent)
                    fields.RemoveAll(field => IsWithin(field.Input, previousContent));
                replayStockDraft = null;
                ShowParameters(stock.Record, stock.Item, stock.Warehouse, false);
            }
            return;
        }
        if (warehouseSite is not null)
        {
            var global = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Paramètres de capacité et de coûts", "Capacity and cost settings");
            global.Click += (_, _) => ShowParameters(warehouseSite, SiteName(warehouseSite), UiLanguage.Text("Entrepôt", "Warehouse"), true);
            Fields.Children.Add(InspectorCard(new StackPanel { Spacing = 8, Children =
                { SiteSectionTitle("Capacité globale de l’entrepôt", Symbol.Home, "Overall warehouse capacity"), global } }));
        }
        if (warehouseSite is not null && siteKind is { } kind && siteId is int warehouseId &&
            GuidedSupplyNetwork.Records(chain, kind == SiteKind.PlantWarehouse ? "plants" : "standaloneWarehouses")
                .Count(site => GuidedSupplyNetwork.Id(site) == warehouseId) == 1)
            card.Children.Add(CreateStockManagement(chain, warehouseSite, kind, warehouseSite, warehouseId, records).Manage);
        Fields.Children.Add(card);
        Fields.Children.Add(costEditor);
        costEditor.Loaded += (_, _) =>
        {
            ResizeCostEditor(null, null);
            FieldsScroll.SizeChanged += ResizeCostEditor;
        };
        costEditor.Unloaded += (_, _) => FieldsScroll.SizeChanged -= ResizeCostEditor;

        void ResizeCostEditor(object? sender, SizeChangedEventArgs? args)
        {
            if (FieldsScroll.ActualWidth > 40)
                costEditor.Width = FieldsScroll.ActualWidth - 32;
        }
        search.TextChanged += (_, _) => { page = 0; Draw(); };
        previous.Click += (_, _) => { page--; Draw(); };
        next.Click += (_, _) => { page++; Draw(); };
        Draw();


        if (siteKind is { } restoredKind && siteId is int id && inspectedWarehouseStock is { } selection &&
            selection.Kind == restoredKind && selection.Site == id)
        {
            if (selection.Global)
                ShowParameters(warehouseSite!, SiteName(warehouseSite!), UiLanguage.Text("Entrepôt", "Warehouse"), true);
            else if (entries.Where(entry => entry.ItemId == selection.Article).Take(2).ToArray() is [var stock])
                ShowParameters(stock.Record, stock.Item, stock.Warehouse, false);
        }

        void Draw()
        {
            fields.RemoveAll(field => IsWithin(field.Input, rows));
            rows.Children.Clear();
            grid.Children.Clear();
            var query = search.Text.Trim();
            var matching = entries.Where(entry =>
                entry.Item.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                entry.Warehouse.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                entry.ItemId?.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal) == true ||
                entry.WarehouseId?.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal) == true).ToArray();

            var headings = Row(true);
            Put(headings, 0, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Article", "Item"));
            if (warehouseSite is null)
                Put(headings, 1, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Entrepôt", "Warehouse"));
            Put(headings, 2, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Stock initial", "Opening inventory"));
            if (warehouseSite is null)
                Put(headings, 3, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Paramètres du stock", "Inventory settings"));
            grid.Children.Add(headings);
            grid.Children.Add(rows);
            foreach (var entry in matching.Skip(page * pageSize).Take(pageSize))
            {
                var row = Row(false);
                var article = Identity(entry.Item, $"Réf. {entry.ItemId?.ToString() ?? "—"}", Symbol.Tag);
                if (entry.CatalogItem is { } catalogItem)
                    article.Children[0] = BomIllustration(catalogItem, 24);
                Button diagnosticAnchor;
                if (warehouseSite is null)
                {
                    Put(row, 0, article);
                    Put(row, 1, Identity(entry.Warehouse,
                        entry.Attached ? UiLanguage.Text("Entrepôt rattaché", "Attached warehouse") : UiLanguage.Text("Entrepôt autonome", "Standalone warehouse"), Symbol.Home));
                    Put(row, 2, Quantity(entry.Record, entry.Item, entry.Warehouse));
                    var parameters = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Center }, ContentControl.ContentProperty, "Paramètres", "Settings");
                    UiLanguage.Attach(parameters, AutomationProperties.NameProperty,
                        $"Paramètres du stock · {entry.Item} · {entry.Warehouse}", $"Stock settings · {entry.Item} · {entry.Warehouse}");
                    parameters.Click += (_, _) => ShowParameters(entry.Record, entry.Item, entry.Warehouse, false);
                    Put(row, 3, parameters);
                    var detail = new Button { Content = new SymbolIcon(Symbol.Forward), VerticalAlignment = VerticalAlignment.Center };
                    var title = $"Ouvrir le stock · {entry.Item} · {entry.Warehouse}";
                    var englishTitle = $"Open stock record · {entry.Item} · {entry.Warehouse}";
                    UiLanguage.Attach(detail, AutomationProperties.NameProperty, title, englishTitle);
                    UiLanguage.Attach(detail, ToolTipService.ToolTipProperty, title, englishTitle);
                    detail.Click += (_, _) => { if (!busy) Open(entry.Record); };
                    Put(row, 4, detail);
                    row.ContextFlyout = CreateSheetContextMenu(title, ("Ouvrir la fiche", Symbol.OpenFile, () => Open(entry.Record)));
                    diagnosticAnchor = detail;
                }
                else
                {
                    var open = new Button { Content = article, HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch };
                    var title = $"Paramètres du stock · {entry.Item}";
                    var englishTitle = $"Stock settings · {entry.Item}";
                    UiLanguage.Attach(open, AutomationProperties.NameProperty, title, englishTitle);
                    UiLanguage.Attach(open, ToolTipService.ToolTipProperty, title, englishTitle);
                    open.Click += (_, _) => { if (!busy) ShowParameters(entry.Record, entry.Item, entry.Warehouse, false); };
                    Put(row, 0, open);
                    Put(row, 2, CapacityText(entry.Record.Attribute("initialInventory")?.Value ?? "0"));
                    diagnosticAnchor = open;
                }

                var diagnostics = new StackPanel { Spacing = 2 };
                var targets = entry.Record.DescendantsAndSelf().Cast<XObject>()
                    .Concat(entry.Record.DescendantsAndSelf().Attributes().Where(attribute => attribute.Name != "initialInventory"));
                foreach (var target in targets)
                {
                    if (target is XElement { Name.LocalName: "values" })
                        continue;
                    var message = CapacityText("");
                    message.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                    fields.Add((diagnosticAnchor, message, target));
                    diagnostics.Children.Add(message);
                }
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(diagnostics, 1);
                Grid.SetColumnSpan(diagnostics, row.ColumnDefinitions.Count);
                row.Children.Add(diagnostics);
                rows.Children.Add(row);
            }

            if (matching.Length == 0)
                rows.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun stock ne correspond à la recherche.", "No inventory records match your search."));
            count.Text = UiLanguage.Text($"{matching.Length} stock(s)", $"{matching.Length} inventory record(s)");
            navigation.Visibility = matching.Length > pageSize ? Visibility.Visible : Visibility.Collapsed;
            previous.IsEnabled = page > 0;
            next.IsEnabled = (page + 1) * pageSize < matching.Length;
            PresentFieldIssues();
        }

        void ShowParameters(XElement record, string subject, string warehouseName, bool warehouseScope)
        {
            replayStockDraft = null;
            if (costEditor.Content is DependencyObject previousContent)
                fields.RemoveAll(field => IsWithin(field.Input, previousContent));
            if (siteKind is { } kind && siteId is int id && plantStockEditor is null)
            {
                var selection = (kind, id, warehouseScope ? null : GuidedSupplyNetwork.Id(record, "itemId"), warehouseScope);
                if (inspectedWarehouseStock != selection)
                    inspectedStockSeries = null;
                inspectedWarehouseStock = selection;
            }
            var editor = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var capacities = new StackPanel { Spacing = 6 };
            var costs = new StackPanel { Spacing = 6 };
            var sections = new StackPanel { Spacing = 8 };
            sections.Children.Add(SiteSectionTitle($"Paramètres · {subject}", Symbol.Setting, $"Settings · {subject}"));
            if (useStockHistory && !warehouseScope)
            {
                sections.Children.Add(SiteSectionTitle("Stock initial", Symbol.Tag, "Opening inventory"));
                var initial = Quantity(record, subject, warehouseName);
                initial.MaxWidth = 170;
                initial.HorizontalAlignment = HorizontalAlignment.Left;
                sections.Children.Add(initial);
            }
            sections.Children.Add(CapacityText(warehouseScope
                ? UiLanguage.Text("Réglages partagés par les articles de cet entrepôt.", "Settings shared by the items in this warehouse.")
                : $"{warehouseName} · Le plafond propre limite la charge de cet article. Le plafond global limite la charge cumulée de tous les articles stockés. Lorsqu’ils sont définis, les deux plafonds s’appliquent."));
            if (!warehouseScope && warehouseSite is not null && GuidedSupplyNetwork.Id(chain, "planningHorizon") is int checkHorizon && checkHorizon > 0)
            {
                var check = new Button { Content = SupplierCommand(Symbol.Calculator, UiLanguage.Text("Contrôler les plafonds", "Check capacity limits")) };
                AutomationProperties.SetName(check, UiLanguage.Text("Contrôler les plafonds", "Check capacity limits"));
                check.Click += async (_, _) =>
                {
                    if (!busy)
                        await CheckStorageLoad(record, warehouseSite, subject, warehouseName, checkHorizon);
                };
                sections.Children.Add(check);
            }
            var refreshAvailability = new List<Action>();
            Action? restoreSeries = null;
            var groups = new Grid { ColumnSpacing = 12 };
            groups.ColumnDefinitions.Add(new ColumnDefinition());
            groups.ColumnDefinitions.Add(new ColumnDefinition());
            var capacityCard = InspectorCard(capacities);
            var costCard = InspectorCard(costs);
            capacities.Children.Add(SiteSectionTitle("Capacités", Symbol.AllApps, "Capacity"));
            costs.Children.Add(SiteSectionTitle("Coûts", Symbol.Calculator, "Costs"));
            Grid.SetColumn(costCard, 1);
            groups.Children.Add(capacityCard);
            groups.Children.Add(costCard);
            sections.Children.Add(groups);
            var close = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Fermer les paramètres", "Close settings");
            close.Click += (_, _) =>
            {
                if (costEditor.Content is DependencyObject previousContent)
                    fields.RemoveAll(field => IsWithin(field.Input, previousContent));
                replayStockDraft = null;
                costEditor.Content = null;
                if (plantStockEditor is null)
                {
                    inspectedWarehouseStock = null;
                    inspectedStockSeries = null;
                }
                closePlantStock?.Invoke();
            };
            sections.Children.Add(close);
            sections.Children.Add(editor);
            costEditor.Content = InspectorCard(sections);

            if (warehouseScope)
            {
                AddParameter(capacities, "capacityConstraint", UiLanguage.Text("Capacité globale régulière", "Overall regular capacity"));
                AddParameter(costs, "fixedUsageCost", UiLanguage.Text("Coût fixe d’utilisation", "Fixed usage cost"));
            }
            else
            {
                AddParameter(capacities, "capacityConstraint", UiLanguage.Text("Capacité propre à l’article", "Item-specific capacity"));
                AddParameter(capacities, "unitCapacityConsumption", UiLanguage.Text("Consommation unitaire de capacité", "Unit capacity usage"),
                    () => record.Element("capacityConstraint") is not null ||
                        (warehouseSite ?? ResolveStockWarehouse(record))?.Element("capacityConstraint") is not null,
                    UiLanguage.Text("Définissez un plafond pour cet article ou son entrepôt.", "Set a limit for this item or its warehouse."));
                AddParameter(capacities, "setupTime", UiLanguage.Text("Capacité de préparation", "Setup capacity"),
                    () => record.Element("capacityConstraint") is not null ||
                        (warehouseSite ?? ResolveStockWarehouse(record))?.Element("capacityConstraint") is not null,
                    UiLanguage.Text("Définissez un plafond pour cet article ou son entrepôt.", "Set a limit for this item or its warehouse."));
                AddParameter(costs, "unitUsageCost", UiLanguage.Text("Coût unitaire de stockage", "Unit holding cost"));
                AddParameter(costs, "fixedSetupCost", UiLanguage.Text("Coût fixe de préparation", "Fixed setup cost"));
            }
            AddParameter(capacities, "additionalCapacity", UiLanguage.Text("Capacité supplémentaire", "Additional capacity"), () => record.Element("capacityConstraint") is not null,
                UiLanguage.Text("Définissez d’abord la capacité régulière.", "Define regular capacity first."));
            AddParameter(costs, "additionalCapacityCost", UiLanguage.Text("Coût de la capacité supplémentaire", "Cost of additional capacity"), () => record.Element("additionalCapacity") is not null,
                UiLanguage.Text("Définissez d’abord la capacité supplémentaire.", "Define additional capacity first."));
            restoreSeries?.Invoke();
            costEditor.StartBringIntoView();

            void RefreshAvailability() => refreshAvailability.ForEach(refresh => refresh());

            void AddParameter(StackPanel section, string name, string label, Func<bool>? canEdit = null, string? reason = null)
            {
                var button = new Button { Content = label };
                var hint = CapacityText(reason ?? "");
                void OpenSeries() => ShowSeries(record, subject, warehouseName, name, label, editor,
                    warehouseScope && name == "capacityConstraint", RefreshAvailability);
                button.Click += (_, _) => OpenSeries();
                if (useStockHistory && inspectedStockSeries == name && canEdit?.Invoke() != false)
                    restoreSeries = OpenSeries;
                section.Children.Add(button);
                section.Children.Add(hint);
                refreshAvailability.Add(() =>
                {
                    button.IsEnabled = canEdit?.Invoke() != false;
                    hint.Visibility = button.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                });
                refreshAvailability[^1]();
            }
        }

        XElement? ResolveStockWarehouse(XElement record)
        {
            var reference = record.Element("warehouse");
            if (GuidedSupplyNetwork.Id(reference) is not int id)
                return null;
            return (string?)reference?.Attribute("kind") switch
            {
                "standaloneWarehouse" => warehouses.GetValueOrDefault(id),
                "plantWarehouse" => plants.GetValueOrDefault(id)?.Element("warehouse"),
                _ => null
            };
        }

        void ShowSeries(XElement record, string subject, string warehouseName,
            string memberName, string label, ContentControl editor, bool allowsInfinity, Action refreshAvailability)
        {
            var member = instance.Members(record).FirstOrDefault(candidate =>
                !candidate.IsAttribute && candidate.Name == memberName);
            if (busy || document != instance || record.Document != instance.Root.Document ||
                GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon || horizon is <= 0 or > 10_000)
                return;

            var selectedPeriod = useStockHistory && inspectedStockSeries == memberName
                ? Math.Clamp(inspectedStockPeriod, 0, horizon - 1) : 0;
            if (useStockHistory)
            {
                replayStockDraft = null;
                inspectedStockSeries = memberName;
                inspectedStockPeriod = selectedPeriod;
            }
            var existing = record.Element(memberName);

            bool TryValue(string value, out double result)
            {
                if (allowsInfinity && value.Trim() is "∞" or "INF")
                {
                    result = double.PositiveInfinity;
                    return true;
                }
                return TryDemandQuantity(value, out result);
            }

            static string FormatValue(double value, CultureInfo culture, string infinity) =>
                double.IsPositiveInfinity(value) ? infinity : value.ToString("R", culture);
            var cells = existing?.Elements("values").ToArray() ?? [];
            var compact = memberName is "capacityConstraint" or "additionalCapacity" or "unitCapacityConsumption" or "setupTime";
            const double cellSpacing = 4;
            var cellWidth = compact ? 60d : 108d;
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = cellSpacing, Padding = new Thickness(0, 0, 0, 18) };
            if (compact)
                panel.Children.Add(UiLanguage.Attach(new TextBlock { Width = 70, Margin = new Thickness(0, 6, 0, 0) }, TextBlock.TextProperty, "Période", "Period"));
            var scroll = new ScrollViewer { Content = panel, MaxHeight = 390,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            var inputs = new TextBox[horizon];
            var undo = new Stack<(int First, string[] Before, string[] After)>();
            var redo = new Stack<(int First, string[] Before, string[] After)>();
            var pastePending = false;
            var applyCosts = UiLanguage.Attach(new Button { Style =
                (Style)Application.Current.Resources["AccentButtonStyle"] }, ContentControl.ContentProperty, "Appliquer", "Apply");
            var plot = new Canvas { Height = 230, Margin = new Thickness(0, 4, 0, 0) };
            var chartCard = InspectorCard(plot);
            var periodLabel = UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty,
                $"Période {selectedPeriod + 1} sélectionnée", $"Period {selectedPeriod + 1} selected");
            int active = selectedPeriod;
            int editingPeriod = -1;
            string previousText = "";
            bool applyingBlock = false;
            bool chartQueued = false;
            var message = CapacityText("");
            message.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            var selectedPeriods = new SortedSet<int>();
            var commonValue = UiLanguage.Attach(new TextBox { Width = 130 }, TextBox.PlaceholderTextProperty, "Valeur commune", "Common value");
            AutomationProperties.SetName(commonValue, UiLanguage.Text("Capacité commune", "Shared capacity"));
            NumericInput.Filter(commonValue, NumericInput.NumberKind.Decimal, scientific: true);
            var applySelection = UiLanguage.Attach(new Button { IsEnabled = false }, ContentControl.ContentProperty, "Appliquer à la sélection", "Apply to selection");
            var clearSelection = UiLanguage.Attach(new Button { IsEnabled = false }, ContentControl.ContentProperty, "Effacer la sélection", "Clear selection");
            var selectionCount = UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucune période cochée", "No periods selected");
            var selectionBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Visibility = compact ? Visibility.Visible : Visibility.Collapsed,
                Children = { commonValue, applySelection, clearSelection, selectionCount } };
            var selectors = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton?[horizon];
            commonValue.TextChanged += (_, _) => UpdateSelection();
            clearSelection.Click += (_, _) =>
            {
                foreach (var index in selectedPeriods.ToArray())
                    selectors[index]!.IsChecked = false;
            };
            applySelection.Click += (_, _) =>
            {
                if (selectedPeriods.Count == 0 || !TryDemandQuantity(commonValue.Text, out var amount))
                    return;
                RecordTyping();
                var first = selectedPeriods.Min;
                var before = inputs.Skip(first).Take(selectedPeriods.Max - first + 1).Select(input => input.Text).ToArray();
                var after = (string[])before.Clone();
                var value = amount.ToString("R", CultureInfo.CurrentCulture);
                foreach (var index in selectedPeriods)
                    after[index - first] = value;
                if (before.SequenceEqual(after))
                    return;
                undo.Push((first, before, after));
                redo.Clear();
                if (useStockHistory)
                    replayStockDraft = ReplayDraft;
                WriteBlock(first, after);
            };

            void UpdateSelection()
            {
                clearSelection.IsEnabled = selectedPeriods.Count > 0;
                applySelection.IsEnabled = selectedPeriods.Count > 0 && TryDemandQuantity(commonValue.Text, out _);
                var (french, english) = selectedPeriods.Count switch
                {
                    0 => ("Aucune période cochée", "No periods selected"),
                    1 => ("1 période cochée", "1 period selected"),
                    _ => ($"{selectedPeriods.Count} périodes cochées", $"{selectedPeriods.Count} periods selected")
                };
                UiLanguage.Attach(selectionCount, TextBlock.TextProperty, french, english);
            }
            for (var index = 0; index < horizon; index++)
            {
                var raw = index < cells.Length ? cells[index].Value : allowsInfinity ? "INF" : "0";
                var caption = $"Période {index + 1}";
                var input = new TextBox
                {
                    Header = compact ? null : caption, Width = compact ? cellWidth - 8 : cellWidth,
                    MinWidth = compact ? 0 : 64, TextAlignment = compact ? TextAlignment.Right : TextAlignment.Left,
                    Text = raw == "INF" && allowsInfinity ? "∞" : double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        ? value.ToString("R", CultureInfo.CurrentCulture) : raw
                };
                AutomationProperties.SetName(input, caption);
                if (allowsInfinity)
                {
                    var menu = new MenuFlyout();
                    var unlimited = UiLanguage.Attach(new MenuFlyoutItem(), MenuFlyoutItem.TextProperty, "Sans plafond", "Unlimited");
                    unlimited.Click += (_, _) => input.Text = "∞";
                    menu.Items.Add(unlimited);
                    input.ContextFlyout = menu;
                }
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true, allowInfinity: allowsInfinity);
                var period = index;
                input.GotFocus += (_, _) =>
                {
                    active = period;
                    if (useStockHistory)
                        inspectedStockPeriod = period;
                    editingPeriod = period;
                    previousText = input.Text;
                    UiLanguage.Attach(periodLabel, TextBlock.TextProperty, $"Période {period + 1} sélectionnée", $"Period {period + 1} selected");
                    RefreshChart();
                };
                input.LostFocus += (_, _) => RecordTyping();
                input.TextChanged += (_, _) => RefreshChart();
                input.Paste += async (_, args) =>
                {
                    args.Handled = true;
                    if (pastePending)
                        return;
                    pastePending = true;
                    try
                    {
                        var clipboard = Clipboard.GetContent();
                        var text = clipboard.Contains(StandardDataFormats.Text) ? await clipboard.GetTextAsync() : "";
                        if (!input.IsLoaded)
                            return;
                        var line = text.Replace("\r\n", "\n").Replace('\r', '\n');
                        if (line.EndsWith('\n'))
                            line = line[..^1];
                        if (line.Length == 0 || line.Contains('\n'))
                        {
                            message.Text = UiLanguage.Text("Copiez une seule ligne de coûts dans Excel.", "Copy a single row of costs from Excel.");
                            return;
                        }
                        var pasted = line.Split('\t');
                        if (pasted.Length > horizon - period)
                        {
                            message.Text = UiLanguage.Text("La ligne dépasse la dernière période.", "The row extends past the last period.");
                            return;
                        }

                        ShowPastePreview(period, pasted);
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                        message.Text = UiLanguage.Text("Impossible de lire le presse-papiers. Copiez de nouveau la ligne.", "Could not read the clipboard. Copy the row again.");
                    }
                    finally
                    {
                        pastePending = false;
                    }
                };
                input.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler((_, args) =>
                {
                    if (!IsKeyPressed(Windows.System.VirtualKey.Control))
                        return;
                    var isUndo = args.Key == Windows.System.VirtualKey.Z;
                    if (!isUndo && args.Key != Windows.System.VirtualKey.Y)
                        return;
                    ReplayDraft(isUndo);
                    args.Handled = true;
                }), true);
                inputs[index] = input;
                if (compact)
                {
                    var selector = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
                    {
                        Content = (index + 1).ToString(CultureInfo.CurrentCulture),
                        Padding = new Thickness(0), MinWidth = 0, MinHeight = 24,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    AutomationProperties.SetName(selector, $"Sélectionner la période {period + 1}");
                    selectors[period] = selector;
                    selector.Checked += (_, _) => { selectedPeriods.Add(period); UpdateSelection(); };
                    selector.Unchecked += (_, _) => { selectedPeriods.Remove(period); UpdateSelection(); };
                    input.AddHandler(UIElement.PointerPressedEvent,
                        new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
                        {
                            if (!IsKeyPressed(Windows.System.VirtualKey.Control) ||
                                !args.GetCurrentPoint(input).Properties.IsLeftButtonPressed)
                                return;
                            selector.IsChecked = selector.IsChecked != true;
                            args.Handled = true;
                        }), true);
                    var cell = new StackPanel { Spacing = 4, Children = { selector, input } };
                    panel.Children.Add(new Border { Width = cellWidth, Padding = new Thickness(4),
                        CornerRadius = TableAppearance.Radius, Background = TableAppearance.Surface(true), Child = cell });
                }
                else
                    panel.Children.Add(input);
            }
            var close = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Fermer la saisie", "Close editor");
            close.Click += (_, _) =>
            {
                replayStockDraft = null;
                inspectedStockSeries = null;
                editor.Content = null;
            };
            editor.Content = InspectorCard(new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    SiteSectionTitle($"{label} · {subject}", Symbol.Edit),
                    UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty,
                        $"{warehouseName} · Saisie par période · {horizon} périodes", $"{warehouseName} · Period entry · {horizon} periods"),
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { applyCosts, close } },
                    UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty,
                        compact ? "Cliquez sur les numéros de période ou utilisez Ctrl+clic dans les cellules pour saisir une valeur commune." : "",
                        compact ? "Select period numbers or Ctrl-click cells to enter a shared value." : ""),
                    UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty,
                        allowsInfinity
                            ? "Cliquez sur un point pour modifier la période. Saisissez ∞ ou utilisez le clic droit pour enlever le plafond."
                            : "Cliquez sur un point ou choisissez une cellule. Collez une ligne Excel à partir de la période sélectionnée.",
                        allowsInfinity
                            ? "Select a point to edit its period. Enter ∞ or right-click to remove the cap."
                            : "Select a point or cell. Paste an Excel row starting at the selected period."),
                    periodLabel, scroll, selectionBar, message, chartCard
                }
            });
            if (selectedPeriod != 0)
                scroll.Loaded += (_, _) => scroll.ChangeView(selectedPeriod * (cellWidth + cellSpacing), null, null, true);
            plot.SizeChanged += (_, _) => RefreshChart();
            plot.Loaded += (_, _) => RefreshChart();
            editor.StartBringIntoView();

            void ReplayDraft(bool isUndo)
            {
                if (pastePending)
                    return;
                RecordTyping();
                var history = isUndo ? undo : redo;
                if (!history.TryPop(out var edit))
                    return;
                WriteBlock(edit.First, isUndo ? edit.Before : edit.After);
                (isUndo ? redo : undo).Push(edit);
                message.Text = "";
                return;
            }

            void RecordTyping()
            {
                if (applyingBlock || editingPeriod < 0)
                    return;
                var index = editingPeriod;
                editingPeriod = -1;
                var after = inputs[index].Text;
                if (after == previousText)
                    return;
                undo.Push((index, [previousText], [after]));
                if (useStockHistory)
                    replayStockDraft = ReplayDraft;
                redo.Clear();
            }

            void RefreshChart()
            {
                if (chartQueued)
                    return;
                chartQueued = DispatcherQueue.TryEnqueue(() =>
                {
                    chartQueued = false;
                    DrawChart();
                });
            }

            void DrawChart()
            {
                if (plot.ActualWidth < 120)
                    return;
                plot.Children.Clear();
                var values = inputs.Select(input => TryValue(input.Text, out var cost) ? cost : double.NaN).ToArray();
                var maximum = Math.Max(1, values.Where(double.IsFinite).DefaultIfEmpty().Max());
                var left = 52d;
                var width = plot.ActualWidth - left - 21;
                const double top = 24;
                const double height = 155;
                var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
                var axis = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

                for (var tick = 0; tick <= 4; tick++)
                {
                    var y = top + height * (4 - tick) / 4;
                    plot.Children.Add(new Microsoft.UI.Xaml.Shapes.Line
                    {
                        X1 = left, X2 = left + width, Y1 = y, Y2 = y,
                        Stroke = axis, Opacity = tick == 0 ? .55 : .18, StrokeThickness = 1
                    });
                    AddLabel((maximum * (tick / 4d)).ToString("G4", CultureInfo.CurrentCulture), 0, y - 9);
                }
                AddLabel(allowsInfinity ? UiLanguage.Text("Capacité régulière · ∞ sans plafond", "Regular capacity · ∞ Unlimited") : label, 0, 0);
                AddLabel(UiLanguage.Text("Période", "Period"), left, 207);

                var line = new Microsoft.UI.Xaml.Shapes.Polyline { Stroke = accent, StrokeThickness = 2, IsHitTestVisible = false };
                plot.Children.Add(line);
                var interval = Math.Max(1, (int)Math.Ceiling(horizon / 10d));
                for (var index = 0; index < horizon; index++)
                {
                    var x = left + width * index / Math.Max(1, horizon - 1);
                    if (index == 0 || index == horizon - 1 || (index % interval == 0 && horizon - index > 2))
                        AddLabel((index + 1).ToString(CultureInfo.CurrentCulture), x - 5, 184);
                    if (double.IsNaN(values[index]))
                    {
                        line = new Microsoft.UI.Xaml.Shapes.Polyline { Stroke = accent, StrokeThickness = 2, IsHitTestVisible = false };
                        plot.Children.Add(line);
                        continue;
                    }
                    var unlimited = double.IsPositiveInfinity(values[index]);
                    var y = unlimited ? top : top + height * (1 - values[index] / maximum);
                    if (unlimited)
                    {
                        if (line.Points.Count > 0)
                        {
                            line = new Microsoft.UI.Xaml.Shapes.Polyline { Stroke = accent, StrokeThickness = 2, IsHitTestVisible = false };
                            plot.Children.Add(line);
                        }
                    }
                    else
                        line.Points.Add(new Windows.Foundation.Point(x, y));
                    var period = index;
                    var point = new Microsoft.UI.Xaml.Shapes.Ellipse
                    {
                        Width = index == active ? 12 : 7, Height = index == active ? 12 : 7,
                        Fill = unlimited ? Brush(35, 130, 88) : accent, IsHitTestVisible = false
                    };
                    var hit = new Border
                    {
                        Width = Math.Clamp(width / Math.Max(1, horizon - 1), 4, 22),
                        Height = 22, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
                    };
                    ToolTipService.SetToolTip(hit, $"Période {index + 1} · {inputs[index].Text}");
                    hit.PointerPressed += (_, args) =>
                    {
                        inputs[period].Focus(FocusState.Programmatic);
                        inputs[period].SelectAll();
                        inputs[period].StartBringIntoView();
                        args.Handled = true;
                    };
                    Canvas.SetLeft(point, x - point.Width / 2);
                    Canvas.SetTop(point, y - point.Height / 2);
                    Canvas.SetLeft(hit, x - hit.Width / 2);
                    Canvas.SetTop(hit, y - hit.Height / 2);
                    plot.Children.Add(point);
                    plot.Children.Add(hit);
                }
                void AddLabel(string text, double x, double y)
                {
                    var label = CapacityText(text);
                    Canvas.SetLeft(label, x);
                    Canvas.SetTop(label, y);
                    plot.Children.Add(label);
                }
            }

            void ShowPastePreview(int first, string[] pasted)
            {
                RecordTyping();
                var before = inputs.Skip(first).Take(pasted.Length).Select(field => field.Text).ToArray();
                var proposed = new string?[pasted.Length];
                var selected = new CheckBox[pasted.Length];
                var preview = new StackPanel { Spacing = 8 };
                preview.Children.Add(SiteSectionTitle("Aperçu du collage", Symbol.Paste, "Paste preview"));

                var apply = UiLanguage.Attach(new Button { Style =
                    (Style)Application.Current.Resources["AccentButtonStyle"] }, ContentControl.ContentProperty, "Appliquer la sélection", "Apply selection");
                var cancel = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Retour à la saisie", "Back to data entry");
                preview.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { apply, cancel } });
                var selectAll = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tout cocher", "Select all");
                var clearAll = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tout décocher", "Clear all");
                var filter = UiLanguage.Attach(new CheckBox(), ContentControl.ContentProperty, "Modifiées ou en erreur uniquement", "Edited or invalid only");
                preview.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { selectAll, clearAll } });
                preview.Children.Add(filter);
                var table = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
                preview.Children.Add(table);
                var header = PreviewRow(heading: true);
                var headings = new[] { "", UiLanguage.Text("Période", "Period"), UiLanguage.Text("Ancienne valeur", "Previous value"), UiLanguage.Text("Nouvelle valeur", "New value"), UiLanguage.Text("État", "Status") };
                for (var column = 0; column < headings.Length; column++)
                    AddCell(header, column, CapacityText(headings[column]));
                table.Children.Add(header);

                for (var offset = 0; offset < pasted.Length; offset++)
                {
                    var raw = pasted[offset].Trim();
                    var valid = TryValue(raw, out var amount);
                    proposed[offset] = valid ? FormatValue(amount, CultureInfo.CurrentCulture, "∞") : null;
                    var changed = valid && (!TryValue(before[offset], out var previous) || previous != amount);
                    var period = first + offset + 1;
                    var box = new CheckBox { MinWidth = 0, Padding = new Thickness(0),
                        IsEnabled = changed, IsChecked = changed };
                    UiLanguage.Attach(box, AutomationProperties.NameProperty,
                        $"Appliquer le coût de la période {period}", $"Apply the cost for period {period}");
                    selected[offset] = box;
                    var row = PreviewRow(heading: false);
                    table.Children.Add(row);
                    AddCell(row, 0, box);
                    AddCell(row, 1, CapacityText(period.ToString(CultureInfo.CurrentCulture)));
                    AddCell(row, 2, CapacityText(before[offset]));
                    AddCell(row, 3, CapacityText(proposed[offset] ?? (raw.Length == 0 ? "—" : raw)));
                    var status = CapacityText(!valid ? UiLanguage.Text("Valeur invalide", "Invalid value") : changed ? UiLanguage.Text("Modifié", "Edited") : UiLanguage.Text("Inchangé", "Unchanged"));
                    if (!valid)
                        status.Foreground = message.Foreground;
                    AddCell(row, 4, status);
                    box.Checked += (_, _) => UpdateApply();
                    box.Unchecked += (_, _) => UpdateApply();
                }
                selectAll.Click += (_, _) => SetSelection(true);
                clearAll.Click += (_, _) => SetSelection(false);
                filter.Checked += (_, _) => FilterRows(true);
                filter.Unchecked += (_, _) => FilterRows(false);
                UpdateApply();
                var previousOffset = scroll.HorizontalOffset;
                applyCosts.IsEnabled = false;
                message.Text = "";
                scroll.Content = preview;
                scroll.ChangeView(0, 0, null, true);
                cancel.Focus(FocusState.Programmatic);
                cancel.Click += (_, _) => ReturnToInput();
                apply.Click += (_, _) =>
                {
                    var after = before.Select((value, offset) =>
                        selected[offset].IsChecked == true ? proposed[offset]! : value).ToArray();
                    if (!before.SequenceEqual(after))
                    {
                        undo.Push((first, before, after));
                        if (useStockHistory)
                            replayStockDraft = ReplayDraft;
                        redo.Clear();
                        WriteBlock(first, after);
                    }
                    ReturnToInput();
                };

                void UpdateApply() => apply.IsEnabled = selected.Any(box => box.IsChecked == true);

                void SetSelection(bool value)
                {
                    foreach (var box in selected.Where(box => box.IsEnabled))
                        box.IsChecked = value;
                }

                void FilterRows(bool onlyChanges)
                {
                    for (var offset = 0; offset < proposed.Length; offset++)
                    {
                        var unchanged = proposed[offset] is not null && !selected[offset].IsEnabled;
                        table.Children[offset + 1].Visibility =
                            onlyChanges && unchanged ? Visibility.Collapsed : Visibility.Visible;
                    }
                }

                static Grid PreviewRow(bool heading)
                {
                    var row = TableAppearance.Row(heading);
                    foreach (var width in new[] { 32, 64, 112, 112, 112 })
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
                    return row;
                }

                static void AddCell(Grid row, int column, FrameworkElement element)
                {
                    element.VerticalAlignment = VerticalAlignment.Center;
                    Put(row, column, element);
                }

                void ReturnToInput()
                {
                    var input = inputs[first];
                    input.Loaded += RestoreFocus;
                    scroll.Content = panel;
                    applyCosts.IsEnabled = true;

                    void RestoreFocus(object sender, RoutedEventArgs args)
                    {
                        input.Loaded -= RestoreFocus;
                        scroll.ChangeView(previousOffset, 0, null, true);
                        input.Focus(FocusState.Programmatic);
                        input.StartBringIntoView();
                    }
                }
            }

            void WriteBlock(int first, string[] block)
            {
                applyingBlock = true;
                for (var offset = 0; offset < block.Length; offset++)
                    inputs[first + offset].Text = block[offset];
                applyingBlock = false;
                if (inputs[active].FocusState != FocusState.Unfocused)
                {
                    editingPeriod = active;
                    previousText = inputs[active].Text;
                }
            }

            var values = new double[horizon];
            applyCosts.Click += (_, _) =>
            {
                if (pastePending || document != instance || record.Document != instance.Root.Document)
                    return;
                for (var index = 0; index < horizon; index++)
                {
                    if (TryValue(inputs[index].Text, out values[index]))
                        continue;
                    message.Text = UiLanguage.Text($"Période {index + 1} : saisissez une valeur positive ou nulle.",
                        $"Period {index + 1}: enter a nonnegative value.");
                    inputs[index].Focus(FocusState.Programmatic);
                    inputs[index].StartBringIntoView();
                    return;
                }
                if (existing is null && member is null)
                    return;
                existing ??= instance.AddChild(record, member!);
                existing.Elements("values").Remove();
                existing.Add(values.Select(value => new XElement("values", FormatValue(value, CultureInfo.InvariantCulture, "INF"))));

                Changed($"{label} · {subject}");
                replayStockDraft = null;
                undo.Clear();
                redo.Clear();
                refreshAvailability();
                message.Text = "";
            };
        }

        FrameworkElement Quantity(XElement record, string item, string warehouse)
        {
            var attribute = record.Attribute("initialInventory");
            var raw = attribute?.Value ?? "0";
            var input = new TextBox
            {
                Text = TryDemandQuantity(raw, out var initial) ? initial.ToString("R", CultureInfo.CurrentCulture) : raw,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(input, $"Stock initial · {item} · {warehouse}");
            NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
            var error = CapacityText("");
            error.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            var guidance = CapacityText("");
            guidance.Foreground = error.Foreground;
            guidance.Visibility = Visibility.Collapsed;
            if (attribute is not null)
                fields.Add((input, error, attribute));
            else
                error.Visibility = Visibility.Collapsed;
            input.TextChanged += (_, _) =>
            {
                var valid = TryDemandQuantity(input.Text, out _);
                guidance.Text = valid ? "" : UiLanguage.Text("Saisissez un nombre positif ou nul.", "Enter a non-negative number.");
                guidance.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            };
            input.LostFocus += (_, _) => Commit();
            input.KeyDown += (_, args) =>
            {
                if (args.Key == Windows.System.VirtualKey.Enter)
                {
                    Commit();
                    args.Handled = true;
                }
            };
            return new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
                Children = { input, error, guidance } };

            void Commit()
            {
                if (busy || document != instance || record.Document != instance.Root.Document)
                    return;
                if (!TryDemandQuantity(input.Text, out var quantity))
                {
                    input.Text = TryDemandQuantity(raw, out var previous)
                        ? previous.ToString("R", CultureInfo.CurrentCulture) : raw;
                    return;
                }
                if (TryDemandQuantity(raw, out var stored) && stored == quantity)
                    return;
                raw = quantity.ToString("R", CultureInfo.InvariantCulture);
                record.SetAttributeValue("initialInventory", raw);
                Changed($"Stock initial · {item} · {warehouse}");
                if (warehouseSite is not null && plantStockEditor is null)
                    Draw();
            }
        }

        static Dictionary<int, XElement> UniqueById(IEnumerable<XElement> nodes) =>
            nodes.Where(node => GuidedSupplyNetwork.Id(node).HasValue)
                .GroupBy(node => GuidedSupplyNetwork.Id(node)!.Value)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());

        Grid Row(bool heading)
        {
            var row = TableAppearance.Row(heading);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = warehouseSite is null ? new GridLength(1, GridUnitType.Star) : new GridLength(0) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(156) });
            if (warehouseSite is null)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            }
            return row;
        }

        static StackPanel Identity(string name, string subtitle, Symbol icon)
        {
            var caption = CapacityText(subtitle);
            caption.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
                Children = { new SymbolIcon(icon), new StackPanel
                    { Children = { new TextBlock { Text = name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, caption } } }
            };
        }
    }
}
