using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void AddCenterArticleAction(XElement center)
    {
        var instance = document;
        if (instance is null)
            return;

        var options = CenterArticleOptions(instance, center);
        var add = UiLanguage.Attach(new Button { IsEnabled = options.Length > 0 }, ContentControl.ContentProperty, "Ajouter un article au centre", "Add an item to this centre");
        if (options.Length == 0)
            UiLanguage.Attach(add, ToolTipService.ToolTipProperty,
                "Pour ajouter un article, il doit être disponible dans un entrepôt pouvant approvisionner ce centre.",
                "An item must be available at a warehouse that can supply this centre.");
        add.Click += async (_, _) =>
        {
            if (busy || !ReferenceEquals(document, instance))
                return;

            var articlePicker = new ComboBox
            {
                Header = UiLanguage.Text("Article du catalogue", "Catalogue item"),
                ItemsSource = options.Select(option => $"{ProductName(option.Article)} · Réf. {GuidedSupplyNetwork.Id(option.Article)}").ToArray(),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var warehousePicker = new ComboBox
            {
                Header = UiLanguage.Text("Entrepôt d’approvisionnement", "Supplying warehouse"),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var explanation = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var body = new StackPanel { Spacing = 10, Children = { articlePicker, warehousePicker, explanation } };
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = UiLanguage.Text("Ajouter un article au centre", "Add an item to this centre"), Content = body,
                PrimaryButtonText = UiLanguage.Text("Ajouter", "Add"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false
            };

            void UpdateSelection()
            {
                var option = articlePicker.SelectedIndex >= 0 ? options[articlePicker.SelectedIndex] : null;
                warehousePicker.Visibility = option is { IsSupplied: false } ? Visibility.Visible : Visibility.Collapsed;
                warehousePicker.ItemsSource = option?.Warehouses.Select(NetworkDiagram.Name).ToArray();
                warehousePicker.SelectedIndex = option?.Warehouses.Length == 1 ? 0 : -1;
                explanation.Text = option switch
                {
                    { IsSupplied: true } => UiLanguage.Text("L’article est déjà approvisionné. Une demande à zéro sera créée pour chaque période.",
                        "The item is already supplied. Demand starts at zero for each period."),
                    not null => UiLanguage.Text("L’entrepôt doit déjà référencer cet article. L’approvisionnement et la demande à zéro seront créés ensemble.",
                        "The warehouse must already list the item. The supply link and zero demand will be created together."),
                    _ => UiLanguage.Text("Choisissez l’article à ajouter à la grille de demandes.", "Choose an item to add to the demand grid.")
                };
                UpdateConfirmation();
            }

            void UpdateConfirmation() => dialog.IsPrimaryButtonEnabled = articlePicker.SelectedIndex >= 0 &&
                (options[articlePicker.SelectedIndex].IsSupplied || warehousePicker.SelectedIndex >= 0);

            articlePicker.SelectionChanged += (_, _) => UpdateSelection();
            warehousePicker.SelectionChanged += (_, _) => UpdateConfirmation();
            articlePicker.SelectedIndex = options.Length == 1 ? 0 : -1;
            UpdateSelection();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || !ReferenceEquals(document, instance) ||
                articlePicker.SelectedIndex < 0)
                return;

            var selected = options[articlePicker.SelectedIndex];
            var warehouse = !selected.IsSupplied && warehousePicker.SelectedIndex >= 0
                ? selected.Warehouses[warehousePicker.SelectedIndex] : null;
            try
            {
                AddCenterArticle(instance, center, selected.Article, warehouse);
                Changed($"Ajout · {ProductName(selected.Article)} au centre", anchor: center);
                Open(center);
                SetResult(UiLanguage.Text("Article ajouté à la grille. Les quantités initiales sont à zéro.",
                    "Item added to the grid. Initial quantities are zero."), InfoBarSeverity.Success);
            }
            catch (InvalidOperationException error)
            {
                SetResult(error.Message, InfoBarSeverity.Error);
            }
        };
        Fields.Children.Add(add);
    }

    private static CenterArticleOption[] CenterArticleOptions(GuidedInstanceDocument instance, XElement center, bool includeRequested = false)
    {
        if (instance.Root.Element("supplyChain") is not XElement chain ||
            GuidedSupplyNetwork.Id(chain, "planningHorizon") is not (> 0 and <= 10_000))
            return [];

        var network = GuidedSupplyNetwork.From(instance.Root);
        var destination = network.Sites.SingleOrDefault(site => ReferenceEquals(site.Record, center));
        if (destination is not { Kind: SiteKind.DistributionCenter } ||
            GuidedSupplyNetwork.Id(center) is not (> 0) ||
            GuidedSupplyNetwork.Records(chain, "distributionCenters")
                .Count(record => GuidedSupplyNetwork.Id(record) == GuidedSupplyNetwork.Id(center)) != 1)
            return [];

        var assigned = destination.Demands.Select(record => GuidedSupplyNetwork.Id(record, "itemId")).ToHashSet();
        var supplied = network.Flows.Where(flow => flow.Kind == FlowKind.DistributionSourcing &&
                ReferenceEquals(flow.Destination.Record, center))
            .Select(flow => GuidedSupplyNetwork.Id(flow.Record, "itemId")).ToHashSet();
        var warehousesByArticle = network.Sites.Where(site => site.Kind is SiteKind.PlantWarehouse or SiteKind.StandaloneWarehouse)
            .SelectMany(site => GuidedNetworkEdits.Offer(instance.Root, site, destination) is { Kind: FlowKind.DistributionSourcing } offer
                ? offer.Articles.Select(article => (Article: article, Warehouse: site))
                : [])
            .ToLookup(option => option.Article, option => option.Warehouse);

        return GuidedSupplyNetwork.Records(chain, "items").GroupBy(item => GuidedSupplyNetwork.Id(item))
            .Where(group => group.Key is > 0 && group.Count() == 1 && (includeRequested || !assigned.Contains(group.Key)))
            .Select(group =>
            {
                var article = group.Single();
                var isSupplied = supplied.Contains(group.Key);
                return new CenterArticleOption(article, destination, isSupplied,
                    isSupplied ? [] : warehousesByArticle[article].OrderBy(NetworkDiagram.Name).ToArray());
            })
            .Where(option => option.IsSupplied || option.Warehouses.Length > 0)
            .OrderBy(option => ProductName(option.Article))
            .ToArray();
    }

    private static void AddCenterArticle(GuidedInstanceDocument instance, XElement center, XElement article, SupplySite? warehouse)
    {
        var option = CenterArticleOptions(instance, center).SingleOrDefault(candidate => ReferenceEquals(candidate.Article, article));
        var source = option?.Warehouses.SingleOrDefault(candidate => ReferenceEquals(candidate.Record, warehouse?.Record));
        if (option is null || (!option.IsSupplied && source is null))
            throw new InvalidOperationException("Cet article ou cet entrepôt n’est plus disponible.");

        var chain = instance.Root.Element("supplyChain")!;
        var centerId = GuidedSupplyNetwork.Id(center)!.Value;
        var itemId = GuidedSupplyNetwork.Id(article)!.Value;
        var periods = GuidedSupplyNetwork.Id(chain, "planningHorizon")!.Value;
        var container = chain.Element("demands");
        var containerCreated = container is null;
        XElement? demand = null;
        try
        {
            container ??= instance.AddChild(chain, instance.Members(chain).Single(member =>
                !member.IsAttribute && member.Name == "demands"));
            var declaration = instance.Members(container).Single(member => !member.IsAttribute &&
                member.IsRepeated && member.Name == "demand");
            demand = instance.AddChild(container, declaration);
            demand.SetAttributeValue("distributionCenterId", centerId);
            demand.SetAttributeValue("itemId", itemId);
            demand.Add(Enumerable.Range(0, periods).Select(_ => new XElement("quantities", 0)));

            // Apply the existing network operation last. Revert the demand if the link cannot be created.
            if (source is not null)
                GuidedNetworkEdits.AddFlow(instance, source, option.Destination, article);
        }
        catch
        {
            demand?.Remove();
            if (containerCreated)
                container?.Remove();
            throw;
        }
    }

    private sealed record CenterArticleOption(XElement Article, SupplySite Destination, bool IsSupplied, SupplySite[] Warehouses);
}

