using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task CreateCatalogArticle(XElement chain)
    {
        if (busy || document is not { } target || chain.Document != target.Root.Document)
            return;
        var name = UiLanguage.Attach(new TextBox { PlaceholderText = "Ex. Kit Atlas" }, TextBox.HeaderProperty, "Nom de l’article", "Item name");
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                PlanningBanner(Symbol.List, "Nouvel article", "Ajoutez l’article au catalogue avant de l’utiliser dans une nomenclature ou un site."),
                name
            }
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiLanguage.Text("Ajouter un article", "Add an item"), Content = body,
            PrimaryButtonText = UiLanguage.Text("Ajouter", "Add"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
            DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = false
        };
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy ||
            !ReferenceEquals(document, target) || string.IsNullOrWhiteSpace(name.Text))
            return;

        if (target.Members(chain).FirstOrDefault(member => !member.IsAttribute && member.Name == "items") is not GuidedMember collection)
            return;
        var items = chain.Element("items") ?? target.AddChild(chain, collection);
        if (target.Members(items).FirstOrDefault(member => !member.IsAttribute && member.Name == "item") is not GuidedMember itemMember)
            return;
        var ids = items.Elements("item").Select(item => GuidedSupplyNetwork.Id(item)).OfType<int>().ToHashSet();
        var id = 1;
        while (ids.Contains(id))
            id++;
        var article = target.AddChild(items, itemMember);
        article.SetAttributeValue("id", id);
        article.SetAttributeValue("name", name.Text.Trim());
        article.SetAttributeValue("billOfMaterialsLevel", 0);
        selectedProduct = article;
        Changed($"Ajout · {name.Text.Trim()}");
        OpenSheet(1);
    }

    private async Task CreateDistributionCenter()
    {
        if (busy || document is not { } target)
            return;
        var name = UiLanguage.Attach(new TextBox { PlaceholderText = "Ex. Dépôt Paris" }, TextBox.HeaderProperty, "Nom du centre", "Centre name");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiLanguage.Text("Ajouter un centre de distribution", "Add a distribution centre"), Content = name,
            PrimaryButtonText = UiLanguage.Text("Ajouter", "Add"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
            DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = false
        };
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy ||
            !ReferenceEquals(document, target) || string.IsNullOrWhiteSpace(name.Text))
            return;
        var center = GuidedNetworkEdits.AddSite(target, SiteKind.DistributionCenter, name.Text, null, null);
        Changed($"Ajout · {name.Text.Trim()}");
        Open(center);
    }
}

