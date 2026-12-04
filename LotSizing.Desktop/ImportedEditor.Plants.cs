using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void RenderSitesCatalog(XElement chain, XElement? plants)
    {
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Sites et ressources", "Sites and resources");
        var entries = plants?.Elements("plant").ToArray() ?? [];
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(SiteSectionTitle("Usines", Symbol.Home, "Plants"));
        var search = new TextBox
        {
            PlaceholderText = UiLanguage.Text("Rechercher par nom ou référence", "Search by name or reference"), MaxWidth = 390,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(search, UiLanguage.Text("Rechercher une usine", "Search for a plant"));
        content.Children.Add(search);
        var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 400 };
        list.SelectionChanged += (_, _) =>
        {
            if (!busy && list.SelectedItem is ListViewItem { Tag: XElement plant })
                Open(plant);
        };
        content.Children.Add(list);
        var empty = UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Aucune usine ne correspond à la recherche.", "No plants match your search.");
        content.Children.Add(empty);
        search.TextChanged += (_, _) => Draw();
        Draw();
        Fields.Children.Add(InspectorCard(content));
        if (plants is not null)
            AddRecordLink(UiLanguage.Text("Gérer la liste des usines", "Manage plants"), plants);
        else
            AddCollectionEntry("plants", UiLanguage.Text("Ajouter la rubrique des usines", "Add the plants section"));

        var siteList = new StackPanel { Spacing = 8 };
        siteList.Children.Add(SiteSectionTitle("Entrepôts autonomes", Symbol.Home, "Standalone warehouses"));
        foreach (var warehouseSite in GuidedSupplyNetwork.Records(chain, "standaloneWarehouses"))
        {
            var name = SiteName(warehouseSite);
            var siteButton = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 12,
                    Children = { SiteIllustration(SiteKind.StandaloneWarehouse, 38),
                        new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children =
                        {
                            new TextBlock { Text = name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                            CapacityText(UiLanguage.Text($"Site de stockage · Réf. {SiteReference(warehouseSite)}", $"Storage site · Ref. {SiteReference(warehouseSite)}"))
                        } } }
                }
            };
            AutomationProperties.SetName(siteButton, UiLanguage.Text($"Ouvrir le site · {name}", $"Open site · {name}"));
            siteButton.Click += (_, _) => { if (!busy) Open(warehouseSite); };
            siteList.Children.Add(siteButton);
        }
        if (siteList.Children.Count == 1)
            siteList.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun entrepôt autonome renseigné.", "No standalone warehouses defined."));
        Fields.Children.Add(InspectorCard(siteList));
        if (chain.Element("inventories") is XElement inventory)
            AddRecordLink(UiLanguage.Text("Tous les stocks", "All inventory"), inventory);
        else
            AddCollectionEntry("inventories", UiLanguage.Text("Ajouter la rubrique Stocks", "Add the inventory section"));
        if (chain.Element("standaloneWarehouses") is XElement warehouses)
            AddRecordLink(UiLanguage.Text("Gérer la liste des entrepôts autonomes", "Manage standalone warehouses"), warehouses);
        else
            AddCollectionEntry("standaloneWarehouses", UiLanguage.Text("Ajouter la rubrique des entrepôts autonomes", "Add the standalone warehouses section"));

        void AddCollectionEntry(string memberName, string label)
        {
            if (document?.Members(chain).FirstOrDefault(member => member.Name == memberName) is not GuidedMember declaration)
                return;
            var add = new Button { Content = label };
            add.Click += (_, _) =>
            {
                if (busy || document is null || chain.Element(memberName) is not null)
                    return;
                var collection = document.AddChild(chain, declaration);
                Changed(label);
                Open(collection);
            };
            Fields.Children.Add(add);
        }

        void Draw()
        {
            list.Items.Clear();
            var query = search.Text.Trim();
            foreach (var plant in entries.Where(plant => SiteName(plant).Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                ((string?)plant.Attribute("id"))?.Contains(query, StringComparison.Ordinal) == true))
            {
                var name = SiteName(plant);
                var centerCount = plant.Element("workCenters")?.Elements("workCenter").Count() ?? 0;
                var warehouse = plant.Element("warehouse");
                var title = new TextBlock { Text = name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
                var summary = UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty,
                    $"Réf. {SiteReference(plant)} · {(warehouse is null ? "Entrepôt à renseigner" : SiteName(warehouse))} · {CenterCount(centerCount, english: false)}",
                    $"Ref. {SiteReference(plant)} · {(warehouse is null ? "Plant warehouse missing" : SiteName(warehouse))} · {CenterCount(centerCount, english: true)}");
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 5, 0, 5),
                    Children =
                    {
                        SiteIllustration(SiteKind.Plant, 38),
                        new StackPanel { Spacing = 3, Children = { title, summary } }
                    }
                };
                var entry = new ListViewItem { Content = row, Tag = plant };
                AutomationProperties.SetName(entry, $"{name} · {summary.Text}");
                entry.ContextFlyout = CreateSheetContextMenu(name,
                    ("Ouvrir la fiche", Symbol.OpenFile, () => Open(plant)));
                list.Items.Add(entry);
            }
            empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private (bool IsWarehouse, string? Reference)? plantDiagramResource;
    private bool plantDiagramExpanded;

    private void RenderPlantSheet(XElement plant, XElement? restoredWorkCenter)
    {
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Sites et ressources  /  Usines", "Sites and resources  /  Plants");
        var warehouse = plant.Element("warehouse");
        var workCenters = plant.Element("workCenters");
        var centers = workCenters?.Elements("workCenter").ToArray() ?? [];
        var title = new TextBlock
        {
            Text = SiteName(plant), FontSize = 27, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = Brush(255, 255, 255), TextWrapping = TextWrapping.Wrap
        };
        var banner = new Grid { ColumnSpacing = 14 };
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        banner.ColumnDefinitions.Add(new ColumnDefinition());
        Put(banner, 0, SiteIllustration(SiteKind.Plant, 62));
        Put(banner, 1, new StackPanel
        {
            Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiLanguage.AttachDynamic(new TextBlock { Foreground = Brush(175, 216, 249) }, TextBlock.TextProperty, () => UiLanguage.Format("Usine · Réf. {0}", "Plant · Ref. {0}", SiteReference(plant))),
                title,
                UiLanguage.Attach(new TextBlock { Foreground = Brush(222, 235, 250) }, TextBlock.TextProperty,
                    $"{(warehouse is null ? "Entrepôt à renseigner" : "1 entrepôt rattaché")} · {CenterCount(centers.Length, english: false)}",
                    $"{(warehouse is null ? "Plant warehouse missing" : "1 attached warehouse")} · {CenterCount(centers.Length, english: true)}")
            }
        });
        Fields.Children.Add(new Border
        {
            Background = Brush(18, 41, 70), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16), Child = banner
        });

        var updateDiagramNames = new Dictionary<XElement, Action<string>>();
        var identity = new StackPanel { Spacing = 9 };
        identity.Children.Add(SiteSectionTitle("Identité de l’usine", Symbol.Edit, "Plant identity"));
        var plantName = CompactSiteName();
        identity.Children.Add(plantName);
        AddSiteName(plant, "Nom de l’usine", plantName, value =>
        {
            title.Text = value;
            UpdateDiagramName(plant, value);
        }, englishLabel: "Plant name");
        var advanced = SiteSettingsButton(UiLanguage.Text("Paramètres de l’usine", "Plant settings"), "Paramètres");
        UiLanguage.Attach(((StackPanel)advanced.Content).Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, "Paramètres", "Settings");
        advanced.Click += (_, _) => { if (!busy) Render(usePlantSheet: false); };
        identity.Children.Add(advanced);

        var nameEditors = new Dictionary<XElement, (Panel Host, StackPanel Input, TextBlock Summary)>();
        var capacityEditors = new Dictionary<XElement, FrameworkElement>();
        var capacityNames = new Dictionary<XElement, Action<string>>();
        Action<XElement>? showCapacityFromRow = null;
        var storage = new StackPanel { Spacing = 9 };
        var storageCard = InspectorCard(storage);
        storage.Children.Add(SiteSectionTitle("Entrepôt rattaché", Symbol.Home, "Plant warehouse"));
        if (warehouse is null)
            storage.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Aucun entrepôt renseigné. Ouvrez les paramètres de l’usine pour l’ajouter.", "No warehouse defined. Open the plant settings to add one."));
        else
        {
            var name = CompactSiteName();
            AddSiteName(warehouse, "Nom de l’entrepôt", name, value => UpdateResourceName(warehouse, value), showHeader: true, englishLabel: "Warehouse name");
            storage.Children.Add(name);
            var summary = SiteNameSummary(warehouse);
            storage.Children.Add(summary);
            nameEditors.Add(warehouse, (storage, name, summary));
            var details = SiteSettingsButton(UiLanguage.Text("Paramètres de l’entrepôt", "Warehouse settings"), "Paramètres");
            UiLanguage.Attach(((StackPanel)details.Content).Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, "Paramètres", "Settings");
            details.Click += (_, _) => { if (!busy) Open(warehouse, useSiteSheet: false); };
            var capacity = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children = { new SymbolIcon(Symbol.Forward), UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Capacités", "Capacity") }
                }
            };
            AutomationProperties.SetName(capacity, UiLanguage.Text("Afficher les capacités de l’entrepôt", "Show warehouse capacities"));
            capacity.Click += (_, _) => showCapacityFromRow?.Invoke(warehouse);
            var stocks = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Stocks", "Inventory");
            AutomationProperties.SetName(stocks, UiLanguage.Text("Ouvrir les stocks de l’entrepôt rattaché", "Open the attached warehouse inventory"));
            stocks.Click += (_, _) => { if (!busy) Open(warehouse); };
            storageCard.Tapped += (_, args) =>
            {
                if (args.OriginalSource is DependencyObject source &&
                    (IsWithin(source, name) || IsWithin(source, details) || IsWithin(source, capacity) || IsWithin(source, stocks)))
                    return;
                showCapacityFromRow?.Invoke(warehouse);
            };
            storage.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6, Children = { capacity, stocks, details }
            });
        }


        var nodeButtons = new Dictionary<XElement, Button>();
        XElement? inspectedResource = null;
        double DiagramWidth() => Math.Max(0, FieldsScroll.ActualWidth - 65);
        double InspectorWidth() => DiagramWidth() >= 825 ? Math.Clamp(DiagramWidth() * 0.46, 375, 760) : DiagramWidth();
        Action<XElement>? showResource = null;
        Func<XElement, Task>? removeCenter = null;
        Action<XElement>? renameCenter = null;
        var resources = new StackPanel { Spacing = 8 };
        resources.Children.Add(SiteSectionTitle("Postes de charge", Symbol.Setting, "Work centres"));
        if (centers.Length == 0)
            resources.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Aucun poste de charge renseigné.", "No work centres defined."));
        var resourceList = new StackPanel { Spacing = 4 };
        foreach (var center in centers)
        {
            var reference = SiteReference(center);
            var row = new Grid { ColumnSpacing = 4 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = CompactSiteName();
            AddSiteName(center, UiLanguage.Format("Nom du poste de charge · Réf. {0}", "Work centre name · Ref. {0}", reference), name,
                value => UpdateResourceName(center, value), showHeader: false);
            var editorHost = new StackPanel { Visibility = Visibility.Collapsed, Children = { name } };
            var summary = SiteNameSummary(center);
            summary.Visibility = Visibility.Visible;
            var label = new Grid { ColumnSpacing = 8 };
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.ColumnDefinitions.Add(new ColumnDefinition());
            Put(label, 0, new SymbolIcon(WorkCenterSymbol(center)) { Foreground = Brush(42, 122, 179) });
            Put(label, 1, summary);
            var open = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(open, UiLanguage.Text($"Ouvrir la fiche du poste · {SiteName(center)}", $"Open work centre record · {SiteName(center)}"));
            open.Click += (_, _) => showCapacityFromRow?.Invoke(center);
            var menu = new MenuFlyout();
            AddSiteContextCommand(menu, "Ouvrir la fiche", "Open record", Symbol.OpenFile, () => showCapacityFromRow?.Invoke(center));
            AddSiteContextCommand(menu, "Renommer", "Rename", Symbol.Edit, () => renameCenter?.Invoke(center));
            AddSiteContextCommand(menu, "Supprimer", "Delete", Symbol.Delete, async () => { if (removeCenter is { } remove) await remove(center); });
            AppendContextHistory(menu);
            open.ContextFlyout = menu;
            nameEditors.Add(center, (editorHost, name, summary));
            var details = SiteSettingsButton(UiLanguage.Text($"Paramètres du poste de charge · Réf. {reference}", $"Work centre settings · Ref. {reference}"));
            details.Click += async (_, _) => await EditWorkCenterSettings(plant, center, details.XamlRoot);
            Put(row, 0, open);
            Put(row, 1, details);
            resourceList.Children.Add(new StackPanel { Children = { row, editorHost } });
        }
        if (resourceList.Children.Count > 0)
            resources.Children.Add(new ScrollViewer { MaxHeight = 210, Content = resourceList });
        if (workCenters is not null)
            resources.Children.Add(ResourceDetailsButton("Gérer les postes de charge", workCenters, "Manage work centres"));
        var identityCard = InspectorCard(identity);
        var resourcesCard = InspectorCard(resources);
        var articles = new StackPanel { Spacing = 8 };
        var articlesCard = InspectorCard(articles);
        Expander? routingPanel = null;
        routingPanel = CreateWorkCenterSections(plant, refreshPlantArticles: RefreshArticles,
            openOperationPost: resource => showCapacityFromRow?.Invoke(resource)) as Expander;
        RefreshArticles();

        void RefreshArticles()
        {
            articles.Children.Clear();
            articles.Children.Add(SiteSectionTitle("Articles fabriqués", Symbol.Tag, "Manufactured items"));
            var list = new StackPanel { Spacing = 4 };
            var declared = ManufacturedArticleIds(plant).ToHashSet();
            if (document?.Root.Element("supplyChain") is { } chain)
            {
                var items = GuidedSupplyNetwork.Records(chain, "items")
                    .Where(item => GuidedSupplyNetwork.Id(item) is int id && declared.Contains(id))
                    .GroupBy(item => GuidedSupplyNetwork.Id(item)!.Value).Where(group => group.Count() == 1)
                    .OrderBy(group => ProductName(group.Single()), StringComparer.CurrentCultureIgnoreCase);
                var plantId = GuidedSupplyNetwork.Id(plant);
                var byArticle = GuidedSupplyNetwork.Records(chain, "productionRoutings")
                    .Where(route => GuidedSupplyNetwork.Id(route, "plantId") == plantId)
                    .ToLookup(route => GuidedSupplyNetwork.Id(route, "itemId"));
                var parameters = GuidedSupplyNetwork.Records(chain, "productionCharacteristics")
                    .Where(record => GuidedSupplyNetwork.Id(record.Element("workCenter"), "plantId") == plantId)
                    .ToLookup(record => (GuidedSupplyNetwork.Id(record, "itemId"),
                        GuidedSupplyNetwork.Id(record.Element("workCenter"), "workCenterId")));
                foreach (var group in items)
                {
                    var item = group.Single();
                    var name = ProductName(item);
                    var label = new Grid { ColumnSpacing = 8 };
                    label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    label.ColumnDefinitions.Add(new ColumnDefinition());
                    Put(label, 0, BomIllustration(item, 24));
                    Put(label, 1, new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center });
                    var row = new Button { HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = label };
                    AutomationProperties.SetName(row, UiLanguage.Text($"Ouvrir la fiche article · {name}", $"Open item record · {name}"));
                    row.Click += (_, _) => OpenArticlePanel(group.Key);
                    var menu = new MenuFlyout();
                    AddSiteContextCommand(menu, "Ouvrir la fiche article", "Open item record", Symbol.OpenFile, () => OpenArticlePanel(group.Key));
                    AppendContextHistory(menu);
                    row.ContextFlyout = menu;
                    var issues = new List<(string Message, Action Activate)>();
                    var gammes = byArticle[group.Key].ToArray();
                    if (gammes.Length == 0)
                        Issue(UiLanguage.Text("Aucune gamme définie", "No routing defined"), () => OpenArticlePanel(group.Key));
                    foreach (var gamme in gammes)
                    {
                        var routeId = GuidedSupplyNetwork.Id(gamme);
                        var operations = gamme.Element("workCenters")?.Elements("workCenterReference").ToArray() ?? [];
                        if (operations.Length == 0)
                            Issue(UiLanguage.Text($"Gamme {routeId} · Aucune opération", $"Routing {routeId} · No operation"), () => OpenArticlePanel(group.Key, routeId));
                        else if (!RoutingOrderConfirmed(gamme))
                            Issue(UiLanguage.Text($"Gamme {routeId} · Ordre à confirmer", $"Routing {routeId} · Order to confirm"), () => OpenArticlePanel(group.Key, routeId));

                        var references = operations.ToLookup(reference =>
                            (GuidedSupplyNetwork.Id(reference, "plantId"), GuidedSupplyNetwork.Id(reference, "workCenterId")));
                        for (var index = 0; index < operations.Length; index++)
                        {
                            var reference = operations[index];
                            var postId = GuidedSupplyNetwork.Id(reference, "workCenterId");
                            var matches = centers.Where(post => GuidedSupplyNetwork.Id(post) == postId).Take(2).ToArray();
                            var operationIndex = index;
                            var referencePlant = GuidedSupplyNetwork.Id(reference, "plantId");
                            if (postId is not > 0 || referencePlant != plantId || matches.Length != 1 ||
                                references[(referencePlant, postId)].Count() > 1)
                                Issue(UiLanguage.Text($"Gamme {routeId} · Poste de charge à vérifier", $"Routing {routeId} · Check work centre"), () => OpenArticlePanel(group.Key, routeId, operationIndex));
                            else if (parameters[(group.Key, postId)].Count() != 1)
                                Issue(UiLanguage.Text($"Gamme {routeId} · {SiteName(matches[0])} · Paramètres à vérifier", $"Routing {routeId} · {SiteName(matches[0])} · Check settings"),
                                    () => OpenArticlePanel(group.Key, routeId, operationIndex));
                        }
                    }
                    if (issues.Count == 0)
                    {
                        list.Children.Add(row);
                        continue;
                    }

                    // Adjacent hit targets let the article and its warning act independently.
                    var articleRow = new Grid { ColumnSpacing = 2 };
                    articleRow.ColumnDefinitions.Add(new ColumnDefinition());
                    articleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    Put(articleRow, 0, row);
                    var sign = new Grid { Width = 22, Height = 22 };
                    sign.Children.Add(new Microsoft.UI.Xaml.Shapes.Polygon
                    {
                        Points = new Microsoft.UI.Xaml.Media.PointCollection
                        {
                            new Windows.Foundation.Point(11, 2), new Windows.Foundation.Point(21, 19),
                            new Windows.Foundation.Point(1, 19)
                        },
                        Fill = Brush(255, 250, 242), Stroke = Brush(175, 38, 24), StrokeThickness = 2,
                        StrokeLineJoin = Microsoft.UI.Xaml.Media.PenLineJoin.Round
                    });
                    sign.Children.Add(new TextBlock { Text = "!", Foreground = Brush(58, 35, 31),
                        FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                    var warning = new Button { Content = sign, Padding = new Thickness(8, 3, 8, 3),
                        VerticalAlignment = VerticalAlignment.Stretch };
                    var description = string.Join(Environment.NewLine, issues.Select(issue => issue.Message));
                    AutomationProperties.SetName(warning, $"Alertes · {name} · {description}");
                    ToolTipService.SetToolTip(warning, description);
                    Put(articleRow, 1, warning);
                    if (issues.Count == 1)
                        warning.Click += (_, _) => issues[0].Activate();
                    else
                    {
                        var issueMenu = new MenuFlyout();
                        foreach (var issue in issues)
                            AddContextCommand(issueMenu, issue.Message, Symbol.Important, issue.Activate);
                        warning.Flyout = issueMenu;
                    }
                    list.Children.Add(articleRow);

                    void Issue(string message, Action activate) => issues.Add((message, activate));
                }
            }
            if (list.Children.Count == 0)
                articles.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun article fabriqué déclaré.", "No manufactured items declared."));
            else
                articles.Children.Add(new ScrollViewer { MaxHeight = 250, Content = list });
            var manage = UiLanguage.Attach(new Button { IsEnabled = routingPanel is not null }, ContentControl.ContentProperty, "Gérer les articles fabriqués", "Manage manufactured items");
            manage.Click += (_, _) => OpenArticlePanel(null);
            articles.Children.Add(manage);
        }

        void OpenArticlePanel(int? articleId, int? routeId = null, int? operationIndex = null)
        {
            if (busy || routingPanel is null)
                return;
            inspectedPlantArticle = articleId is int id ? (GuidedSupplyNetwork.Id(plant), id) : null;
            expandedRouteGraph = routeId.HasValue ? (GuidedSupplyNetwork.Id(plant), routeId) : null;
            targetedRouteOperation = routeId.HasValue ? operationIndex ?? -1 : null;
            if (routingPanel.IsExpanded)
                routingPanel.IsExpanded = false;
            routingPanel.IsExpanded = true;
            routingPanel.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
        }

        var storedArticles = new StackPanel { Spacing = 6 };
        var stockInspector = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        Action? restoreStockInspector = null;
        storedArticles.Children.Add(SiteSectionTitle("Articles stockés", Symbol.Tag, "Stored items"));
        if (warehouse is not null && document?.Root.Element("supplyChain") is { } stockChain &&
            GuidedSupplyNetwork.Id(plant) is int plantId &&
            GuidedSupplyNetwork.Records(stockChain, "plants").Count(site => GuidedSupplyNetwork.Id(site) == plantId) == 1)
        {
            var stockItems = GuidedSupplyNetwork.Records(stockChain, "items").ToLookup(item => GuidedSupplyNetwork.Id(item));
            var existingStocks = GuidedSupplyNetwork.Records(stockChain, "inventories")
                .Where(record => IsStockWarehouse(record, "plantWarehouse", plantId)).ToArray();
            var (manage, removeStock) = CreateStockManagement(stockChain, warehouse, SiteKind.PlantWarehouse, plant, plantId, existingStocks);
            foreach (var stock in existingStocks)
            {
                var id = GuidedSupplyNetwork.Id(stock, "itemId");
                var items = stockItems[id].Take(2).ToArray();
                var name = items.Length == 1 ? ProductName(items[0]) : $"Article à vérifier · {id}";
                var label = new Grid { ColumnSpacing = 8 };
                label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                label.ColumnDefinitions.Add(new ColumnDefinition());
                Put(label, 0, items.Length == 1 ? BomIllustration(items[0], 24) : new SymbolIcon(Symbol.Tag));
                Put(label, 1, new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center });
                var open = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(open, UiLanguage.Text($"Paramètres du stock · {name}", $"Inventory settings · {name}"));
                open.Click += (_, _) =>
                {
                    if (busy)
                        return;
                    OpenStockInspector(stock);
                };

                var warning = new Button { Content = new FontIcon { Glyph = "\uE7BA", FontSize = 17,
                    Foreground = Brush(175, 38, 24) }, Padding = new Thickness(7, 3, 7, 3),
                    Visibility = Visibility.Collapsed };
                warning.Click += (_, _) => { if (!busy) Open(stock); };
                var row = new Grid { ColumnSpacing = 4 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Put(row, 0, open);
                Put(row, 1, warning);
                var menu = new MenuFlyout();
                var removeCommand = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Remove) }, MenuFlyoutItem.TextProperty, "Retirer du stock");
                removeCommand.Click += async (_, _) => await removeStock(stock, name);
                menu.Items.Add(removeCommand);
                AppendContextHistory(menu);
                open.ContextFlyout = menu;
                storedArticles.Children.Add(row);

                var messages = new List<TextBlock>();
                foreach (var target in stock.DescendantsAndSelf().Cast<XObject>().Concat(stock.DescendantsAndSelf().Attributes()))
                {
                    var diagnostic = new TextBlock();
                    messages.Add(diagnostic);
                    fields.Add((warning, diagnostic, target));
                    diagnostic.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
                    {
                        var description = string.Join(Environment.NewLine,
                            messages.Select(message => message.Text).Where(text => text.Length > 0).Distinct());
                        warning.Visibility = description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                        AutomationProperties.SetName(warning, $"Anomalies du stock · {name} · {description}");
                        ToolTipService.SetToolTip(warning, description);
                    });
                }
            }
            if (inspectedPlantStock is { } bookmark && bookmark.PlantId == plantId &&
                existingStocks.Where(stock => GuidedSupplyNetwork.Id(stock, "itemId") == bookmark.ItemId)
                    .Take(2).ToArray() is [var selectedStock])
                restoreStockInspector = () => OpenStockInspector(selectedStock);

            void OpenStockInspector(XElement stock)
            {
                var selection = (plantId, GuidedSupplyNetwork.Id(stock, "itemId"));
                if (inspectedPlantStock != selection)
                    inspectedStockSeries = null;
                inspectedPlantStock = selection;
                stockInspector.Visibility = Visibility.Visible;
                AddStockTable(stockChain, [stock], warehouse, stockInspector, () =>
                {
                    inspectedPlantStock = null;
                    inspectedStockSeries = null;
                    stockInspector.Visibility = Visibility.Collapsed;
                });
            }

            if (existingStocks.Length == 0)
                storedArticles.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun article stocké.", "No items in inventory."));

            storedArticles.Children.Add(manage);
        }
        if (storedArticles.Children.Count == 1)
            storedArticles.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun article stocké.", "No items in inventory."));

        var cards = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, ColumnSpacing = 12, RowSpacing = 10 };
        FrameworkElement[] siteCards = [identityCard, storageCard, resourcesCard, articlesCard, InspectorCard(storedArticles)];
        foreach (var card in siteCards)
        {
            cards.ColumnDefinitions.Add(new ColumnDefinition());
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.VerticalAlignment = VerticalAlignment.Top;
            cards.Children.Add(card);
        }

        void FitCards()
        {
            var width = Math.Max(0, FieldsScroll.ActualWidth - 16);
            var columns = width >= 700 ? 3 : 1;
            for (var index = 0; index < siteCards.Length; index++)
            {
                cards.ColumnDefinitions[index].Width = index < columns ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                cards.RowDefinitions[index].Height = index * columns < siteCards.Length ? GridLength.Auto : new GridLength(0);
                Grid.SetColumn(siteCards[index], index % columns);
                Grid.SetRow(siteCards[index], index / columns);
            }
            var minimumNameWidth = Math.Clamp(width / columns - 155, 0, 160);
            foreach (var (_, input, _) in nameEditors.Values)
                input.MinWidth = minimumNameWidth;
        }

        void ResizeCards(object sender, SizeChangedEventArgs args) => FitCards();
        cards.Loaded += (_, _) => { FieldsScroll.SizeChanged += ResizeCards; FitCards(); };
        cards.Unloaded += (_, _) => FieldsScroll.SizeChanged -= ResizeCards;
        Fields.Children.Add(cards);
        Fields.Children.Add(stockInspector);
        void FitStockInspector(object? sender, SizeChangedEventArgs? args)
        {
            if (FieldsScroll.ActualWidth > 40)
                stockInspector.Width = FieldsScroll.ActualWidth - 24;
        }
        stockInspector.Loaded += (_, _) => { FieldsScroll.SizeChanged += FitStockInspector; FitStockInspector(null, null); };
        stockInspector.Unloaded += (_, _) => FieldsScroll.SizeChanged -= FitStockInspector;
        restoreStockInspector?.Invoke();
        if (routingPanel is not null)
            Fields.Children.Add(InspectorCard(routingPanel));
        AddPlantCapacityCard(plant, warehouse, centers, capacityEditors, capacityNames,
            resource => ReferenceEquals(inspectedResource, resource) ? InspectorWidth() : null);

        var nodes = new List<Button>();
        if (warehouse is not null)
            nodes.Add(ResourceNode(warehouse, UiLanguage.Text("Entrepôt rattaché", "Attached warehouse"), Symbol.Home));
        foreach (var center in centers)
            nodes.Add(ResourceNode(center, UiLanguage.Text("Poste de charge", "Work centre"), WorkCenterSymbol(center)));
        {
            var connector = Brush(133, 162, 191);
            var rootName = new TextBlock
            {
                Text = SiteName(plant), FontSize = 18, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap, MaxWidth = 260
            };
            updateDiagramNames.Add(plant, value => rootName.Text = value);
            var rootNode = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { SiteIllustration(SiteKind.Plant, 38), rootName }
            };
            var branches = new Grid { Width = nodes.Count * 160, HorizontalAlignment = HorizontalAlignment.Center };
            for (var index = 0; index < nodes.Count; index++)
                branches.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var index = 0; index < nodes.Count; index++)
            {
                var link = new Grid { Height = 18 };
                if (nodes.Count > 1)
                {
                    link.ColumnDefinitions.Add(new ColumnDefinition());
                    link.ColumnDefinitions.Add(new ColumnDefinition());
                    if (index > 0)
                        Put(link, 0, new Border { Height = 2, Background = connector, VerticalAlignment = VerticalAlignment.Top });
                    if (index < nodes.Count - 1)
                        Put(link, 1, new Border { Height = 2, Background = connector, VerticalAlignment = VerticalAlignment.Top });
                }
                var stem = new Border { Width = 2, Background = connector, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumnSpan(stem, Math.Max(1, link.ColumnDefinitions.Count));
                link.Children.Add(stem);
                nodes[index].HorizontalAlignment = HorizontalAlignment.Center;
                Put(branches, index, new StackPanel { Children = { link, nodes[index] } });
            }

            var diagram = new StackPanel
            {
                MinWidth = nodes.Count * 164, Padding = new Thickness(5),
                Children =
                {
                    rootNode,
                    new Border { Width = 2, Height = 16, Background = connector, HorizontalAlignment = HorizontalAlignment.Center,
                        Visibility = nodes.Count == 0 ? Visibility.Collapsed : Visibility.Visible },
                    branches
                }
            };
            var viewport = new ScrollViewer
            {
                Content = diagram, HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var headingIcon = new SymbolIcon(Symbol.Setting) { Foreground = Brush(42, 122, 179) };
            var headingTitle = new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { headingIcon, headingTitle } };
            var close = new Button { Content = new SymbolIcon(Symbol.Cancel), HorizontalAlignment = HorizontalAlignment.Right };
            AutomationProperties.SetName(close, UiLanguage.Text("Fermer la fiche de la ressource", "Close resource record"));
            ToolTipService.SetToolTip(close, UiLanguage.Text("Fermer la fiche", "Close record"));
            var delete = new Button { Content = new SymbolIcon(Symbol.Delete) };
            AutomationProperties.SetName(delete, UiLanguage.Text("Supprimer le poste de charge", "Delete work centre"));
            ToolTipService.SetToolTip(delete, UiLanguage.Text("Supprimer le poste de charge", "Delete work centre"));
            var toolbar = new Grid { ColumnSpacing = 8 };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition());
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Put(toolbar, 0, heading);
            Put(toolbar, 1, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { delete, close } });

            var inspector = new StackPanel { Spacing = 8 };
            var inspectorScroll = new ScrollViewer
            {
                Content = inspector, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            plantInspectorScroll = inspectorScroll;
            var inspectorCard = InspectorCard(new StackPanel { Spacing = 10, Children = { toolbar, inspectorScroll } });
            inspectorCard.HorizontalAlignment = HorizontalAlignment.Left;
            inspectorCard.VerticalAlignment = VerticalAlignment.Top;
            inspectorCard.Visibility = Visibility.Collapsed;
            var layout = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Put(layout, 0, viewport);
            Put(layout, 1, inspectorCard);
            Panel? originalCapacityHost = null;
            int originalCapacityIndex = -1;
            int originalNameIndex = -1;

            void FitDiagram()
            {
                var width = DiagramWidth();
                var sideBySide = inspectedResource is not null && width >= 825;
                inspectorCard.Width = InspectorWidth();
                inspectorScroll.MaxHeight = Math.Clamp(FieldsScroll.ActualHeight - 155, 330, 720);
                Grid.SetColumn(inspectorCard, sideBySide ? 1 : 0);
                Grid.SetRow(inspectorCard, sideBySide ? 0 : 1);
                viewport.Width = sideBySide ? width - inspectorCard.Width - layout.ColumnSpacing : width;
                diagram.MinWidth = Math.Max(nodes.Count * 164, viewport.Width);
            }
            void ResizeDiagram(object sender, SizeChangedEventArgs args) => FitDiagram();
            FitDiagram();
            viewport.Loaded += (_, _) =>
            {
                FieldsScroll.SizeChanged += ResizeDiagram;
                FitDiagram();
            };
            viewport.Unloaded += (_, _) => FieldsScroll.SizeChanged -= ResizeDiagram;
            var add = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7,
                    Children = { new SymbolIcon(Symbol.Add), UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Ajouter un poste de charge", "Add a work centre") } }
            };
            AutomationProperties.SetName(add, UiLanguage.Text("Ajouter un poste de charge", "Add a work centre"));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add } };
            if (centers.Length > 0)
                actions.Children.Add(CreateCapacityCalendarButton(plant, centers));
            if (centers.Length > 0 && document is { } loadDocument && GuidedSupplyNetwork.Id(loadDocument.Root.Element("supplyChain"), "planningHorizon") is int loadHorizon && loadHorizon is > 0 and <= 10_000)
                actions.Children.Add(CreateCapacityLoadButton(loadDocument, plant, null, loadHorizon));
            var map = new Expander
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel { Spacing = 10, Children = { actions, layout } }
            };
            UiLanguage.Attach(map, Expander.HeaderProperty, "Voir le schéma du site", "View site diagram");
            map.IsExpanded = plantDiagramExpanded;
            map.Expanding += (_, _) => plantDiagramExpanded = true;
            map.Collapsed += (_, _) => plantDiagramExpanded = false;
            Fields.Children.Insert(1, InspectorCard(map));

            async Task AddCenter(XElement? source = null)
            {
                if (busy || document is not { } instance || current != plant)
                    return;
                if (source is not null && (source.Name != "workCenter" || source.Parent != workCenters))
                    return;
                var name = UiLanguage.Attach(UiLanguage.Attach(new TextBox(), TextBox.PlaceholderTextProperty, "Ex. Conditionnement", "E.g. Packaging"), TextBox.HeaderProperty, "Nom du poste de charge", "Work centre name");
                var canCopy = source is not null && GuidedNetworkEdits.CanCopyWorkCenterCapacities(instance.Root, source);
                var copyCapacities = new CheckBox
                {
                    Content = UiLanguage.Text("Reprendre les capacités par période", "Copy capacity by period"), IsChecked = canCopy, IsEnabled = canCopy
                };
                var capacityHint = CapacityText(canCopy
                    ? UiLanguage.Text("La copie reprend les capacités déjà appliquées à la copie de travail.", "The copy uses the capacities already applied to the working copy.")
                    : UiLanguage.Text("Le poste source ne contient pas de série de capacités complète et valide pour l’horizon.", "The source work centre has no complete, valid capacity series for the horizon."));
                capacityHint.FontSize = 12;
                if (source is not null)
                {
                    var copyName = UiLanguage.Text($"{SiteName(source)} (copie)", $"{SiteName(source)} (copy)");
                    var suffix = 2;
                    var existing = centers.Select(SiteName).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
                    name.Text = copyName;
                    while (existing.Contains(name.Text))
                        name.Text = $"{copyName} {suffix++}";
                }
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = source is null ? UiLanguage.Text($"Ajouter un poste · {SiteName(plant)}", $"Add a work centre · {SiteName(plant)}") : UiLanguage.Text($"Dupliquer « {SiteName(source)} »", $"Duplicate “{SiteName(source)}”"),
                    Content = source is null ? name : new StackPanel { Spacing = 10, Children = { name, copyCapacities, capacityHint } },
                    PrimaryButtonText = source is null ? UiLanguage.Text("Ajouter", "Add") : UiLanguage.Text("Dupliquer", "Duplicate"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                    DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = source is not null
                };
                name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance || current != plant)
                    return;

                if (source is not null && source.Parent != workCenters)
                    return;
                var added = GuidedNetworkEdits.AddWorkCenter(instance, plant, name.Text,
                    copyCapacities.IsChecked == true ? source : null);
                var reference = (string)added.Attribute("id")!;
                plantCapacityViews.Remove($"center/{reference}");
                plantDiagramResource = (false, reference);
                Changed($"{(source is null ? "Ajout du poste" : "Duplication du poste")} · {SiteName(added)}",
                    duplicatedWorkCenter: source is not null ? Bookmark(added) : null);
                RefreshPlantDiagram();
            }

            removeCenter = async center =>
            {
                if (busy || document is not { } instance || current != plant || center.Name != "workCenter")
                    return;

                var plan = GuidedNetworkEdits.PlanWorkCenterRemoval(instance.Root, plant, center);
                var issue = plan.Problem;
                var operations = plan.Dependents.Count(entry => entry.Name == "workCenterReference");
                var parameters = plan.Dependents.Length - operations;
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = $"Supprimer « {SiteName(center)} » ?",
                    Content = CapacityText(issue ?? UiDataEntryFeedbackCatalog.Format(
                        "Le poste et ses capacités seront retirés de {0}. Opérations retirées des gammes : {1}. Fiches article–poste retirées : {2}. Ctrl+Z restaure le poste et ses affectations.",
                        "The work centre and its capacities will be removed from {0}. Routing operations removed: {1}. Item–work centre records removed: {2}. Press Ctrl+Z to restore them.",
                        SiteName(plant), operations, parameters)),
                    PrimaryButtonText = issue is null ? UiLanguage.Text("Supprimer", "Delete") : "",
                    CloseButtonText = issue is null ? UiLanguage.Text("Annuler", "Cancel") : UiLanguage.Text("Fermer", "Close"), DefaultButton = ContentDialogButton.Close
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance || current != plant)
                    return;
                var updated = GuidedNetworkEdits.PlanWorkCenterRemoval(instance.Root, plant, center);
                if (updated.Problem is not null || !updated.Dependents.SequenceEqual(plan.Dependents))
                    return;

                var name = SiteName(center);
                plantCapacityViews.Remove($"center/{SiteReference(center)}");
                var removedWorkCenter = Bookmark(center);
                foreach (var dependent in updated.Dependents)
                    dependent.Remove();
                center.Remove();
                capacityPlan = null;
                Changed($"Suppression du poste · {name}", removedWorkCenter: removedWorkCenter);
                RefreshPlantDiagram();
            };
            add.Click += async (_, _) => await AddCenter();
            delete.Click += async (_, _) =>
            {
                if (inspectedResource is XElement selectedResource)
                    await removeCenter(selectedResource);
            };
            renameCenter = resource =>
            {
                if (busy || current != plant)
                    return;
                showResource?.Invoke(resource);
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (busy || current != plant || !ReferenceEquals(inspectedResource, resource))
                        return;
                    if (fields.FirstOrDefault(field => field.Target is XAttribute attribute &&
                        attribute.Name == "name" && (attribute.Parent == resource ||
                            IsWithin(field.Input, nameEditors[resource].Input))).Input is TextBox input)
                    {
                        input.Focus(FocusState.Programmatic);
                        input.SelectAll();
                    }
                });
            };
            viewport.ContextFlyout = ResourceMenu(null);
            foreach (var (resource, node) in nodeButtons)
                node.ContextFlyout = ResourceMenu(resource);

            MenuFlyout ResourceMenu(XElement? resource)
            {
                var menu = new MenuFlyout();
                if (resource is not null)
                    AddCommand("Ouvrir la fiche", "Open record", Symbol.Edit, () => showResource?.Invoke(resource));
                AddCommand("Ajouter un poste de charge", "Add a work centre", Symbol.Add, async () => await AddCenter());
                if (resource?.Name == "workCenter")
                {
                    AddCommand("Configurer le poste", "Configure work centre", Symbol.Setting, async () => await EditWorkCenterSettings(plant, resource, viewport.XamlRoot));
                    AddCommand("Renommer", "Rename", Symbol.Edit, () => renameCenter(resource), "F2");
                    AddCommand("Dupliquer", "Duplicate", Symbol.Copy, async () => await AddCenter(resource));
                    AddCommand("Supprimer ce poste", "Delete this work centre", Symbol.Delete, async () => await removeCenter(resource), "Suppr");
                }
                AppendContextHistory(menu);
                return menu;

                void AddCommand(string french, string english, Symbol icon, Action execute, string shortcut = "") =>
                    AddSiteContextCommand(menu, french, english, icon, execute, shortcut);
            }

            WorkCenterBookmark? Bookmark(XElement center) => ElementPath(center) is { } path
                ? new WorkCenterBookmark(path, (string?)plant.Attribute("id"), (string?)center.Attribute("id"),
                    center.ToString(SaveOptions.DisableFormatting))
                : null;

            void RefreshPlantDiagram()
            {
                var offset = FieldsScroll.VerticalOffset;
                Render();
                FieldsScroll.UpdateLayout();
                FieldsScroll.ChangeView(0, offset, null, true);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }

            void ClearInspector()
            {
                if (inspectedResource is not XElement previous)
                    return;

                var (originalNameHost, input, summary) = nameEditors[previous];
                if (previous == warehouse)
                    summary.Visibility = Visibility.Collapsed;
                inspector.Children.Remove(input);
                originalNameHost.Children.Insert(originalNameIndex, input);
                if (originalCapacityHost is not null && capacityEditors.TryGetValue(previous, out var previousEditor))
                {
                    if (previousEditor.Parent is Panel editorHost)
                        editorHost.Children.Remove(previousEditor);
                    originalCapacityHost.Children.Insert(originalCapacityIndex, previousEditor);
                }
                originalCapacityHost = null;
                nodeButtons[previous].ClearValue(Control.BorderBrushProperty);
                nodeButtons[previous].ClearValue(Control.BackgroundProperty);
                inspectedResource = null;
                plantDiagramResource = null;
                inspector.Children.Clear();
                inspectorCard.Visibility = Visibility.Collapsed;
            }

            showResource = resource =>
            {
                if (busy || ReferenceEquals(resource, inspectedResource))
                    return;

                ClearInspector();
                inspectedResource = resource;
                var isWarehouse = ReferenceEquals(resource, warehouse);
                var reference = (string?)resource.Attribute("id");
                plantDiagramResource = isWarehouse ? (true, null) :
                    reference is not null && centers.Count(candidate =>
                        (string?)candidate.Attribute("id") == reference) == 1 ? (false, reference) : null;
                delete.Visibility = isWarehouse ? Visibility.Collapsed : Visibility.Visible;
                headingTitle.Text = isWarehouse ? UiLanguage.Text("Entrepôt rattaché", "Attached warehouse") : UiLanguage.Text("Poste de charge", "Work centre");
                headingIcon.Symbol = isWarehouse ? Symbol.Home : WorkCenterSymbol(resource);
                var node = nodeButtons[resource];
                node.BorderBrush = Brush(61, 106, 172);
                node.Background = Brush(224, 239, 255);
                inspectorCard.Visibility = Visibility.Visible;
                FitDiagram();
                if (!isWarehouse)
                {
                    var settings = SiteSettingsButton(UiLanguage.Text("Configurer le poste de charge", "Configure work centre"));
                    settings.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6,
                        Children = { new SymbolIcon(Symbol.Setting), UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Configurer le poste", "Configure work centre") } };
                    settings.Click += async (_, _) => await EditWorkCenterSettings(plant, resource, settings.XamlRoot);
                    inspector.Children.Add(settings);
                    inspector.Children.Add(CapacityText(UiLanguage.Format("Nom du poste de charge · Réf. {0}", "Work centre name · Ref. {0}", SiteReference(resource))));
                }
                var (originalNameHost, input, summary) = nameEditors[resource];
                summary.Visibility = Visibility.Visible;
                originalNameIndex = originalNameHost.Children.IndexOf(input);
                originalNameHost.Children.Remove(input);
                inspector.Children.Add(input);

                if (capacityEditors.TryGetValue(resource, out var editor) && editor.Parent is Panel originalHost)
                {
                    originalCapacityHost = originalHost;
                    originalCapacityIndex = originalHost.Children.IndexOf(editor);
                    originalHost.Children.Remove(editor);
                    inspector.Children.Add(isWarehouse ? editor : CreateWorkCenterSections(plant, resource, editor, () => OpenArticlePanel(null))!);
                    ((Expander)editor).IsExpanded = true;
                }
                else
                    inspector.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Renseignez l’horizon de planification pour modifier les capacités.", "Set the planning horizon to edit capacity."));
                inspectorScroll.ChangeView(null, 0, null, true);
            };
            close.Click += (_, _) =>
            {
                var previous = inspectedResource;
                ClearInspector();
                FitDiagram();
                if (previous is not null)
                    nodeButtons[previous].Focus(FocusState.Programmatic);
            };
            showCapacityFromRow = resource =>
            {
                if (busy)
                    return;
                map.IsExpanded = true;
                showResource(resource);
                if (capacityEditors.GetValueOrDefault(resource) is Expander editor)
                    editor.IsExpanded = true;
                BringResourceIntoView(resource);
            };

            if (restoredWorkCenter is not null)
                showCapacityFromRow(restoredWorkCenter);
            else if (plantDiagramResource is { } selected)
            {
                var resource = selected.IsWarehouse ? warehouse : FindUniqueCenter(selected.Reference);
                if (resource is not null)
                {
                    map.IsExpanded = true;
                    showResource(resource);
                }
                else
                    plantDiagramResource = null;
            }

            void BringResourceIntoView(XElement resource)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!map.IsLoaded || !ReferenceEquals(inspectedResource, resource))
                        return;

                    var target = Grid.GetRow(inspectorCard) == 1 ? (FrameworkElement)inspectorCard : map;
                    target.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
                    var node = nodeButtons[resource];
                    var left = node.TransformToVisual(diagram).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
                    var available = viewport.ViewportWidth;
                    if (available > 0 && (left < viewport.HorizontalOffset ||
                        left + node.ActualWidth > viewport.HorizontalOffset + available))
                        viewport.ChangeView(Math.Max(0, left + (node.ActualWidth - available) / 2), null, null, true);
                });
            }
            XElement? FindUniqueCenter(string? reference)
            {
                var matches = centers.Where(center => (string?)center.Attribute("id") == reference).Take(2).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }
        }

        void UpdateResourceName(XElement resource, string value)
        {
            UpdateDiagramName(resource, value);
            if (nameEditors.TryGetValue(resource, out var nameEditor))
                nameEditor.Summary.Text = value;
            if (capacityNames.TryGetValue(resource, out var update))
                update(value);
        }

        void UpdateDiagramName(XElement resource, string value)
        {
            if (updateDiagramNames.TryGetValue(resource, out var update))
                update(value);
        }

        Button ResourceNode(XElement resource, string role, Symbol icon)
        {
            var node = new Button();
            nodeButtons.Add(resource, node);
            node.Click += (_, _) => showResource?.Invoke(resource);
            if (resource.Name == "workCenter")
                node.KeyDown += async (_, args) =>
                {
                    if (args.KeyStatus.WasKeyDown || busy)
                        return;
                    if (args.Key == Windows.System.VirtualKey.F2)
                    {
                        args.Handled = true;
                        renameCenter?.Invoke(resource);
                    }
                    else if (args.Key == Windows.System.VirtualKey.Delete && removeCenter is not null)
                    {
                        args.Handled = true;
                        await removeCenter(resource);
                    }
                };
            node.Width = 150;
            var name = new TextBlock
            {
                Text = SiteName(resource), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            node.Margin = new Thickness(0, 0, 8, 6);
            node.Content = new StackPanel
            {
                Spacing = 4, Children =
                {
                    new SymbolIcon(icon) { Foreground = Brush(42, 122, 179) },
                    name,
                    new TextBlock { Text = role, FontSize = 12 }
                }
            };
            updateDiagramNames.Add(resource, value =>
            {
                name.Text = value;
                AutomationProperties.SetName(node, $"Ouvrir {value} · {role}");
            });
            UpdateDiagramName(resource, name.Text);
            return node;
        }
    }

    private static TextBlock SiteNameSummary(XElement record) => new()
    {
        Text = SiteName(record), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static StackPanel CompactSiteName() => new()
    {
        MinWidth = 160, MaxWidth = 280, HorizontalAlignment = HorizontalAlignment.Left
    };

    private static MenuFlyoutItem AddSiteContextCommand(MenuFlyout menu, string french, string english, Symbol icon, Action execute, string shortcut = "") =>
        UiLanguage.Attach(AddContextCommand(menu, french, icon, execute, shortcut), MenuFlyoutItem.TextProperty, french, english);

    private static Button SiteSettingsButton(string label, string? text = null)
    {
        var icon = new SymbolIcon(Symbol.Setting) { Foreground = Brush(42, 122, 179) };
        var button = new Button
        {
            Content = text is null ? icon : new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { icon, new TextBlock { Text = text } }
            },
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        return button;
    }

    private void AddSiteName(XElement record, string label, Panel host, Action<string>? onChange = null, bool showHeader = true, string? englishLabel = null)
    {
        var attribute = record.Attribute("name") ?? new XAttribute("name", "");
        AddInput(label, attribute.Value, value =>
        {
            attribute.Value = value;
            if (attribute.Parent is null)
                record.Add(attribute);
            onChange?.Invoke(SiteName(record));
        }, attribute, null, host: host, showHeader: showHeader, englishLabel: englishLabel);
    }

    private Button ResourceDetailsButton(string label, XElement record, string? englishLabel = null)
    {
        var button = new Button { Content = label };
        if (englishLabel is not null)
            UiLanguage.Attach(button, ContentControl.ContentProperty, label, englishLabel);
        button.Click += (_, _) => { if (!busy) Open(record); };
        return button;
    }

    private static StackPanel SiteSectionTitle(string title, Symbol symbol, string? english = null) => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 8,
        Children =
        {
            new SymbolIcon(symbol) { Foreground = Brush(42, 122, 179) },
            english is null
                ? UiCaptions.Attach(new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, title)
                : UiLanguage.Attach(new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, title, english)
        }
    };

    private static Viewbox SiteIllustration(SiteKind kind, double size) =>
        new() { Width = size, Height = size, Child = NetworkDiagram.Illustration(kind) };

    private static string SiteName(XElement record) =>
        (string?)record.Attribute("name") is { } name && !string.IsNullOrWhiteSpace(name) ? name : UiLanguage.Text("Sans nom", "Unnamed");

    private static string SiteReference(XElement record) => (string?)record.Attribute("id") ?? "—";
    private static string CenterCount(int count, bool english) => english
        ? count == 1 ? "1 work centre" : $"{count} work centres"
        : count == 1 ? "1 poste de charge" : $"{count} postes de charge";
}
