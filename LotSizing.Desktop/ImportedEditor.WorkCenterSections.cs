using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System.Globalization;
using System.Xml.Linq;
using Microsoft.UI.Xaml.Input;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private const string OperationNameTarget = "lotsizing-operation-name";
    private int workCenterSection;
    private int? targetedRouteOperation;

    private static bool RoutingOrderConfirmed(XElement route) =>
        (string?)route.Attribute("operationOrderConfirmed") is "true" or "1" ||
        route.Element("workCenters")?.Elements("workCenterReference").Count() == 1;
    private (int? PlantId, int? RouteId)? expandedRouteGraph;
    private bool reopenFixedCostGrid;
    private int workCenterRoutingIdHighWaterMark;

    private bool plantRoutingPanelExpanded;
    private (int? PlantId, int ArticleId)? inspectedPlantArticle;

    private static IEnumerable<int> ManufacturedArticleIds(XElement plant) =>
        plant.Element("manufacturedItemIds")?.Elements("itemId")
            .Select(node => int.TryParse(node.Value, out var id) ? id : 0).Where(id => id > 0).Distinct() ?? [];

    private FrameworkElement? CreateWorkCenterSections(XElement plant, XElement? center = null, FrameworkElement? capacity = null, Action? openPlantRoutes = null, Action? refreshPlantArticles = null, Action<XElement>? openOperationPost = null)
    {
        if (document is not { } instance || instance.Root.Element("supplyChain") is not { } chain ||
            GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon || horizon is <= 0 or > 10_000)
            return capacity;

        var routes = new StackPanel { Spacing = 8 };
        if (center is null)
        {
            var overview = UiLanguage.Attach(new Expander { Content = routes,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                IsExpanded = plantRoutingPanelExpanded }, Expander.HeaderProperty, "Articles fabriqués et gammes", "Manufactured items and routings");
            overview.Expanding += (_, _) => { plantRoutingPanelExpanded = true; BuildRoutes(); };
            overview.Collapsed += (_, _) => plantRoutingPanelExpanded = false;
            if (overview.IsExpanded)
                BuildRoutes();
            return overview;
        }

        var capacities = new StackPanel { Spacing = 8, Children = { capacity! } };
        capacities.Children.Add(Series(center, "additionalCapacity", UiLanguage.Text("Capacité supplémentaire", "Additional capacity"),
            () => center.Element("capacityConstraint") is not null, UiLanguage.Text("Définis d’abord la capacité régulière.", "Define regular capacity first.")));
        var costs = new StackPanel { Spacing = 8 };
        costs.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Montants par période, dans la monnaie du modèle.", "Amounts per period in the model currency."));
        costs.Children.Add(Series(center, "fixedUsageCost", UiLanguage.Text("Coût fixe d’utilisation", "Fixed usage cost")));
        costs.Children.Add(Series(center, "additionalCapacityCost", UiLanguage.Text("Coût unitaire de capacité supplémentaire", "Unit cost of additional capacity"),
            () => center.Element("additionalCapacity") is not null, UiLanguage.Text("Définis d’abord la capacité supplémentaire.", "Define additional capacity first.")));
        var advanced = new StackPanel { Spacing = 8 };
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var panel = new StackPanel { Spacing = 10, Children = { tabs, capacities, costs, routes, advanced } };
        var sections = new[] { capacities, costs, routes, advanced };
        var buttons = new[] { (French: "Capacités", English: "Capacity"), (French: "Coûts", English: "Costs"), (French: "Gammes", English: "Routings"), (French: "Réglages avancés", English: "Advanced settings") }.Select(label => UiLanguage.Attach(new ToggleButton(), ContentControl.ContentProperty, label.French, label.English)).ToArray();
        for (var index = 0; index < buttons.Length; index++)
        {
            var sectionIndex = index;
            tabs.Children.Add(buttons[index]);
            buttons[index].Click += (_, _) => SelectSection(sectionIndex);
        }
        var reference = UiLanguage.Attach(new HyperlinkButton(), ContentControl.ContentProperty, "Référence et données du modèle", "Model reference and data");
        reference.Click += (_, _) => { if (IsCurrent()) Open(center); };
        panel.Children.Add(reference);
        SelectSection(workCenterSection);
        return panel;

        void SelectSection(int selected)
        {
            workCenterSection = selected;
            for (var index = 0; index < sections.Length; index++)
            {
                buttons[index].IsChecked = index == selected;
                sections[index].Visibility = index == selected ? Visibility.Visible : Visibility.Collapsed;
            }
            if (selected == 2)
                BuildRoutes();
            if (selected == 3)
            {
                advanced.Children.Clear();
                advanced.Children.Add(CreatePreparationPanel(plant, center, chain, horizon, IsCurrent,
                    family => Series(family, "setupTime", UiLanguage.Text($"Temps de réglage · Famille {SiteReference(family)}", $"Setup time · Family {SiteReference(family)}"))));
            }
        }

        bool IsCurrent() => !busy && document == instance && current == plant && (center is null || center.Parent == plant.Element("workCenters")) &&
            GuidedSupplyNetwork.Id(chain, "planningHorizon") == horizon;

        Expander Series(XElement owner, string memberName, string label, Func<bool>? canEdit = null, string dependency = "") =>
            CreatePeriodSeries(instance, horizon, IsCurrent, owner, memberName, label, canEdit, dependency,
                memberName == "fixedUsageCost" ? RestoreFixedCostGrid : null,
                memberName == "fixedUsageCost" && reopenFixedCostGrid);

        void RestoreFixedCostGrid()
        {
            reopenFixedCostGrid = true;
            Render(restoredWorkCenter: center);
            reopenFixedCostGrid = false;
            DiagramHistoryButton.Focus(FocusState.Programmatic);
        }

        void BuildRoutes()
        {
            var plantId = GuidedSupplyNetwork.Id(plant);
            var centerId = GuidedSupplyNetwork.Id(center);
            bool Matches(XElement reference) => plantId.HasValue && centerId.HasValue &&
                GuidedSupplyNetwork.Id(reference, "plantId") == plantId && GuidedSupplyNetwork.Id(reference, "workCenterId") == centerId;
            routes.Children.Clear();
            var items = GuidedSupplyNetwork.Records(chain, "items").Where(item => GuidedSupplyNetwork.Id(item) is > 0)
                .GroupBy(item => GuidedSupplyNetwork.Id(item)!.Value).ToDictionary(group => group.Key, group => SiteName(group.First()));
            var allRoutes = GuidedSupplyNetwork.Records(chain, "productionRoutings").ToArray();
            var centers = GuidedSupplyNetwork.Records(plant, "workCenters").Where(post => GuidedSupplyNetwork.Id(post) is > 0)
                .GroupBy(post => GuidedSupplyNetwork.Id(post)!.Value).Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.Single());
            var routings = allRoutes.Where(route => plantId.HasValue && GuidedSupplyNetwork.Id(route, "plantId") == plantId &&
                (center is null || route.Element("workCenters")?.Elements("workCenterReference").Any(Matches) == true))
                .OrderBy(route => items.GetValueOrDefault(GuidedSupplyNetwork.Id(route, "itemId") ?? 0), StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(route => GuidedSupplyNetwork.Id(route)).ToArray();
            var candidates = GuidedSupplyNetwork.Records(chain, "items")
                .GroupBy(item => GuidedSupplyNetwork.Id(item))
                .Where(group => group.Key is > 0 && group.Count() == 1)
                .Select(group => (Id: group.Key!.Value, Name: SiteName(group.Single())))
                
                .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Id)
                .ToArray();
            var declared = ManufacturedArticleIds(plant).ToHashSet();
            var selectedArticle = inspectedPlantArticle is { } selection && selection.PlantId == plantId &&
                declared.Contains(selection.ArticleId) ? selection.ArticleId : (int?)null;
            if (center is null && selectedArticle.HasValue)
                routings = routings.Where(route => GuidedSupplyNetwork.Id(route, "itemId") == selectedArticle).ToArray();
            var articleGroups = new Dictionary<int, StackPanel>();
            if (center is null)
            {
                var available = candidates.Where(item => !declared.Contains(item.Id)).ToArray();
                var declare = UiLanguage.Attach(new Button { IsEnabled = available.Length > 0 &&
                    plantId is > 0 && GuidedSupplyNetwork.Records(chain, "plants").Count(site => GuidedSupplyNetwork.Id(site) == plantId) == 1 }, ContentControl.ContentProperty, "Déclarer un article fabriqué", "Declare a manufactured item");
                declare.Click += async (_, _) =>
                {
                    var choice = new ComboBox { Header = UiLanguage.Text("Article", "Item"), PlaceholderText = UiLanguage.Text("Choisir un article", "Choose an item"),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        ItemsSource = available.Select(item => UiLanguage.Text($"{item.Name} · Réf. {item.Id}", $"{item.Name} · Ref. {item.Id}")).ToArray() };
                    var dialog = new ContentDialog
                    {
                        XamlRoot = XamlRoot, Title = UiLanguage.Text("Déclarer un article fabriqué", "Declare a manufactured item"), PrimaryButtonText = UiLanguage.Text("Déclarer", "Declare"),
                        CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false,
                        Content = new StackPanel { Spacing = 8, Children = { CapacityText(SiteName(plant)), choice } }
                    };
                    choice.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = choice.SelectedIndex >= 0;
                    if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() || choice.SelectedIndex < 0)
                        return;

                    var article = available[choice.SelectedIndex];
                    var collection = plant.Element("manufacturedItemIds") ?? instance.AddChild(plant,
                        instance.Members(plant).First(member => !member.IsAttribute && member.Name == "manufacturedItemIds"));
                    if (collection.Elements("itemId").Any(element => int.TryParse(element.Value, out var id) && id == article.Id))
                        return;

                    collection.Add(new XElement("itemId", article.Id));
                    Changed($"Déclaration d’article fabriqué · {article.Name}");
                    inspectedPlantArticle = (plantId, article.Id);
                    refreshPlantArticles?.Invoke();
                    BuildRoutes();
                    SetResult(UiDataEntryFeedbackCatalog.Format("{0} déclaré à {1}.", "{0} declared at {1}.", article.Name, SiteName(plant)), InfoBarSeverity.Success);
                    DiagramHistoryButton.Focus(FocusState.Programmatic);
                };
                if (selectedArticle.HasValue)
                {
                    var showAll = new HyperlinkButton { Content = UiLanguage.Text("Tous les articles fabriqués", "All manufactured items") };
                    showAll.Click += (_, _) => { inspectedPlantArticle = null; BuildRoutes(); };
                    routes.Children.Add(showAll);
                }
                routes.Children.Add(declare);
                if (declared.Count == 0)
                    routes.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun article fabriqué déclaré dans cette usine.", "No manufactured items declared for this plant."));

                foreach (var id in declared.Union(routings.Select(route => GuidedSupplyNetwork.Id(route, "itemId") ?? 0))
                    .Where(id => !selectedArticle.HasValue || id == selectedArticle)
                    .OrderBy(id => items.GetValueOrDefault(id), StringComparer.CurrentCultureIgnoreCase).ThenBy(id => id))
                {
                    var name = items.GetValueOrDefault(id, UiLanguage.Text($"Article {id}", $"Item {id}"));
                    var group = new StackPanel { Spacing = 8 };
                    var matching = routings.Count(route => GuidedSupplyNetwork.Id(route, "itemId") == id);
                    var item = GuidedSupplyNetwork.Records(chain, "items").FirstOrDefault(record => GuidedSupplyNetwork.Id(record) == id);
                    if (item is null)
                        group.Children.Add(SiteSectionTitle($"{name} · Réf. {id}", Symbol.Tag, $"{name} · Ref. {id}"));
                    else
                    {
                        group.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children =
                            { BomIllustration(item, 42), new TextBlock { Text = UiLanguage.Text($"{name} · Réf. {id}", $"{name} · Ref. {id}"), FontSize = 17,
                                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } } });
                        var editArticle = new HyperlinkButton { Content = UiLanguage.Text("Ouvrir dans le catalogue des articles", "Open in the item catalogue") };
                        editArticle.Click += (_, _) => { if (IsCurrent()) { selectedProduct = item; OpenSheet(1); } };
                        group.Children.Add(editArticle);
                    }
                    group.Children.Add(CapacityText(matching == 0 ? UiLanguage.Text("Aucune gamme définie", "No routing defined") : UiLanguage.Text($"{matching} gamme(s) de fabrication", $"{matching} manufacturing routing(s)")));
                    if (declared.Contains(id) && candidates.Any(item => item.Id == id))
                    {
                        var add = UiLanguage.Attach(new Button { IsEnabled = centers.Count > 0 }, ContentControl.ContentProperty, "Ajouter une gamme", "Add routing");
                        AutomationProperties.SetName(add, UiLanguage.Text($"Ajouter une gamme · {name}", $"Add routing · {name}"));
                        add.Click += async (_, _) => await AddRoute(id);
                        group.Children.Add(add);
                        var withdraw = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Retirer la déclaration de fabrication", "Remove manufacturing declaration");
                        withdraw.Click += async (_, _) => await WithdrawDeclaration(id, name);
                        group.Children.Add(withdraw);
                    }
                    else
                        group.Children.Add(CapacityText(UiLanguage.Text("Déclarez cet article pour corriger son rattachement à l’usine.", "Declare this item to correct its plant assignment.")));
                    routes.Children.Add(InspectorCard(group));
                    articleGroups.Add(id, group);
                }
            }
            else
            {
                routes.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Gammes utilisant ce poste. Les paramètres de production ci-dessous sont propres au couple article–poste.", "Routings using this work centre. The settings below apply to this item and work centre."));
                var overviewLink = UiLanguage.Attach(new HyperlinkButton(), ContentControl.ContentProperty, "Gérer les gammes sur la fiche usine", "Manage routings in the plant record");
                overviewLink.Click += (_, _) => openPlantRoutes?.Invoke();
                routes.Children.Add(overviewLink);
                if (routings.Length == 0)
                    routes.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucune gamme ne passe par ce poste.", "No routing uses this work centre."));
            }
            foreach (var route in routings)
            {
                var itemId = GuidedSupplyNetwork.Id(route, "itemId") ?? 0;
                var routeId = SiteReference(route);
                var labelFr = $"{items.GetValueOrDefault(itemId, $"Article {itemId}")} · Gamme {routeId}";
                var labelEn = $"{items.GetValueOrDefault(itemId, $"Item {itemId}")} · Routing {routeId}";
                var label = UiLanguage.Text(labelFr, labelEn);
                var content = new StackPanel { Spacing = 8 };
                var card = new Expander { Header = label, Content = content,
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                UiLanguage.Attach(card, Expander.HeaderProperty, labelFr, labelEn);
                UiLanguage.Attach(card, AutomationProperties.NameProperty, labelFr, labelEn);
                var routeKey = (plantId, GuidedSupplyNetwork.Id(route));
                var openAtOperation = center is null && expandedRouteGraph == routeKey ? targetedRouteOperation : null;
                if (center is null)
                {
                    card.IsExpanded = expandedRouteGraph == routeKey;
                    card.Expanding += (_, _) => expandedRouteGraph = routeKey;
                    card.Collapsed += (_, _) =>
                    {
                        if (expandedRouteGraph == routeKey)
                            expandedRouteGraph = null;
                    };
                }
                var remove = new Button { Content = new SymbolIcon(Symbol.Delete) };
                UiLanguage.Attach(remove, AutomationProperties.NameProperty, $"Supprimer {labelFr}", $"Delete {labelEn}");
                ToolTipService.SetToolTip(remove, UiLanguage.Text("Supprimer la gamme", "Delete routing"));
                remove.Click += async (_, _) => await RemoveRoute(route, UiLanguage.Text(labelFr, labelEn));
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(remove, 1);
                row.Children.Add(card);
                if (center is null)
                    row.Children.Add(remove);
                var context = new MenuFlyout();
                if (center is null)
                {
                    AddContextCommand(context, "Modifier les opérations", Symbol.Edit, async () => await AddRoute(itemId, route));
                    AddContextCommand(context, "Supprimer cette gamme", Symbol.Delete, async () => await RemoveRoute(route, UiLanguage.Text(labelFr, labelEn)));
                }
                AppendContextHistory(context);
                row.ContextFlyout = context;
                var assigned = route.Element("workCenters")?.Elements("workCenterReference").ToArray() ?? [];
                var confirmed = RoutingOrderConfirmed(route);
                content.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, confirmed ? "Ordre des opérations" : "Ordre à confirmer",
                    confirmed ? "Operation order" : "Order to confirm"));
                var sequence = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var dragLayer = new Canvas { IsHitTestVisible = false };
                AutomationProperties.SetAccessibilityView(dragLayer, AccessibilityView.Raw);
                var sequenceView = new Grid { Children = { sequence, dragLayer } };
                var dragPreview = new Border
                {
                    Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                    BorderBrush = Brush(22, 103, 184), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 6, 10, 6), Visibility = Visibility.Collapsed
                };
                var dropMarker = new Border { Width = 4, Background = Brush(22, 103, 184),
                    CornerRadius = new CornerRadius(2), Visibility = Visibility.Collapsed };
                dragLayer.Children.Add(dragPreview);
                dragLayer.Children.Add(dropMarker);
                Button? selectedStep = null;
                int? draggedStep = null;
                uint dragPointer = 0;
                var dragGeneration = 0;
                ScrollViewer? sequenceScroll = null;
                Windows.Foundation.Point dragStart = default;
                Windows.Foundation.Point dragOffset = default;
                Func<FrameworkElement>? previewContent = null;
                var stepButtons = new List<Button>();
                var canReorder = center is null && assigned.Length > 1 &&
                    assigned.All(reference => GuidedSupplyNetwork.Id(reference, "plantId") == plantId &&
                        GuidedSupplyNetwork.Id(reference, "workCenterId") is int post && centers.ContainsKey(post)) &&
                    assigned.Select(reference => GuidedSupplyNetwork.Id(reference, "workCenterId")).Distinct().Count() == assigned.Length;
                if (assigned.Length > 0)
                {
                    sequenceScroll = new ScrollViewer
                    {
                        Content = sequenceView,
                        HorizontalScrollMode = ScrollMode.Enabled,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollMode = ScrollMode.Disabled,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
                    };
                    content.Children.Add(sequenceScroll);
                    content.Children.Add(UiLanguage.AttachDynamic(CapacityText(""), TextBlock.TextProperty, () => confirmed
                        ? canReorder ? UiLanguage.Text("Cliquez pour afficher le détail. Faites glisser une carte pour changer son ordre.", "Select to show details. Drag a card to reorder it.")
                            : UiLanguage.Text("Cliquez sur une opération pour afficher son détail.", "Select an operation to show its details.")
                        : center is null
                            ? UiLanguage.Text("Ordre proposé. Vous pouvez déplacer les cartes puis confirmer dans Modifier les opérations.", "Proposed order. Move the cards, then confirm in Edit operations.")
                            : UiLanguage.Text("Ordre proposé. Ouvrez la fiche usine pour le confirmer.", "Proposed order. Open the plant record to confirm it.")));
                }
                for (var index = 0; index < assigned.Length; index++)
                {
                    var operationNumber = (index + 1) * 10;
                    var reference = assigned[index];
                    var postId = GuidedSupplyNetwork.Id(reference, "workCenterId");
                    var local = GuidedSupplyNetwork.Id(assigned[index], "plantId") == plantId;
                    var post = local && postId is int id ? centers.GetValueOrDefault(id) : null;
                    var name = post is not null ? SiteName(post) :
                        $"Poste non valide · usine {GuidedSupplyNetwork.Id(assigned[index], "plantId")}, réf. {postId}";
                    var annotation = reference.Nodes().OfType<XProcessingInstruction>()
                        .FirstOrDefault(instruction => instruction.Target == OperationNameTarget);
                    var customName = annotation is null ? "" : Uri.UnescapeDataString(annotation.Data);
                    var operationName = string.IsNullOrWhiteSpace(customName) ? name : customName;
                    var displayPost = !string.Equals(operationName, name, StringComparison.Ordinal);
                    var step = new Button
                    {
                        Width = 182, MinHeight = 82, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        Padding = new Thickness(11, 8, 11, 8),
                        Content = StepVisual()
                    };
                    FrameworkElement StepVisual() => new StackPanel { Spacing = 5, Children =
                        {
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children =
                            {
                                new SymbolIcon(post is null ? Symbol.Important : WorkCenterSymbol(post)) { Foreground = Brush(42, 122, 179) },
                                UiLanguage.Attach(new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                                    TextBlock.TextProperty, $"Opération {operationNumber}", $"Operation {operationNumber}")
                            } },
                            new TextBlock { Text = operationName, TextWrapping = TextWrapping.Wrap,
                                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                            new TextBlock { Text = name, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                                Visibility = displayPost ? Visibility.Visible : Visibility.Collapsed }
                        } };
                    UiLanguage.Attach(step, AutomationProperties.NameProperty, $"Opération {operationNumber} · {operationName} · Poste {name} · Afficher le détail", $"Operation {operationNumber} · {operationName} · Work centre {name} · Show details");
                    if (index > 0)
                    {
                        var connector = new TextBlock { Text = confirmed ? "→" : "···", FontSize = 22,
                            Foreground = Brush(79, 112, 151), VerticalAlignment = VerticalAlignment.Center };
                        AutomationProperties.SetAccessibilityView(connector, AccessibilityView.Raw);
                        sequence.Children.Add(connector);
                    }
                    sequence.Children.Add(step);
                    if (canReorder)
                    {
                        var position = index;
                        stepButtons.Add(step);
                        step.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, args) =>
                        {
                            var point = args.GetCurrentPoint(sequence);
                            if (!point.Properties.IsLeftButtonPressed || !IsCurrent())
                                return;
                            ClearDragFeedback();
                            draggedStep = position;
                            dragPointer = args.Pointer.PointerId;
                            dragGeneration++;
                            dragStart = point.Position;
                            var sourceOrigin = step.TransformToVisual(sequence).TransformPoint(default);
                            dragOffset = new Windows.Foundation.Point(dragStart.X - sourceOrigin.X, dragStart.Y - sourceOrigin.Y);
                            previewContent = StepVisual;
                        }), true);
                        var stepMenu = new MenuFlyout();
                        AddSiteContextCommand(stepMenu, "Déplacer à gauche", "Move left", Symbol.Back, () => MoveStep(position, position - 1))
                            .IsEnabled = position > 0;
                        AddSiteContextCommand(stepMenu, "Déplacer à droite", "Move right", Symbol.Forward, () => MoveStep(position, position + 1))
                            .IsEnabled = position + 1 < assigned.Length;
                        AppendContextHistory(stepMenu);
                        step.ContextFlyout = stepMenu;
                    }
                    if (post is null)
                    {
                        var warning = CapacityText($"{(index + 1) * 10} · {name}");
                        content.Children.Add(warning);
                        LinkStep(warning);
                        if (openAtOperation == index)
                            Target(warning);
                        continue;
                    }

                    var operationTitle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                        { new SymbolIcon(WorkCenterSymbol(post)) { Foreground = Brush(42, 122, 179) },
                          CapacityText($"{(index + 1) * 10} · {operationName}") } };
                    var operation = new StackPanel { Spacing = 6, Children = { operationTitle } };
                    if (displayPost)
                        operation.Children.Add(CapacityText(UiLanguage.Text($"Poste de charge · {name}", $"Work centre · {name}")));
                    if (center is null)
                    {
                        var rename = UiLanguage.Attach(new HyperlinkButton(), ContentControl.ContentProperty, "Renommer l’opération", "Rename operation");
                        rename.Click += async (_, _) => await RenameOperation();
                        operation.Children.Add(rename);
                    }
                    if (openOperationPost is not null)
                    {
                        var link = UiLanguage.Attach(new HyperlinkButton(), ContentControl.ContentProperty, "Ouvrir le poste de charge", "Open work centre");
                        UiLanguage.Attach(link, AutomationProperties.NameProperty, $"Ouvrir le poste de charge · {name}", $"Open work centre · {name}");
                        link.Click += (_, _) => openOperationPost(post);
                        operation.Children.Add(link);
                    }
                    Expander? parametersPanel = null;
                    if (center is null && postId is int operationPost)
                    {
                        var operationIndex = index;
                        var details = new StackPanel { Spacing = 6 };
                        var disclosure = UiLanguage.Attach(new Expander { Content = details,
                            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }, Expander.HeaderProperty, "Paramètres de production", "Production settings");
                        bool? lastUnbounded = null;
                        disclosure.Expanding += (_, _) =>
                        {
                            var unbounded = EntirelyUnbounded(post);
                            if (lastUnbounded == unbounded)
                                return;
                            lastUnbounded = unbounded;
                            details.Children.Clear();
                            var records = Characteristics(itemId, operationPost).Take(2).ToArray();
                            if (records is [var record])
                            {
                                AddProductionParameters(details, record, unbounded);
                                return;
                            }
                            if (records.Length > 0)
                            {
                                details.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Plusieurs paramètres correspondent à cet article et à ce poste.", "More than one set of settings matches this item and work centre."));
                                return;
                            }

                            details.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun paramètre de production défini pour cet article sur ce poste.", "No production settings for this item at this work centre."));
                            var create = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Créer les paramètres de production", "Create production settings");
                            AutomationProperties.SetName(create, UiLanguage.Text($"Créer les paramètres de production · {name}", $"Create production settings · {name}"));
                            create.Click += (_, _) =>
                            {
                                if (!IsCurrent() || route.Parent != chain.Element("productionRoutings") ||
                                    reference.Parent != route.Element("workCenters") || post.Parent != plant.Element("workCenters") ||
                                    !ManufacturedArticleIds(plant).Contains(itemId) || !candidates.Any(item => item.Id == itemId) ||
                                    Characteristics(itemId, operationPost).Any())
                                    return;
                                CreateProductionCharacteristic(itemId, operationPost);
                                Changed(UiLanguage.Text($"Création des paramètres de production · {label} · {name}", $"Create production settings · {label} · {name}"));
                                expandedRouteGraph = routeKey;
                                targetedRouteOperation = operationIndex;
                                refreshPlantArticles?.Invoke();
                                BuildRoutes();
                                SetResult(UiLanguage.Text("Paramètres créés. La consommation unitaire est initialisée à 1 par période.", "Settings created. Initial unit usage is 1 per period."), InfoBarSeverity.Success);
                                DiagramHistoryButton.Focus(FocusState.Programmatic);
                            };
                            details.Children.Add(create);
                        };
                        parametersPanel = disclosure;
                        operation.Children.Add(disclosure);
                    }
                    var operationCard = InspectorCard(operation);
                    content.Children.Add(operationCard);
                    LinkStep(operationCard, parametersPanel);
                    if (openAtOperation == index)
                    {
                        if (parametersPanel is not null)
                            parametersPanel.IsExpanded = true;
                        Target(operationCard);
                    }

                    async Task RenameOperation()
                    {
                        if (!IsCurrent())
                            return;

                        var input = new TextBox { Header = UiLanguage.Text("Nom de l’opération", "Operation name"), Text = customName, MaxLength = 100,
                            PlaceholderText = name };
                        var dialog = new ContentDialog
                        {
                            XamlRoot = XamlRoot, Title = UiLanguage.Text("Renommer l’opération", "Rename operation"), PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                            Content = new StackPanel { Spacing = 8, Children =
                                { CapacityText(UiLanguage.Text($"Poste de charge · {name}", $"Work centre · {name}")), input,
                                  UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Laissez vide pour reprendre le nom du poste.", "Leave blank to use the work centre name.") } }
                        };
                        if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                            route.Parent != chain.Element("productionRoutings") || reference.Parent != route.Element("workCenters"))
                            return;

                        var updated = input.Text.Trim();
                        if (updated == customName)
                            return;
                        annotation?.Remove();
                        if (updated.Length > 0)
                            reference.AddFirst(new XProcessingInstruction(OperationNameTarget, Uri.EscapeDataString(updated)));
                        RefreshGraph(UiLanguage.Text($"Nom de l’opération · {label}", $"Operation name · {label}"), UiLanguage.Text("Nom de l’opération mis à jour.", "Operation name updated."));
                    }

                    void LinkStep(FrameworkElement detail, Expander? parameters = null)
                    {
                        step.Click += (_, _) =>
                        {
                            selectedStep?.ClearValue(Control.BorderBrushProperty);
                            selectedStep?.ClearValue(Control.BackgroundProperty);
                            selectedStep = step;
                            step.BorderBrush = Brush(61, 106, 172);
                            step.Background = Brush(224, 239, 255);
                            if (parameters is not null)
                                parameters.IsExpanded = true;
                            detail.StartBringIntoView(new BringIntoViewOptions
                                { AnimationDesired = false, VerticalAlignmentRatio = 0 });
                        };
                    }
                }
                void Target(FrameworkElement target)
                {
                    targetedRouteOperation = null;
                    target.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() =>
                    {
                        if (target.IsLoaded && IsCurrent())
                            target.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
                    });
                }

                if (canReorder)
                {
                    sequence.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, args) =>
                    {
                        if (draggedStep is not int from || args.Pointer.PointerId != dragPointer)
                            return;
                        var point = args.GetCurrentPoint(sequence);
                        if (!point.Properties.IsLeftButtonPressed || Math.Abs(point.Position.X - dragStart.X) < 8)
                        {
                            ClearDragFeedback();
                            return;
                        }
                        ShowDragFeedback(from, point.Position);
                    }), true);
                    sequence.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, args) =>
                    {
                        if (draggedStep is not int from || args.Pointer.PointerId != dragPointer)
                            return;
                        ClearDragFeedback();
                        draggedStep = null;
                        var point = args.GetCurrentPoint(sequence).Position;
                        if (Math.Abs(point.X - dragStart.X) >= 8 && DropTarget(point, from) is int target)
                        {
                            args.Handled = true;
                            DispatcherQueue.TryEnqueue(() => MoveStep(from, target));
                        }
                    }), true);
                    sequence.AddHandler(UIElement.PointerCanceledEvent,
                        new PointerEventHandler((_, args) => CancelDrag(args.Pointer.PointerId)), true);
                    sequence.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, args) =>
                    {
                        var pointerId = args.Pointer.PointerId;
                        var generation = dragGeneration;
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            if (dragGeneration == generation)
                                CancelDrag(pointerId);
                        });
                    }), true);
                }

                void CancelDrag(uint pointerId)
                {
                    if (!draggedStep.HasValue || dragPointer != pointerId)
                        return;
                    ClearDragFeedback();
                    draggedStep = null;
                }

                int? DropTarget(Windows.Foundation.Point point, int from)
                {
                    if (sequenceScroll is { ViewportWidth: > 0 } scroll &&
                        (point.X < scroll.HorizontalOffset || point.X >= scroll.HorizontalOffset + scroll.ViewportWidth))
                        return null;
                    for (var index = 0; index < stepButtons.Count; index++)
                    {
                        var candidate = stepButtons[index];
                        var origin = candidate.TransformToVisual(sequence).TransformPoint(default);
                        if (index != from && point.X >= origin.X && point.X <= origin.X + candidate.ActualWidth &&
                            point.Y >= origin.Y && point.Y <= origin.Y + candidate.ActualHeight)
                            return index;
                    }
                    return null;
                }

                void ShowDragFeedback(int from, Windows.Foundation.Point pointer)
                {
                    var source = stepButtons[from];
                    if (dragPreview.Visibility != Visibility.Visible)
                    {
                        dragPreview.Child = previewContent?.Invoke();
                        dragPreview.Width = source.ActualWidth;
                        dragPreview.Height = source.ActualHeight;
                        dragPreview.Visibility = Visibility.Visible;
                        source.Opacity = 0.35;
                    }

                    Canvas.SetLeft(dragPreview, pointer.X - dragOffset.X);
                    Canvas.SetTop(dragPreview, pointer.Y - dragOffset.Y - 5);

                    if (DropTarget(pointer, from) is not int target)
                    {
                        dropMarker.Visibility = Visibility.Collapsed;
                        return;
                    }
                    var destination = stepButtons[target];
                    var origin = destination.TransformToVisual(sequence).TransformPoint(default);
                    var edge = origin.X + (from < target ? destination.ActualWidth + 3 : -7);
                    Canvas.SetLeft(dropMarker, Math.Clamp(edge, 1, Math.Max(1, dragLayer.ActualWidth - dropMarker.Width - 1)));
                    Canvas.SetTop(dropMarker, origin.Y);
                    dropMarker.Height = destination.ActualHeight;
                    dropMarker.Visibility = Visibility.Visible;
                }

                void ClearDragFeedback()
                {
                    if (draggedStep is int source)
                        stepButtons[source].ClearValue(UIElement.OpacityProperty);
                    dragPreview.Visibility = Visibility.Collapsed;
                    dragPreview.Child = null;
                    dropMarker.Visibility = Visibility.Collapsed;
                }

                void MoveStep(int from, int to)
                {
                    if (!IsCurrent() || from == to || to < 0 || to >= assigned.Length ||
                        route.Parent != chain.Element("productionRoutings") || route.Element("workCenters") is not { } operations ||
                        !operations.Elements("workCenterReference").SequenceEqual(assigned))
                        return;

                    var moved = assigned[from];
                    var target = assigned[to];
                    moved.Remove();
                    if (from < to)
                        target.AddAfterSelf(moved);
                    else
                        target.AddBeforeSelf(moved);
                    RefreshGraph(UiLanguage.Text($"Ordre des opérations · {label}", $"Operation order · {label}"), UiLanguage.Text("Ordre mis à jour. Les opérations ont été renumérotées.", "Order updated. Operations have been renumbered."));
                }

                void RefreshGraph(string historyLabel, string result)
                {
                    Changed(historyLabel);
                    expandedRouteGraph = routeKey;
                    BuildRoutes();
                    SetResult(result, InfoBarSeverity.Success);
                    DiagramHistoryButton.Focus(FocusState.Programmatic);
                }

                if (center is null)
                {
                    var edit = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Modifier les opérations", "Edit operations");
                    edit.Click += async (_, _) => await AddRoute(itemId, route);
                    content.Children.Add(edit);
                }
                var leadBefore = GuidedSupplyNetwork.Id(route, "leadTime") ?? 0;
                var lead = UiLanguage.Attach(new TextBox { MinWidth = 198, Text = leadBefore.ToString() },
                    TextBox.HeaderProperty, "Délai de fabrication (périodes)", "Manufacturing lead time (periods)");
                NumericInput.Filter(lead, NumericInput.NumberKind.Integer);
                var commit = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Bottom, IsEnabled = false },
                    ContentControl.ContentProperty, "Appliquer le délai", "Apply lead time");
                if (center is null)
                    content.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { lead, commit } });
                else
                    content.Children.Add(CapacityText(UiLanguage.Text($"Délai de fabrication : {leadBefore} période(s).", $"Manufacturing lead time: {leadBefore} period(s).")));
                lead.TextChanged += (_, _) => commit.IsEnabled = int.TryParse(lead.Text, out var number) && number >= 0 && number != leadBefore;
                commit.Click += (_, _) =>
                {
                    if (!IsCurrent() || route.Document != instance.Root.Document || !int.TryParse(lead.Text, out var number) || number < 0)
                        return;
                    route.SetAttributeValue("leadTime", number);
                    leadBefore = number;
                    commit.IsEnabled = false;
                    Changed(UiLanguage.Text($"Délai · Gamme {routeId}", $"Lead time · Routing {routeId}"));
                    DiagramHistoryButton.Focus(FocusState.Programmatic);
                };
                var parameters = Characteristics(itemId).Take(2).ToArray();
                if (center is null)
                {
                    articleGroups[itemId].Children.Add(row);
                    if (openAtOperation == -1)
                        Target(card);
                    continue;
                }
                if (parameters.Length == 1)
                {
                    var record = parameters[0];
                    content.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Paramètres communs aux gammes qui utilisent ce couple article–poste.", "Settings shared by routings using this item and work centre."));
                    AddProductionParameters(content, record, EntirelyUnbounded(center!));
                }
                else
                    content.Children.Add(CapacityText(parameters.Length == 0
                        ? UiLanguage.Text("Aucun paramètre de production n’est défini pour cet article sur le poste.", "No production settings for this item at this work centre.")
                        : UiLanguage.Text("Plusieurs paramètres correspondent à cet article. Vérifie la cohérence des données.", "More than one set of settings matches this item. Check the data.")));
                routes.Children.Add(row);
            }

            async Task WithdrawDeclaration(int id, string name)
            {
                if (!IsCurrent() || plant.Element("manufacturedItemIds") is not { } declarations)
                    return;

                XElement[] ActiveRoutes() => GuidedSupplyNetwork.Records(chain, "productionRoutings")
                    .Where(route => GuidedSupplyNetwork.Id(route, "plantId") == plantId &&
                        GuidedSupplyNetwork.Id(route, "itemId") == id).ToArray();
                var active = ActiveRoutes();
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = UiDataEntryFeedbackCatalog.Format("Retirer la déclaration de {0} ?", "Remove the declaration for {0}?", name),
                    Content = CapacityText(active.Length == 0
                        ? UiDataEntryFeedbackCatalog.Format("La déclaration sera retirée de {0}. L’article restera dans le catalogue. Ctrl+Z annule ce retrait.",
                            "The declaration will be removed from {0}. The item stays in the catalogue. Press Ctrl+Z to undo.", SiteName(plant))
                        : UiDataEntryFeedbackCatalog.Format("Des gammes de cette usine utilisent encore cet article : {0}. Supprimez ces gammes avant de retirer la déclaration.",
                            "These routings still use this item: {0}. Delete those routings before removing the declaration.", string.Join(", ", active.Select(SiteReference)))),
                    PrimaryButtonText = active.Length == 0 ? UiLanguage.Text("Retirer la déclaration", "Remove declaration") : "",
                    CloseButtonText = active.Length == 0 ? UiLanguage.Text("Annuler", "Cancel") : UiLanguage.Text("Fermer", "Close"),
                    DefaultButton = ContentDialogButton.Close
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                    declarations.Parent != plant || ActiveRoutes().Length != 0)
                    return;

                var matching = declarations.Elements("itemId").Where(element => int.TryParse(element.Value, out var value) && value == id).ToArray();
                if (matching.Length == 0)
                    return;
                foreach (var element in matching)
                    element.Remove();
                Changed($"Retrait de la déclaration · {name}");
                inspectedPlantArticle = null;
                refreshPlantArticles?.Invoke();
                BuildRoutes();
                SetResult(UiDataEntryFeedbackCatalog.Format("Déclaration retirée de {0}. {1} reste dans le catalogue.", "Declaration removed from {0}. {1} remains in the catalogue.", SiteName(plant), name), InfoBarSeverity.Success);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }

            IEnumerable<XElement> Characteristics(int itemId, int? postId = null) =>
                GuidedSupplyNetwork.Records(chain, "productionCharacteristics").Where(record =>
                    GuidedSupplyNetwork.Id(record, "itemId") == itemId && record.Element("workCenter") is { } reference &&
                    GuidedSupplyNetwork.Id(reference, "plantId") == plantId &&
                    GuidedSupplyNetwork.Id(reference, "workCenterId") == (postId ?? centerId));

            bool EntirelyUnbounded(XElement post)
            {
                var constraints = post.Elements("capacityConstraint").Take(2).ToArray();
                return constraints.Length == 0 || (constraints is [var constraint] &&
                    constraint.Elements("values").Count() == horizon &&
                    constraint.Elements("values").All(cell => !cell.HasElements && cell.Value.Trim() == "INF"));
            }

            void AddProductionParameters(StackPanel panel, XElement record, bool unbounded)
            {
                if (unbounded)
                    panel.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Poste sans plafond sur tout l’horizon.", "Unlimited work centre capacity throughout the horizon."));
                else
                    panel.Children.Add(Series(record, "unitCapacityConsumption", UiLanguage.Text("Consommation unitaire de capacité", "Unit capacity usage")));
                panel.Children.Add(Series(record, "setupTime", UiLanguage.Text("Temps de réglage", "Setup time")));
                panel.Children.Add(Series(record, "fixedSetupCost", UiLanguage.Text("Coût fixe de réglage", "Fixed setup cost")));
                panel.Children.Add(Series(record, "unitUsageCost", UiLanguage.Text("Coût unitaire d’utilisation", "Unit usage cost")));
                panel.Children.Add(Series(record, "startUpTime", UiLanguage.Text("Temps de démarrage", "Start-up time")));
                panel.Children.Add(Series(record, "startUpCost", UiLanguage.Text("Coût de démarrage", "Start-up cost")));
            }

            async Task AddRoute(int itemId, XElement? existing = null)
            {
                if (!IsCurrent() || center is not null || !declared.Contains(itemId) || centers.Count == 0 ||
                    !items.TryGetValue(itemId, out var articleName))
                    return;

                var previous = existing?.Element("workCenters");
                var previousIds = previous?.Elements("workCenterReference")
                    .Select(reference => GuidedSupplyNetwork.Id(reference, "plantId") == plantId
                        ? GuidedSupplyNetwork.Id(reference, "workCenterId") ?? 0 : 0).ToArray() ?? [];
                var selectedPosts = previousIds.ToList();
                var posts = new StackPanel { Spacing = 4 };
                var options = UiLanguage.Attach(new ComboBox { PlaceholderText = UiLanguage.Text("Choisir un poste", "Choose a work centre"),
                    HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Poste de charge", "Work centre");
                var append = UiLanguage.Attach(new Button { IsEnabled = false }, ContentControl.ContentProperty, "Ajouter une opération", "Add operation");
                var remaining = Array.Empty<int>();
                var orderHelp = existing is not null && !RoutingOrderConfirmed(existing)
                    ? UiLanguage.Text("Ordre proposé, à confirmer. Vérifiez ou modifiez la séquence avant de l’appliquer.", "Proposed order. Review or edit the sequence before applying it.")
                    : UiLanguage.Text("Ajoutez les postes dans l’ordre de fabrication. Les flèches permettent de les déplacer.", "Add the work centres in manufacturing order. Use the arrows to move them.");
                var status = CapacityText("");
                var delay = UiLanguage.Attach(new TextBox { Text = (GuidedSupplyNetwork.Id(existing, "leadTime") ?? 0).ToString() }, TextBox.HeaderProperty, "Délai de fabrication (périodes)", "Manufacturing lead time (periods)");
                NumericInput.Filter(delay, NumericInput.NumberKind.Integer);
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = existing is null ? UiLanguage.Text("Ajouter une gamme", "Add routing") : UiLanguage.Text("Modifier la gamme", "Edit routing"),
                    PrimaryButtonText = existing is null ? UiLanguage.Text("Ajouter", "Add") : UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                    Content = new StackPanel { Spacing = 12, Children =
                        { CapacityText($"{SiteName(plant)} · {articleName}"), delay, CapacityText(orderHelp), options, append,
                          new ScrollViewer { Content = posts, MaxHeight = 165 }, status,
                          UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Pour un nouveau couple article–poste, la consommation unitaire est initialisée à 1 par période.", "For a new item and work centre pair, initial unit usage is 1 per period.") } },
                    IsPrimaryButtonEnabled = false
                };
                options.SelectionChanged += (_, _) => append.IsEnabled = options.SelectedIndex >= 0;
                append.Click += (_, _) =>
                {
                    if (options.SelectedIndex < 0)
                        return;
                    selectedPosts.Add(remaining[options.SelectedIndex]);
                    RefreshOperations();
                };
                delay.TextChanged += (_, _) => UpdateCommit();
                RefreshOperations();
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                    !int.TryParse(delay.Text, out var leadTime) || leadTime < 0)
                    return;

                var selected = selectedPosts.ToArray();
                if (selected.Length == 0 || GetProblem() is not null || (existing is not null && existing.Parent != chain.Element("productionRoutings")))
                    return;

                var maxId = GuidedSupplyNetwork.Records(chain, "productionRoutings").Select(route => GuidedSupplyNetwork.Id(route) ?? 0)
                    .Append(workCenterRoutingIdHighWaterMark).Max();
                if (existing is null && maxId == int.MaxValue)
                {
                    SetResult(UiLanguage.Text("Impossible d’attribuer une nouvelle référence de gamme.", "Could not assign a new routing reference."), InfoBarSeverity.Warning);
                    return;
                }

                var id = GuidedSupplyNetwork.Id(existing) ?? maxId + 1;
                foreach (var post in selected.Where(post => !Characteristics(itemId, post).Any()))
                    CreateProductionCharacteristic(itemId, post);

                if (existing is null)
                {
                    Collection("productionRoutings").Add(new XElement("productionRouting", new XAttribute("id", id),
                        new XAttribute("itemId", itemId), new XAttribute("plantId", plantId!.Value), new XAttribute("leadTime", leadTime),
                        new XAttribute("operationOrderConfirmed", true),
                        new XElement("workCenters", selected.Select(post => Reference("workCenterReference", post)))));
                    workCenterRoutingIdHighWaterMark = id;
                    FinishEdit($"Ajout de gamme · {articleName}", UiLanguage.Text($"Gamme {id} ajoutée pour {articleName}.", $"Routing {id} added for {articleName}."));
                }
                else
                {
                    existing.SetAttributeValue("leadTime", leadTime);
                    existing.SetAttributeValue("operationOrderConfirmed", true);
                    if (previous is null)
                    {
                        var member = instance.Members(existing).First(entry => !entry.IsAttribute && entry.Name == "workCenters");
                        previous = instance.AddChild(existing, member);
                    }
                    var references = previous.Elements("workCenterReference").ToArray();
                    var ordered = selected.Select(post =>
                        references.FirstOrDefault(reference => GuidedSupplyNetwork.Id(reference, "plantId") == plantId &&
                            GuidedSupplyNetwork.Id(reference, "workCenterId") == post) is { } retained
                            ? new XElement(retained) : Reference("workCenterReference", post)).ToArray();
                    foreach (var reference in references)
                        reference.Remove();
                    previous.Add(ordered);
                    FinishEdit($"Modification de gamme · {articleName}", UiLanguage.Text($"Gamme {id} mise à jour pour {articleName}.", $"Routing {id} updated for {articleName}."));
                }

                void RefreshOperations()
                {
                    remaining = centers.Keys.Where(id => !selectedPosts.Contains(id)).ToArray();
                    options.Items.Clear();
                    foreach (var id in remaining)
                        AddReferenceOption(options, SiteName(centers[id]), new SymbolIcon(WorkCenterSymbol(centers[id])));
                    options.SelectedIndex = -1;
                    append.IsEnabled = false;
                    posts.Children.Clear();
                    for (var index = 0; index < selectedPosts.Count; index++)
                    {
                        var position = index;
                        var id = selectedPosts[index];
                        var name = centers.TryGetValue(id, out var post) ? SiteName(post) : UiLanguage.Text($"Poste inconnu · Réf. {id}", $"Unknown work centre · Ref. {id}");
                        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                        row.Children.Add(MoveButton("↑", UiLanguage.Text($"Monter {name}", $"Move {name} up"), index > 0, () => Move(-1)));
                        row.Children.Add(MoveButton("↓", UiLanguage.Text($"Descendre {name}", $"Move {name} down"), index + 1 < selectedPosts.Count, () => Move(1)));
                        row.Children.Add(MoveButton("−", $"Retirer {name}", true, () =>
                        {
                            selectedPosts.RemoveAt(position);
                            RefreshOperations();
                        }));
                        row.Children.Add(new TextBlock { Text = $"{(index + 1) * 10} · {name}", VerticalAlignment = VerticalAlignment.Center });
                        posts.Children.Add(row);

                        void Move(int offset)
                        {
                            var destination = position + offset;
                            (selectedPosts[position], selectedPosts[destination]) = (selectedPosts[destination], selectedPosts[position]);
                            RefreshOperations();
                        }
                    }
                    UpdateCommit();
                }

                static Button MoveButton(string icon, string name, bool enabled, Action action)
                {
                    var button = new Button { Content = new TextBlock { Text = icon }, IsEnabled = enabled };
                    AutomationProperties.SetName(button, name);
                    ToolTipService.SetToolTip(button, name);
                    button.Click += (_, _) => action();
                    return button;
                }

                string? GetProblem()
                {
                    if (selectedPosts.Any(post => !centers.ContainsKey(post)) || selectedPosts.Count != selectedPosts.Distinct().Count())
                        return UiLanguage.Text("Vérifiez les références des postes de charge.", "Check the work centre references.");
                    if (selectedPosts.Any(post => Characteristics(itemId, post).Skip(1).Any()))
                        return UiLanguage.Text("Plusieurs paramètres de production existent pour un poste sélectionné. Corrigez ces doublons.", "A selected work centre has duplicate production settings. Correct the duplicates.");
                    return existing is null ? null : RemovalProblem(existing, selectedPosts.ToArray());
                }

                void UpdateCommit()
                {
                    var problem = GetProblem();
                    status.Text = problem ?? "";
                    dialog.IsPrimaryButtonEnabled = problem is null && selectedPosts.Count > 0 &&
                        int.TryParse(delay.Text, out var value) && value >= 0 &&
                        (existing is null || !RoutingOrderConfirmed(existing) || value != (GuidedSupplyNetwork.Id(existing, "leadTime") ?? 0) ||
                            !previousIds.SequenceEqual(selectedPosts));
                }
            }

            XElement Reference(string name, int post) => new(name, new XAttribute("plantId", plantId!.Value),
                new XAttribute("workCenterId", post));

            void CreateProductionCharacteristic(int articleId, int postId)
            {
                Collection("productionCharacteristics").Add(new XElement("productionCharacteristic",
                    new XAttribute("itemId", articleId), Reference("workCenter", postId),
                    new XElement("unitCapacityConsumption", Enumerable.Range(0, horizon)
                        .Select(_ => new XElement("values", 1)))));
            }

            XElement Collection(string name) => chain.Element(name) ?? instance.AddChild(chain,
                instance.Members(chain).First(member => !member.IsAttribute && member.Name == name));

            async Task RemoveRoute(XElement route, string label)
            {
                if (!IsCurrent() || route.Parent != chain.Element("productionRoutings"))
                    return;

                var blocked = RemovalProblem(route);
                var postNames = route.Element("workCenters")?.Elements("workCenterReference")
                    .Select(reference => GuidedSupplyNetwork.Id(reference, "workCenterId") is int id && centers.TryGetValue(id, out var post)
                        ? SiteName(post) : $"Réf. {GuidedSupplyNetwork.Id(reference, "workCenterId")}").ToArray() ?? [];
                var scope = $"Postes concernés à {SiteName(plant)} : {string.Join(", ", postNames)}.";
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = blocked is null ? UiLanguage.Text("Supprimer la gamme ?", "Delete the routing?") : UiLanguage.Text("Suppression indisponible", "Deletion unavailable"),
                    Content = new StackPanel { Spacing = 8, Children = { CapacityText(label),
                        CapacityText(blocked ?? $"{scope} Vous pouvez annuler cette action avec Ctrl+Z.") } },
                    PrimaryButtonText = blocked is null ? UiLanguage.Text("Supprimer", "Delete") : "",
                    CloseButtonText = blocked is null ? UiLanguage.Text("Annuler", "Cancel") : UiLanguage.Text("Fermer", "Close"), DefaultButton = ContentDialogButton.Close
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() ||
                    route.Parent != chain.Element("productionRoutings") || RemovalProblem(route) is not null)
                    return;

                workCenterRoutingIdHighWaterMark = Math.Max(workCenterRoutingIdHighWaterMark, GuidedSupplyNetwork.Id(route) ?? 0);
                route.Remove();
                FinishEdit(UiLanguage.Text($"Suppression de gamme · {label}", $"Delete routing · {label}"), UiLanguage.Text($"{label} supprimée.", $"{label} deleted."));
            }

            string? RemovalProblem(XElement route, int[]? retained = null)
            {
                var itemId = GuidedSupplyNetwork.Id(route, "itemId");
                var affected = route.Element("workCenters")?.Elements("workCenterReference").Select(Key).ToHashSet() ?? [];
                if (retained is not null)
                    affected.ExceptWith(retained.Select(post => (plantId, (int?)post)));
                var alternatives = GuidedSupplyNetwork.Records(chain, "productionRoutings")
                    .Where(other => other != route && GuidedSupplyNetwork.Id(other, "itemId") == itemId)
                    .SelectMany(other => other.Element("workCenters")?.Elements("workCenterReference") ?? [])
                    .Select(Key).ToHashSet();
                var dependent = GuidedSupplyNetwork.Records(chain, "productionSetupFamilies").FirstOrDefault(family =>
                    family.Element("workCenter") is { } reference && affected.Contains(Key(reference)) &&
                    !alternatives.Contains(Key(reference)) &&
                    family.Element("memberItemIds")?.Elements("itemId").Any(item =>
                        int.TryParse(item.Value, out var id) && id == itemId) == true);
                return dependent is null ? null :
                    UiDataEntryFeedbackCatalog.Format("La famille de réglage {0} exige une gamme pour cet article sur un des postes concernés. Ajoutez une gamme de remplacement avant de supprimer celle-ci.", "Setup family {0} requires a routing for this item on one of the affected work centres. Add a replacement routing before deleting this one.", SiteReference(dependent));
            }

            static (int?, int?) Key(XElement reference) =>
                (GuidedSupplyNetwork.Id(reference, "plantId"), GuidedSupplyNetwork.Id(reference, "workCenterId"));

            void FinishEdit(string historyLabel, string result)
            {
                capacityPlan = null;
                Changed(historyLabel);
                var offset = FieldsScroll.VerticalOffset;
                Render();
                FieldsScroll.UpdateLayout();
                FieldsScroll.ChangeView(null, offset, null, true);
                SetResult(result, InfoBarSeverity.Success);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }
        }
    }
}
