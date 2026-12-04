using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private FrameworkElement TransportArticles(XElement chain, XElement resource, FrameworkElement host, Action refresh)
    {
        var instance = document!;
        var resourceId = GuidedSupplyNetwork.Id(resource)!.Value;
        var group = new StackPanel { Spacing = 8 };
        group.Children.Add(TransportResourceLabel(resource));
        var articles = GuidedSupplyNetwork.Records(chain, "items")
            .GroupBy(item => GuidedSupplyNetwork.Id(item)).Where(items => items.Key is > 0 && items.Count() == 1)
            .ToDictionary(items => items.Key!.Value, items => items.First());
        XElement[] Characteristics() => GuidedSupplyNetwork.Records(chain, "transportCharacteristics")
            .Where(record => GuidedSupplyNetwork.Id(record, "transportResourceId") == resourceId).ToArray();

        var characteristics = Characteristics();
        foreach (var record in characteristics)
        {
            var articleHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (GuidedSupplyNetwork.Id(record, "itemId") is int articleId && articles.TryGetValue(articleId, out var article))
                articleHeader.Children.Add(BomIllustration(article, 24));
            articleHeader.Children.Add(CapacityText(TransportArticleName(chain, record)));
            group.Children.Add(new Expander { Header = articleHeader, Content = TransportSeries(chain, record, host),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
        }

        if (characteristics.Length == 0)
            group.Children.Add(CapacityText(UiLanguage.Text("Aucun article associé à ce moyen.", "No items linked to this resource.")));
        var candidates = articles.Where(item => !characteristics.Any(record => GuidedSupplyNetwork.Id(record, "itemId") == item.Key))
            .Select(item => item.Value).OrderBy(ProductName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var add = new Button { Content = UiLanguage.Text("Associer un article", "Link an item"), IsEnabled = candidates.Length > 0 };
        group.Children.Add(add);
        add.Click += async (_, _) =>
        {
            var pick = UiLanguage.Attach(new ComboBox { ItemsSource = candidates.Select(ProductName).ToArray() }, ComboBox.HeaderProperty, "Article du catalogue", "Catalogue item");
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiBusinessLanguageCatalog.Format("Associer un article · {0}", "Link an item · {0}", SiteName(resource)),
                Content = pick, PrimaryButtonText = UiLanguage.Text("Associer", "Link"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false };
            pick.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = pick.SelectedIndex >= 0;
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                !IsWithin(host, Fields) || pick.SelectedIndex < 0 || resource.Document != instance.Root.Document)
                return;
            var item = candidates[pick.SelectedIndex];
            if (item.Document != resource.Document || GuidedSupplyNetwork.Id(item) is not int id ||
                Characteristics().Any(record => GuidedSupplyNetwork.Id(record, "itemId") == id))
                return;
            TransportCollection(chain, "transportCharacteristics").Add(new XElement("transportCharacteristic",
                new XAttribute("itemId", id), new XAttribute("transportResourceId", resourceId)));
            Changed(UiTransportPurchasingObjectiveCatalog.Format("Article associé · {0}", "Item linked · {0}", ProductName(item)));
            refresh();
        };
        return InspectorCard(group);
    }

    private FrameworkElement TransportSeries(XElement chain, XElement owner, FrameworkElement host)
    {
        var groups = new StackPanel { Spacing = 8 };
        if (document is not { } instance || GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon ||
            horizon is <= 0 or > 10_000)
            return groups;

        var isArticle = owner.Name == "transportCharacteristic";
        var resource = isArticle ? GuidedSupplyNetwork.Records(chain, "transportResources").FirstOrDefault(record =>
            GuidedSupplyNetwork.Id(record) == GuidedSupplyNetwork.Id(owner, "transportResourceId")) : owner;
        var capacity = new StackPanel { Spacing = 6, Children = { SiteSectionTitle(UiLanguage.Text("Capacités", "Capacities"), Symbol.List) } };
        var costs = new StackPanel { Spacing = 6, Children = { SiteSectionTitle(UiLanguage.Text("Coûts", "Costs"), Symbol.Calculator) } };
        groups.Children.Add(InspectorCard(capacity));
        groups.Children.Add(InspectorCard(costs));
        Add(capacity, "capacityConstraint", isArticle ? UiLanguage.Text("Plafond propre à l’article", "Item-specific capacity limit") : UiLanguage.Text("Capacité globale régulière", "Regular aggregate capacity"));
        Add(capacity, "additionalCapacity", UiLanguage.Text("Capacité supplémentaire", "Additional capacity"), () => owner.Element("capacityConstraint") is not null,
            UiLanguage.Text("Définissez d’abord la capacité régulière.", "Set the regular capacity first."));
        Add(costs, "additionalCapacityCost", UiLanguage.Text("Coût de la capacité supplémentaire", "Additional capacity cost"), () => owner.Element("additionalCapacity") is not null,
            UiLanguage.Text("Définissez d’abord la capacité supplémentaire.", "Set the additional capacity first."));
        if (isArticle)
        {
            bool HasCapacity() => owner.Element("capacityConstraint") is not null || resource?.Element("capacityConstraint") is not null;
            Add(capacity, "unitCapacityConsumption", UiLanguage.Text("Consommation unitaire de capacité", "Capacity usage per unit"), HasCapacity,
                UiLanguage.Text("Définissez un plafond pour cet article ou son moyen de transport.", "Set a capacity limit for this item or its transport resource."));
            Add(capacity, "setupTime", UiLanguage.Text("Temps de préparation", "Setup time"), HasCapacity,
                UiLanguage.Text("Définissez un plafond pour cet article ou son moyen de transport.", "Set a capacity limit for this item or its transport resource."));
            Add(costs, "unitUsageCost", UiLanguage.Text("Coût unitaire de transport", "Transport cost per unit"));
            Add(costs, "fixedSetupCost", UiLanguage.Text("Coût fixe de préparation", "Fixed setup cost"));
        }
        else
            Add(costs, "fixedUsageCost", UiLanguage.Text("Coût fixe d’utilisation", "Fixed usage cost"));
        return groups;

        void Add(Panel group, string member, string label, Func<bool>? canEdit = null, string hint = "")
        {
            group.Children.Add(CreatePeriodSeries(instance, horizon, () =>
                !busy && document == instance && IsWithin(host, Fields) &&
                GuidedSupplyNetwork.Id(chain, "planningHorizon") == horizon, owner, member, label, canEdit, hint));
        }
    }
}
