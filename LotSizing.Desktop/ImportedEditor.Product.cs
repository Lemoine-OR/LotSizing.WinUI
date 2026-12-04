using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using LotSizing.Validation;
using LotSizingDataModel.Core.Analysis;
using LotSizingDataModel.Core.LogicalModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    internal event EventHandler<BomWorkbook>? BomExportRequested;

    private XElement? selectedProduct;
    private int productBomView;
    private readonly Dictionary<int, int> flatProductionQuantities = new();
    private readonly Dictionary<XElement, HashSet<string>> expandedProductBranches = new();

    private void RenderProductCatalog(XElement chain, bool focusBom = false)
    {
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Articles et nomenclatures", "Items and bills of materials");
        var items = GuidedSupplyNetwork.Records(chain, "items").ToArray();
        var requirements = GuidedSupplyNetwork.Records(chain, "componentRequirements").ToArray();
        var horizon = GuidedSupplyNetwork.Id(chain, "planningHorizon") ?? 0;
        var centers = GuidedSupplyNetwork.Records(chain, "distributionCenters").GroupBy(center => GuidedSupplyNetwork.Id(center))
            .Where(group => group.Key is > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key!.Value, group => group.Single());
        var centerDemands = GuidedSupplyNetwork.Records(chain, "demands")
            .Where(demand => GuidedSupplyNetwork.Id(demand, "distributionCenterId") is int id && centers.ContainsKey(id))
            .ToLookup(demand => GuidedSupplyNetwork.Id(demand, "itemId"));
        var distributedItems = centerDemands.Where(group => group.Any(demand =>
                demand.Elements("quantities").Take(horizon).Any(value => ReadDemandValue(value) is > 0)))
            .Select(group => group.Key).ToHashSet();
        var uniqueItems = items.Where(item => GuidedSupplyNetwork.Id(item).HasValue)
            .GroupBy(item => GuidedSupplyNetwork.Id(item)!.Value)
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
        var byParent = requirements.ToLookup(link => GuidedSupplyNetwork.Id(link, "parentItemId"));
        var byComponent = requirements.ToLookup(link => GuidedSupplyNetwork.Id(link, "componentItemId"));

        var layout = new Grid { ColumnSpacing = 16 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var catalog = new StackPanel { Spacing = 10 };
        catalog.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty,
            $"Articles · {items.Length}", $"Items · {items.Length}"));
        var search = UiLanguage.Attach(new TextBox(), TextBox.PlaceholderTextProperty, "Nom ou référence", "Name or reference");
        UiLanguage.Attach(search, AutomationProperties.NameProperty, "Rechercher un article", "Search for an item");
        catalog.Children.Add(search);
        var withoutDemand = UiLanguage.Attach(new CheckBox(), ContentControl.ContentProperty, "Articles de niveau 0 sans demande", "Level 0 items without demand");
        if (items.Any(article => GuidedSupplyNetwork.Id(article, "billOfMaterialsLevel") == 0 &&
            GuidedSupplyNetwork.Id(article) is int itemId && !byComponent.Contains(itemId) && !distributedItems.Contains(itemId)))
            catalog.Children.Add(withoutDemand);
        var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 500 };
        UiLanguage.Attach(list, AutomationProperties.NameProperty, "Catalogue des articles", "Item catalogue");
        catalog.Children.Add(list);
        var addArticle = new Button
        {
            Content = BilingualCommand(Symbol.Add, "Ajouter un article", "Add an item"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        addArticle.Click += async (_, _) => await CreateCatalogArticle(chain);
        catalog.Children.Add(addArticle);
        if (items.Length > 0)
            catalog.Children.Add(CollectionCommand("Gérer les articles", "items"));

        var detail = new StackPanel { Spacing = 12, MinWidth = 470 };
        layout.Children.Add(InspectorCard(catalog));
        Grid.SetColumn(detail, 1);
        layout.Children.Add(detail);
        Fields.Children.Add(layout);
        if (focusBom && (selectedProduct is null || !byParent[GuidedSupplyNetwork.Id(selectedProduct)].Any()))
            selectedProduct = items.FirstOrDefault(article => byParent[GuidedSupplyNetwork.Id(article)].Any());
        if (!items.Contains(selectedProduct))
            selectedProduct = items.FirstOrDefault();

        FrameworkElement? bomCard = null;
        var refreshing = false;
        list.SelectionChanged += (_, _) =>
        {
            if (!refreshing && list.SelectedItem is ListViewItem { Tag: XElement article })
                Show(article);
        };
        search.TextChanged += (_, _) => ApplyFilter();
        withoutDemand.Click += (_, _) => ApplyFilter();
        RebuildList();
        Show(selectedProduct);
        FieldsScroll.ChangeView(0, 0, null, true);
        if (focusBom && bomCard is { } section)
            DispatcherQueue.TryEnqueue(() => section.StartBringIntoView(
                new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 }));

        void ApplyFilter()
        {
            RebuildList();
            if (list.SelectedItem is ListViewItem { Tag: XElement article })
                Show(article);
            else if (list.Items.Count > 0)
                list.SelectedIndex = 0;
            else
            {
                detail.Children.Clear();
                detail.Children.Add(UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty,
                    withoutDemand.IsChecked == true ? "Aucun article de niveau 0 sans demande ne correspond." : "Aucun article ne correspond.",
                    withoutDemand.IsChecked == true ? "No matching level 0 items without demand." : "No matching items."));
            }
        }

        void RebuildList()
        {
            refreshing = true;
            list.Items.Clear();
            var query = search.Text.Trim();
            foreach (var article in items.Where(article => ProductName(article).Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || ProductReference(article).Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            {
                var title = ProductName(article);
                var level = GuidedSupplyNetwork.Id(article, "billOfMaterialsLevel");
                var levelText = level is >= 0 ? $"Niveau {level}" : "Niveau non renseigné";
                var levelEnglish = level is >= 0 ? $"Level {level}" : "Level not set";
                var reference = ProductReference(article);
                var metadata = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                metadata.Children.Add(new TextBlock { Text = reference, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Opacity = .72 });
                metadata.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2),
                    Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
                    Child = UiLanguage.Attach(new TextBlock { FontSize = 11 }, TextBlock.TextProperty, levelText, levelEnglish)
                });
                var content = new StackPanel { Spacing = 4 };
                content.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis });
                content.Children.Add(metadata);
                const string finished = "Article fini";
                var articleId = GuidedSupplyNetwork.Id(article);
                var isComponent = articleId.HasValue && byComponent.Contains(articleId);
                var hasDemand = articleId.HasValue && distributedItems.Contains(articleId);
                var isFinished = articleId is > 0 && uniqueItems.ContainsKey(articleId.Value)
                    && hasDemand;
                var hasAnomaly = articleId is > 0 && uniqueItems.ContainsKey(articleId.Value) && level == 0 && !isComponent && !hasDemand;
                if (withoutDemand.IsChecked == true && !hasAnomaly)
                    continue;

                if (isFinished)
                {
                    var badge = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(6, 2, 6, 2), Background = Brush(224, 246, 237),
                        Child = UiLanguage.Attach(new TextBlock { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                            Foreground = Brush(14, 91, 68) }, TextBlock.TextProperty, finished, "Finished item")
                    };
                    UiLanguage.Attach(badge, ToolTipService.ToolTipProperty,
                        isComponent ? "Article demandé en distribution et également utilisé comme composant."
                            : "Article demandé en distribution.",
                        isComponent ? "Item with distribution demand that is also used as a component."
                            : "Item with distribution demand.");
                    content.Children.Add(badge);
                }
                if (hasAnomaly)
                    content.Children.Add(ProductDemandAction(article, centers, showLabel: true));
                var entry = new ListViewItem { Tag = article, Padding = new Thickness(7, 5, 7, 5), Content = content };
                UiLanguage.Attach(entry, AutomationProperties.NameProperty,
                    $"{title} · {reference} · {levelText}{(isFinished ? " · " + finished : "")}{(hasAnomaly ? " · Aucune demande positive" : "")}",
                    $"{title} · {reference} · {levelEnglish}{(isFinished ? " · Finished item" : "")}{(hasAnomaly ? " · No positive demand" : "")}");
                entry.ContextFlyout = CreateSheetContextMenu(title,
                    ("Ouvrir la fiche", Symbol.OpenFile, () => SelectProduct(article)),
                    ("Modifier l’article", Symbol.Edit, () => Open(article)));
                foreach (var (label, declaring) in new[] { ("Ajouter un composant", false), ("Déclarer comme composant", true) })
                {
                    var action = new MenuFlyoutItem
                    {
                        Icon = new SymbolIcon(declaring ? Symbol.Link : Symbol.Add),
                        IsEnabled = articleId is > 0 && ReferenceEquals(uniqueItems.GetValueOrDefault(articleId.Value), article)
                    };
                    action.Text = UiCaptions.Get(label);
                    entry.ContextFlyout.Opening += (_, _) => action.Text = UiCaptions.Get(label);
                    action.Click += (_, _) => ShowBomLinkEditor(article, entry, declaring);
                    ((MenuFlyout)entry.ContextFlyout).Items.Add(action);
                }
                const string removeLink = "Retirer un lien de nomenclature";
                var remove = new MenuFlyoutSubItem { Icon = new SymbolIcon(Symbol.Delete), Text = UiCaptions.Get(removeLink) };
                entry.ContextFlyout.Opening += (_, _) => remove.Text = UiCaptions.Get(removeLink);
                foreach (var link in LinksOf(article, byParent).Concat(LinksOf(article, byComponent)).Distinct())
                {
                    var action = new MenuFlyoutItem { Text = BomLinkTitle(link) };
                    action.Click += async (_, _) => await RemoveBomLink(link);
                    remove.Items.Add(action);
                }
                remove.IsEnabled = remove.Items.Count > 0;
                ((MenuFlyout)entry.ContextFlyout).Items.Add(remove);
                list.Items.Add(entry);
                if (ReferenceEquals(selectedProduct, article))
                    list.SelectedItem = entry;
            }
            refreshing = false;
        }

        void Show(XElement? article)
        {
            if (productDemandPeriod is { } target && GuidedSupplyNetwork.Id(article) != target.ArticleId)
                productDemandPeriod = null;
            selectedProduct = article;
            detail.Children.Clear();
            if (article is null)
            {
                detail.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Ajoutez un article pour commencer sa nomenclature.", "Add an item to start its bill of materials."));
                return;
            }

            var direct = LinksOf(article, byParent);
            var parents = LinksOf(article, byComponent);
            var usageText = parents.Length == 0 ? "Aucun assemblage parent" : $"{parents.Length} lien{(parents.Length == 1 ? "" : "s")} parent{(parents.Length == 1 ? "" : "s")}";
            var usageEnglish = parents.Length == 0 ? "No parent assembly" : $"{parents.Length} parent link(s)";
            var id = GuidedSupplyNetwork.Id(article);
            var identifiable = id is int articleId && articleId > 0 && ReferenceEquals(uniqueItems.GetValueOrDefault(articleId), article);
            var metadata = new StackPanel { Spacing = 5 };
            metadata.Children.Add(new TextBlock { Text = ProductReference(article), Foreground = Brush(168, 212, 245), FontSize = 13 });
            metadata.Children.Add(new TextBlock
            {
                Text = ProductName(article), Foreground = Brush(255, 255, 255), FontSize = 29,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            metadata.Children.Add(UiLanguage.Attach(new TextBlock
            {
                Foreground = Brush(220, 235, 251), TextWrapping = TextWrapping.Wrap
            }, TextBlock.TextProperty, $"{direct.Length} composant{(direct.Length == 1 ? "" : "s")} direct{(direct.Length == 1 ? "" : "s")}  ·  {usageText}",
                $"{direct.Length} direct component(s) · {usageEnglish}"));
            var hero = new Grid { ColumnSpacing = 14 };
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.Children.Add(new Viewbox { Width = 56, Height = 56, Child = NetworkDiagram.Illustration(SiteKind.Supplier) });
            Grid.SetColumn(metadata, 1);
            hero.Children.Add(metadata);
            var edit = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Center }, ContentControl.ContentProperty, "Modifier l’article", "Edit item");
            edit.Click += (_, _) => { if (!busy) Open(article); };
            Grid.SetColumn(edit, 2);
            hero.Children.Add(edit);
            detail.Children.Add(new Border
            {
                Background = Brush(19, 39, 70), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18, 15, 18, 16), Child = hero,
                ContextFlyout = CreateSheetContextMenu(ProductName(article), ("Modifier l’article", Symbol.Edit, () => Open(article)))
            });

            if (identifiable)
            {
                var levelZero = GuidedSupplyNetwork.Id(article, "billOfMaterialsLevel") == 0;
                var hasDemand = distributedItems.Contains(id);
                var isFinished = hasDemand;
                if (parents.Length > 0 || isFinished)
                    detail.Children.Add(ProductRequirementsCard(id!.Value, horizon, chain, uniqueItems, centers, byComponent, isFinished));
                detail.Children.Add(ProductDemandCard(article, centers, centerDemands[id], horizon,
                    hasDemand, levelZero && parents.Length == 0));
            }

            var bom = new StackPanel { Spacing = 9 };
            bomCard = bom;
            var titleBar = new Grid { ColumnSpacing = 8 };
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBar.Children.Add(UiLanguage.Attach(new TextBlock
            {
                FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            }, TextBlock.TextProperty, "Nomenclature", "Bill of materials"));
            var add = UiLanguage.Attach(new Button { IsEnabled = identifiable }, ContentControl.ContentProperty, "＋ Ajouter un composant", "＋ Add a component");
            UiLanguage.Attach(add, AutomationProperties.NameProperty, "Ajouter un composant", "Add a component");
            add.Click += (_, _) => ShowBomLinkEditor(article, add, chooseParent: false);
            Grid.SetColumn(add, 1);
            titleBar.Children.Add(add);
            bom.Children.Add(titleBar);
            if (direct.Length == 0)
                bom.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty,
                    identifiable ? "Aucun composant déclaré pour cet article." : "Vérifiez la référence de cet article pour rattacher ses composants.",
                    identifiable ? "No components declared for this item." : "Check this item’s reference before adding components."));
            else
            {
                var structured = new StackPanel { Spacing = 7 };
                var flat = new StackPanel { Spacing = 7 };
                var graph = new StackPanel { Spacing = 7 };
                var tree = new StackPanel { Spacing = 4 };
                if (!expandedProductBranches.TryGetValue(article, out var expanded))
                    expandedProductBranches[article] = expanded = new HashSet<string>();
                var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                var modeButtons = new List<ToggleButton>();
                foreach (var (french, english) in new[] { ("Vue dépliable", "Tree view"), ("Vue à plat", "Flat view"), ("Graphe", "Graph") })
                {
                    var index = modeButtons.Count;
                    var button = UiLanguage.Attach(new ToggleButton(), ContentControl.ContentProperty, french, english);
                    button.Click += (_, _) =>
                    {
                        productBomView = index;
                        ApplyMode();
                    };
                    modeButtons.Add(button);
                    modes.Children.Add(button);
                }
                bom.Children.Add(modes);
                structured.Children.Add(Row(UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Composant", "Component"),
                    UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Quantité / parent", "Quantity per parent"), null, true));
                structured.Children.Add(tree);
                bom.Children.Add(structured);
                bom.Children.Add(flat);
                bom.Children.Add(graph);
                ApplyMode();
                void ApplyMode()
                {
                    for (var index = 0; index < modeButtons.Count; index++)
                        modeButtons[index].IsChecked = index == productBomView;
                    structured.Visibility = productBomView == 0 ? Visibility.Visible : Visibility.Collapsed;
                    flat.Visibility = productBomView == 1 ? Visibility.Visible : Visibility.Collapsed;
                    graph.Visibility = productBomView == 2 ? Visibility.Visible : Visibility.Collapsed;
                    if (productBomView == 1)
                        DrawFlat();
                    else if (productBomView == 2)
                    {
                        graph.Children.Clear();
                        if (BuildProductBom(out var error) is { } model)
                            graph.Children.Add(BuildProductGraph(id!.Value, uniqueItems, model));
                        else
                            graph.Children.Add(new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap });
                    }
                    else if (tree.Children.Count == 0)
                        Draw();
                }

                LotSizingDataModel.Core.SupplyChain? BuildProductBom(out string error)
                {
                    error = "";
                    if (!identifiable)
                    {
                        error = "Total indisponible : vérifiez la référence de cet article.";
                        return null;
                    }
                    var model = new LotSizingDataModel.Core.SupplyChain();
                    var agenda = new Stack<int>();
                    var visited = new HashSet<int>();
                    agenda.Push(id!.Value);
                    while (agenda.TryPop(out var itemId))
                    {
                        if (!visited.Add(itemId))
                            continue;
                        model.Items.Add(new Item { Id = itemId });
                        var linked = new HashSet<int>();
                        foreach (var link in byParent[itemId])
                        {
                            if (Resolve(link, "componentItemId") is not XElement component ||
                                GuidedSupplyNetwork.Id(component) is not int componentId || componentId <= 0 ||
                                !linked.Add(componentId) || !int.TryParse((string?)link.Attribute("quantity"), NumberStyles.Integer,
                                    CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                            {
                                error = $"Total indisponible : vérifiez les composants et les quantités de {ProductName(uniqueItems[itemId])}.";
                                return null;
                            }
                            model.ComponentRequirements.Add(new ComponentRequirement(itemId, componentId, amount));
                            agenda.Push(componentId);
                        }
                    }

                    var analysis = new BillOfMaterialsAnalyzer(model);
                    if (analysis.HasCycle)
                    {
                        error = "Total indisponible : la nomenclature contient un cycle.";
                        return null;
                    }

                    return model;
                }

                void DrawFlat()
                {
                    flat.Children.Clear();
                    var model = BuildProductBom(out var error);
                    if (model is null)
                    {
                        flat.Children.Add(new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap });
                        return;
                    }
                    IReadOnlyDictionary<int, long> totals;
                    try
                    {
                        totals = new BillOfMaterialsAnalyzer(model).GetCumulativeRequirementCoefficients(id!.Value);
                    }
                    catch (InvalidOperationException exception) when (exception.InnerException is OverflowException)
                    {
                        flat.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Total indisponible : une quantité dépasse la capacité de calcul du modèle.", "Total unavailable: a quantity exceeds the model’s numeric range."));
                        return;
                    }

                    var productId = id.Value;
                    var production = new TextBox
                    {
                        Header = UiLanguage.Text("Quantité à fabriquer", "Production quantity"), Width = 160, HorizontalAlignment = HorizontalAlignment.Left,
                        InputScope = new Microsoft.UI.Xaml.Input.InputScope
                        {
                            Names = { new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.Number) }
                        },
                        Text = flatProductionQuantities.GetValueOrDefault(productId, 1).ToString(CultureInfo.CurrentCulture)
                    };
                    NumericInput.Filter(production, NumericInput.NumberKind.Integer);
                    UiLanguage.Attach(production, TextBox.HeaderProperty, "Quantité à fabriquer", "Production quantity");
                    UiLanguage.Attach(production, AutomationProperties.NameProperty, "Quantité à fabriquer", "Production quantity");
                    var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                    var export = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Exporter vers Excel", "Export to Excel");
                    flat.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { production, export } });
                    flat.Children.Add(summary);
                    var results = new StackPanel { Spacing = 7 };
                    flat.Children.Add(results);
                    results.Children.Add(Row(UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Composant", "Component"),
                        UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Quantité totale", "Total quantity"), null, true));
                    var quantities = new List<(int Reference, XElement Component, long PerUnit, TextBlock Total)>();
                    foreach (var (key, perUnit) in totals.OrderBy(pair => ProductName(uniqueItems[pair.Key]), StringComparer.CurrentCultureIgnoreCase))
                    {
                        var component = uniqueItems[key];
                        var name = new Button { Content = $"{ProductName(component)} · {ProductReference(component)}", Padding = new Thickness(7, 4, 7, 4) };
                        name.Click += (_, _) => { if (!busy) SelectProduct(component); };
                        var total = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                        quantities.Add((key, component, perUnit, total));
                        results.Children.Add(Row(name, total, null, false));
                    }
                    export.Click += (_, _) =>
                    {
                        if (busy || !TryQuantity(production.Text, out var count))
                            return;
                        var rows = quantities.Select(row => new BomWorkbookRow(row.Reference, ProductName(row.Component), row.PerUnit)).ToArray();
                        BomExportRequested?.Invoke(this, new BomWorkbook(ProductName(article), productId, count, rows));
                    };
                    production.TextChanged += (_, _) => UpdateTotals();
                    UpdateTotals();

                    void UpdateTotals()
                    {
                        var valid = TryQuantity(production.Text, out var count);
                        export.IsEnabled = valid;
                        results.Visibility = valid ? Visibility.Visible : Visibility.Collapsed;
                        if (!valid)
                        {
                            UiLanguage.Attach(summary, TextBlock.TextProperty, "Saisissez un nombre entier de 1 à 2 147 483 647.",
                                "Enter a whole number from 1 to 2,147,483,647.");
                            return;
                        }

                        flatProductionQuantities[productId] = count;
                        UiLanguage.Attach(summary, TextBlock.TextProperty,
                            $"Quantités cumulées · {ProductName(article)} × {count:N0}", $"Total quantities · {ProductName(article)} × {count:N0}");
                        foreach (var row in quantities)
                            row.Total.Text = ScaleRequirement(row.PerUnit, count).ToString("N0", CultureInfo.CurrentCulture);
                    }
                }

                void Draw(string? focusBranch = null)
                {
                    tree.Children.Clear();
                    Button? focusToggle = null;
                    var remaining = 400;
                    AddChildren(article, "", "", 0, [article]);
                    focusToggle?.Focus(FocusState.Programmatic);
                    if (remaining == 0)
                        tree.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "400 lignes affichées. Ouvrez un sous-ensemble pour explorer sa nomenclature.", "Showing 400 rows. Open a subassembly to explore its bill of materials."));

                    void AddChildren(XElement parent, string branch, string parentKey, int depth, HashSet<XElement> ancestors)
                    {
                        var children = LinksOf(parent, byParent);
                        var occurrences = new Dictionary<int, int>();
                        for (var index = 0; index < children.Length && remaining > 0; index++)
                        {
                            remaining--;
                            var link = children[index];
                            var number = $"{branch}{index + 1}";
                            var componentId = GuidedSupplyNetwork.Id(link, "componentItemId") ?? int.MinValue;
                            var occurrence = occurrences.GetValueOrDefault(componentId);
                            occurrences[componentId] = occurrence + 1;
                            var branchKey = $"{parentKey}/{componentId}:{occurrence}";
                            var component = Resolve(link, "componentItemId");
                            var cycle = component is not null && ancestors.Contains(component);
                            var expandable = component is not null && !cycle && depth < 24 && LinksOf(component, byParent).Length > 0;
                            var isOpen = expanded.Contains(branchKey) && expandable;
                            var label = component is null ? ReferenceLabel(link, "componentItemId") : ProductName(component);
                            var rowName = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(Math.Min(depth, 8) * 13, 0, 0, 0) };
                            if (expandable)
                            {
                                var toggle = new Button { Content = isOpen ? "▾" : "▸", MinWidth = 30, Padding = new Thickness(4, 1, 4, 1) };
                                UiLanguage.Attach(toggle, AutomationProperties.NameProperty,
                                    $"{(isOpen ? "Replier" : "Déplier")} {label}", $"{(isOpen ? "Collapse" : "Expand")} {label}");
                                if (branchKey == focusBranch)
                                    focusToggle = toggle;
                                toggle.Click += (_, _) =>
                                {
                                    if (isOpen) expanded.Remove(branchKey); else expanded.Add(branchKey);
                                    Draw(branchKey);
                                };
                                rowName.Children.Add(toggle);
                            }
                            else
                                rowName.Children.Add(new TextBlock
                                {
                                    Text = depth == 0 ? "" : index == children.Length - 1 ? "└" : "├", Width = 30,
                                    TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(82, 113, 146)
                                });
                            rowName.Children.Add(new TextBlock { Text = number, FontSize = 12, Opacity = .7, VerticalAlignment = VerticalAlignment.Center });
                            var open = new Button
                            {
                                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0),
                                Padding = new Thickness(5, 3, 6, 3), IsEnabled = component is not null,
                                Content = new StackPanel
                                {
                                    Orientation = Orientation.Horizontal, Spacing = 7,
                                    Children =
                                    {
                                        new Viewbox { Width = 19, Height = 19, Child = NetworkDiagram.Illustration(SiteKind.Supplier) },
                                        new TextBlock
                                        {
                                            Text = label, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300,
                                            VerticalAlignment = VerticalAlignment.Center,
                                            FontWeight = expandable ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal
                                        }
                                    }
                                }
                            };
                            ToolTipService.SetToolTip(open, component is null ? label : $"{label} · {ProductReference(component)}");
                            UiLanguage.Attach(open, AutomationProperties.NameProperty, $"Ouvrir l’article {label}", $"Open item {label}");
                            open.Click += (_, _) => { if (!busy && component is not null) SelectProduct(component); };
                            rowName.Children.Add(open);
                            if (cycle)
                                rowName.Children.Add(new TextBlock { Text = "Cycle", Foreground = Brush(159, 39, 20), VerticalAlignment = VerticalAlignment.Center });

                            var qty = (string?)link.Attribute("quantity");
                            if (int.TryParse(qty, NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity))
                                qty = quantity.ToString("G", CultureInfo.CurrentCulture);
                            var quantityLabel = new Button { Content = qty ?? "—", Padding = new Thickness(9, 3, 9, 3) };
                            UiLanguage.Attach(quantityLabel, AutomationProperties.NameProperty, $"Modifier la quantité de {label}", $"Edit quantity for {label}");
                            UiLanguage.Attach(quantityLabel, ToolTipService.ToolTipProperty, "Modifier la quantité", "Edit quantity");
                            var editQuantity = UiLanguage.Attach(new TextBox { Text = qty ?? "" }, TextBox.HeaderProperty, "Quantité par parent", "Quantity per parent");
                            NumericInput.Filter(editQuantity, NumericInput.NumberKind.Integer);
                            var quantityError = new TextBlock();
                            var apply = UiLanguage.Attach(new Button { IsEnabled = TryQuantity(editQuantity.Text, out _),
                                Style = (Style)Application.Current.Resources["AccentButtonStyle"] }, ContentControl.ContentProperty, "Enregistrer", "Save");
                            var quantityFlyout = new Flyout
                            {
                                Content = new StackPanel { MinWidth = 205, Spacing = 7,
                                    Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, editQuantity, quantityError, apply } }
                            };
                            quantityLabel.Flyout = quantityFlyout;
                            editQuantity.TextChanged += (_, _) =>
                            {
                                apply.IsEnabled = TryQuantity(editQuantity.Text, out _);
                                UiLanguage.Attach(quantityError, TextBlock.TextProperty,
                                    apply.IsEnabled ? "" : "Saisissez un entier strictement positif.",
                                    apply.IsEnabled ? "" : "Enter a strictly positive whole number.");
                            };
                            apply.Click += (_, _) =>
                            {
                                if (busy || link.Document != chain.Document || !TryQuantity(editQuantity.Text, out var count))
                                    return;
                                link.SetAttributeValue("quantity", count);
                                quantityFlyout.Hide();
                                RefreshCatalog("Quantité modifiée", $"Quantité · {label}");
                            };

                            var delete = new Button { Content = new SymbolIcon(Symbol.Delete), Padding = new Thickness(5, 3, 5, 3) };
                            UiLanguage.Attach(delete, AutomationProperties.NameProperty, $"Supprimer le lien vers {label}", $"Remove the link to {label}");
                            UiLanguage.Attach(delete, ToolTipService.ToolTipProperty, "Retirer le composant de cet assemblage", "Remove the component from this assembly");
                            delete.Click += async (_, _) => await RemoveBomLink(link);
                            tree.Children.Add(Row(rowName, quantityLabel, delete, heading: false));
                            if (isOpen && component is not null)
                                AddChildren(component, $"{number}.", branchKey, depth + 1, new HashSet<XElement>(ancestors) { component });
                        }
                    }
                }
            }

            detail.Children.Add(InspectorCard(bom));
            if (parents.Length > 0)
            {
                var usage = new StackPanel { Spacing = 6 };
                usage.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Utilisé dans", "Used in"));
                foreach (var link in parents)
                {
                    var parent = Resolve(link, "parentItemId");
                    var button = new Button { Content = parent is null ? ReferenceLabel(link, "parentItemId") : $"{ProductName(parent)}  →", IsEnabled = parent is not null };
                    button.Click += (_, _) => { if (!busy && parent is not null) SelectProduct(parent); };
                    usage.Children.Add(button);
                }
                detail.Children.Add(InspectorCard(usage));
            }
        }

        void SelectProduct(XElement article)
        {
            selectedProduct = article;
            if (search.Text.Length == 0) RebuildList(); else search.Text = "";
            Show(article);
        }

        IEnumerable<XElement> BomChoices(XElement article, bool chooseParent) =>
            GuidedSupplyNetwork.Id(article) is int id && ReferenceEquals(uniqueItems.GetValueOrDefault(id), article)
                ? GuidedNetworkEdits.BillOfMaterialsChoices(chain, id, chooseParent)
                    .OrderBy(ProductName, StringComparer.CurrentCultureIgnoreCase)
                : [];

        void ShowBomLinkEditor(XElement article, FrameworkElement anchor, bool chooseParent)
        {
            if (busy || document is not { } instance || article.Document != instance.Root.Document)
                return;

            var candidates = BomChoices(article, chooseParent).ToArray();
            var select = new ComboBox
            {
                Header = chooseParent ? UiLanguage.Text("Article parent", "Parent item") : UiLanguage.Text("Composant", "Component"),
                PlaceholderText = UiLanguage.Text("Choisir un article autorisé", "Choose an eligible item"),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            foreach (var item in candidates)
            {
                var label = $"{ProductName(item)} · {ProductReference(item)}";
                var option = new ComboBoxItem
                {
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8,
                        Children = { BomIllustration(item, 20), new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } }
                    }
                };
                AutomationProperties.SetName(option, label);
                select.Items.Add(option);
            }

            var quantity = NumericInput.IntegerBox("", 1);
            UiLanguage.Attach(quantity, TextBox.HeaderProperty, "Quantité par parent", "Quantity per parent");
            UiLanguage.Attach(quantity, AutomationProperties.NameProperty, "Quantité par parent", "Quantity per parent");
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var submit = UiLanguage.Attach(new Button { IsEnabled = false, Style = (Style)Application.Current.Resources["AccentButtonStyle"] }, ContentControl.ContentProperty, "Ajouter", "Add");
            var cancel = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Annuler", "Cancel");
            var flyout = new Flyout();
            var content = new StackPanel { Spacing = 8, MinWidth = 280 };
            content.Children.Add(UiLanguage.Attach(new TextBlock
            {
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            }, TextBlock.TextProperty,
                chooseParent ? $"Déclarer {ProductName(article)} comme composant" : $"Ajouter à {ProductName(article)}",
                chooseParent ? $"Use {ProductName(article)} as a component" : $"Add to {ProductName(article)}"));
            if (candidates.Length == 0)
                content.Children.Add(UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, "Aucun article autorisé pour ce lien.", "No eligible item for this link."));
            else
            {
                content.Children.Add(select);
                content.Children.Add(quantity);
                content.Children.Add(error);
                content.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { submit, cancel } });
            }

            flyout.Content = content;
            cancel.Click += (_, _) => flyout.Hide();
            select.SelectionChanged += (_, _) => Update();
            quantity.TextChanged += (_, _) => Update();
            submit.Click += (_, _) =>
            {
                if (busy || document != instance || article.Document != instance.Root.Document ||
                    select.SelectedIndex < 0 || !TryQuantity(quantity.Text, out var count))
                    return;
                var candidate = candidates[select.SelectedIndex];
                if (!BomChoices(article, chooseParent).Contains(candidate))
                {
                    error.Text = UiLanguage.Text("Cet article ne peut plus être associé.", "This item can no longer be linked.");
                    return;
                }

                var parent = chooseParent ? candidate : article;
                var component = chooseParent ? article : candidate;
                var collection = chain.Element("componentRequirements");
                if (collection is null)
                {
                    var member = instance.Members(chain).First(item => !item.IsAttribute && item.Name == "componentRequirements");
                    collection = instance.AddChild(chain, member);
                }
                collection.Add(new XElement("componentRequirement",
                    new XAttribute("parentItemId", GuidedSupplyNetwork.Id(parent)!.Value),
                    new XAttribute("componentItemId", GuidedSupplyNetwork.Id(component)!.Value),
                    new XAttribute("quantity", count)));
                flyout.Hide();
                productBomView = 0;
                RefreshCatalog("Composant ajouté", $"Ajout · {ProductName(component)}", parent);
            };
            flyout.ShowAt(anchor);

            void Update()
            {
                var valid = TryQuantity(quantity.Text, out _);
                submit.IsEnabled = select.SelectedIndex >= 0 && valid;
                error.Text = valid ? "" : UiLanguage.Text("Saisissez un entier strictement positif.", "Enter a strictly positive whole number.");
            }
        }

        string BomLinkTitle(XElement link)
        {
            var parent = Resolve(link, "parentItemId");
            var component = Resolve(link, "componentItemId");
            return $"{(parent is null ? ReferenceLabel(link, "parentItemId") : ProductName(parent))} → " +
                (component is null ? ReferenceLabel(link, "componentItemId") : ProductName(component));
        }

        async Task RemoveBomLink(XElement link)
        {
            if (busy || document is not { } instance || link.Document != instance.Root.Document)
                return;
            var title = BomLinkTitle(link);
            var parent = Resolve(link, "parentItemId");
            var confirm = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = UiLanguage.Text("Retirer ce lien de nomenclature ?", "Remove this BOM link?"),
                Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Close
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                link.Document != instance.Root.Document)
                return;

            link.Remove();
            productBomView = 0;
            RefreshCatalog("Composant retiré", $"Suppression · {title}", parent);
        }

        void RefreshCatalog(string message, string historyLabel, XElement? openProduct = null)
        {
            Changed(historyLabel);
            requirements = GuidedSupplyNetwork.Records(chain, "componentRequirements").ToArray();
            byParent = requirements.ToLookup(link => GuidedSupplyNetwork.Id(link, "parentItemId"));
            byComponent = requirements.ToLookup(link => GuidedSupplyNetwork.Id(link, "componentItemId"));
            if (openProduct is not null)
                SelectProduct(openProduct);
            else
                Show(selectedProduct);
            SetResult($"{message}. Vérifiez l’instance avant de l’enregistrer.", InfoBarSeverity.Success);
        }


        XElement? Resolve(XElement link, string attribute) =>
            GuidedSupplyNetwork.Id(link, attribute) is int id ? uniqueItems.GetValueOrDefault(id) : null;

        XElement[] LinksOf(XElement article, ILookup<int?, XElement> lookup) =>
            GuidedSupplyNetwork.Id(article) is int id && ReferenceEquals(uniqueItems.GetValueOrDefault(id), article)
                ? lookup[id].ToArray() : [];

        Button CollectionCommand(string title, string name)
        {
            var button = new Button { Content = title };
            button.Click += (_, _) =>
            {
                if (busy || document is null)
                    return;
                var collection = chain.Element(name);
                if (collection is null && document.Members(chain).FirstOrDefault(member => !member.IsAttribute && member.Name == name) is GuidedMember member)
                {
                    collection = document.AddChild(chain, member);
                    Changed();
                }
                if (collection is not null)
                    Open(collection);
            };
            return button;
        }
    }

    private static Border Row(FrameworkElement name, FrameworkElement quantity, Button? action, bool heading)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(115) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.Children.Add(name);
        quantity.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(quantity, 1);
        grid.Children.Add(quantity);
        if (action is not null)
        {
            Grid.SetColumn(action, 2);
            grid.Children.Add(action);
        }
        return TableAppearance.CellSurface(grid, heading, new Thickness(12, 7, 12, 7));
    }

    private static BigInteger ScaleRequirement(long perUnit, int count) => (BigInteger)perUnit * count;

    private static bool TryQuantity(string text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value > 0;

    private static string ProductName(XElement item) => (string?)item.Attribute("name") is { Length: > 0 } name
        ? name : UiLanguage.Text("Article sans nom", "Unnamed item");
    private static string ProductReference(XElement item) => $"Réf. {(string?)item.Attribute("id") ?? "non renseignée"}";
    private static string ReferenceLabel(XElement link, string attribute) => $"Référence {(string?)link.Attribute(attribute) ?? "absente"} à vérifier";
}