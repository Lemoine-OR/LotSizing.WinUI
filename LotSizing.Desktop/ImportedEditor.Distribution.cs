using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void RenderDistributionCenters(XElement chain, XElement? collection)
    {
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Centres de distribution", "Distribution centres");
        var centers = GuidedSupplyNetwork.Records(chain, "distributionCenters").ToArray();
        var demands = GuidedSupplyNetwork.Records(chain, "demands").ToLookup(record => GuidedSupplyNetwork.Id(record, "distributionCenterId"));
        var sources = GuidedSupplyNetwork.Records(chain, "distributionCenterSourcings")
            .ToLookup(record => GuidedSupplyNetwork.Id(record, "distributionCenterId"));
        var ids = centers.Where(center => GuidedSupplyNetwork.Id(center).HasValue)
            .GroupBy(center => GuidedSupplyNetwork.Id(center)).ToDictionary(group => group.Key!.Value, group => group.Count());

        var catalog = new StackPanel { Spacing = 10 };
        var control = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Contrôle multi-dépôts", "Cross-depot review");
        control.Click += (_, _) => { if (!busy) ShowDemandControl(chain); };
        catalog.Children.Add(control);
        foreach (var center in centers)
        {
            var id = GuidedSupplyNetwork.Id(center);
            var unique = id is > 0 && ids.GetValueOrDefault(id.Value) == 1;
            var count = unique ? demands[id].Count() : 0;
            var name = (string?)center.Attribute("name");
            var title = string.IsNullOrEmpty(name) ? "Centre sans nom" : name;
            var englishTitle = string.IsNullOrEmpty(name) ? "Unnamed centre" : name;

            var content = new Grid { ColumnSpacing = 12 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(NetworkDiagram.Illustration(SiteKind.DistributionCenter));
            var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 17, TextWrapping = TextWrapping.Wrap,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, title, englishTitle));
            var supplyCount = sources[id].Count();
            info.Children.Add(MetadataText(
                unique ? $"{count} série{(count == 1 ? "" : "s")} de demande · {supplyCount} liaison(s) d’approvisionnement"
                    : "Identifiant du centre à vérifier",
                unique ? $"{count} demand series · {supplyCount} supply link(s)" : "Check the centre identifier"));
            Grid.SetColumn(info, 1);
            content.Children.Add(info);
            var open = UiLanguage.Attach(new Button { VerticalAlignment = VerticalAlignment.Center }, ContentControl.ContentProperty, "Ouvrir la fiche", "Open details");
            UiLanguage.Attach(open, AutomationProperties.NameProperty, $"Ouvrir la fiche de {title}", $"Open details for {englishTitle}");
            open.Click += (_, _) => { if (!busy) Open(center); };
            Grid.SetColumn(open, 2);
            content.Children.Add(open);
            var card = InspectorCard(content);
            card.ContextFlyout = CreateSheetContextMenu(UiLanguage.Text(title, englishTitle),
                ("Ouvrir la fiche", Symbol.OpenFile, () => Open(center)),
                ("Contrôle multi-dépôts", Symbol.View, () => ShowDemandControl(chain)));
            catalog.Children.Add(card);
        }
        if (centers.Length == 0)
            catalog.Children.Add(MetadataText("Aucun centre de distribution dans cette instance.", "This instance has no distribution centres."));

        var create = new Button
        {
            Content = BilingualCommand(Symbol.Add, "Ajouter un centre de distribution", "Add a distribution centre"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        create.Click += async (_, _) => await CreateDistributionCenter();
        catalog.Children.Add(create);
        if (collection is not null && centers.Length > 0)
        {
            var manage = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Gérer les centres", "Manage centres");
            manage.Click += (_, _) => { if (!busy) Open(collection); };
            catalog.Children.Add(manage);
        }
        Fields.Children.Add(catalog);
        FieldsScroll.ChangeView(0, 0, null, true);
    }
}