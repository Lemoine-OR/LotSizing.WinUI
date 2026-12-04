using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private bool OpenHorizonDestination(XElement collection)
    {
        if (document is null || collection.Parent != document.Root.Element("supplyChain") ||
            collection.Parent is not { } chain)
            return false;

        switch (collection.Name.LocalName)
        {
            case "items":
                OpenSheet(1);
                break;
            case "componentRequirements":
                OpenHorizonWorkspace(1, () => RenderProductCatalog(chain, focusBom: true));
                break;
            case "distributionCenters":
                OpenSheet(2);
                break;
            case "plants":
                OpenSheet(3);
                break;
            case "standaloneWarehouses":
            case "inventories":
                OpenHorizonWorkspace(3, () => RenderHorizonWarehouses(chain, collection.Name == "standaloneWarehouses"));
                break;
            case "productionRoutings":
                OpenHorizonWorkspace(3, () => RenderHorizonProduction(chain, "Gammes de production", "Production routings", false, false));
                break;
            case "productionCharacteristics":
                OpenHorizonWorkspace(3, () => RenderHorizonProduction(chain, "Paramètres de production", "Production settings", true, false));
                break;
            case "productionSetupFamilies":
            case "productionSetupFamilyTimes":
                OpenHorizonWorkspace(3, () => RenderHorizonProduction(chain, Label(collection.Name),
                    collection.Name == "productionSetupFamilies" ? "Setup families" : "Setup times", true, true));
                break;
            case "transportLanes":
                OpenSheet(4);
                break;
            case "transportAssignments":
                OpenHorizonWorkspace(4, () => RenderTransport(chain, initialTab: 1));
                break;
            case "transportResources":
                OpenHorizonWorkspace(4, () => RenderTransportPool(chain));
                break;
            case "transportCharacteristics":
                OpenHorizonWorkspace(4, () => RenderTransport(chain, initialTab: 2));
                break;
            case "suppliers":
            case "supplierDeliveries":
                SetSheet(5);
                Open(collection);
                break;
            case "objectivePolicy":
            case "periodicOperatingExpenditureBudget":
            case "cashFlowPolicy":
                SetSheet(6);
                Open(collection);
                break;
            default:
                return false;
        }

        // Revenir au calendrier sans imposer un détour par la carte du modèle.
        var back = new Button { Content = BilingualCommand(Symbol.Back, "Horizon et paramètres", "Horizon and settings") };
        back.Click += (_, _) =>
        {
            if (!busy && chain.Document == document?.Root.Document)
            {
                SetSheet(0);
                Open(chain);
            }
        };
        Fields.Children.Insert(0, back);
        return true;
    }

    private void OpenHorizonWorkspace(int sheet, Action render)
    {
        SetDiagramMode(false);
        SetSheet(sheet);
        FitWorkbookContent(sheet == 3);
        current = null;
        fields.Clear();
        Fields.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        Location.ContextFlyout = null;
        UiCaptions.Attach(Location, TextBlock.TextProperty, Workbook[sheet].Title);
        BackButton.IsEnabled = false;
        UpdateHistoryButtons();
        render();
        FieldsScroll.ChangeView(0, 0, null, true);
    }

    private void RenderHorizonWarehouses(XElement chain, bool standaloneOnly)
    {
        var title = standaloneOnly ? "Entrepôts autonomes" : "Stocks par entrepôt";
        var englishTitle = standaloneOnly ? "Standalone warehouses" : "Inventory by warehouse";
        var standalone = GuidedSupplyNetwork.Records(chain, "standaloneWarehouses")
            .Select(site => (Warehouse: site, Owner: site, Kind: SiteKind.StandaloneWarehouse));
        var attached = GuidedSupplyNetwork.Records(chain, "plants")
            .Where(plant => plant.Element("warehouse") is not null)
            .Select(plant => (Warehouse: plant.Element("warehouse")!, Owner: plant, Kind: SiteKind.PlantWarehouse));
        var sites = standaloneOnly ? standalone : standalone.Concat(attached);
        RenderHorizonDirectory(title, englishTitle, Symbol.MapPin,
            "Ouvrez un entrepôt pour gérer les articles stockés, les capacités et les coûts.",
            "Open a warehouse to manage stocked items, capacity and costs.",
            sites.OrderBy(site => SiteName(site.Warehouse), StringComparer.CurrentCultureIgnoreCase).Select(site =>
            {
                var name = SiteName(site.Warehouse);
                var kind = site.Kind == SiteKind.StandaloneWarehouse ? "standaloneWarehouse" : "plantWarehouse";
                var count = GuidedSupplyNetwork.Id(site.Owner) is int id
                    ? GuidedSupplyNetwork.Records(chain, "inventories").Count(stock => IsStockWarehouse(stock, kind, id)) : 0;
                var detail = site.Kind == SiteKind.PlantWarehouse ? $"Entrepôt de {SiteName(site.Owner)}" : "Entrepôt autonome";
                var englishDetail = site.Kind == SiteKind.PlantWarehouse ? $"Warehouse at {SiteName(site.Owner)}" : "Standalone warehouse";
                return new HorizonEntry(name, detail, englishDetail, $"{count} article(s) stocké(s)", $"{count} stocked item(s)",
                    () => SiteIllustration(site.Kind, 38), () => Open(site.Warehouse));
            }));
    }

    private void RenderHorizonProduction(XElement chain, string title, string englishTitle, bool byWorkCenter, bool preparation)
    {
        var plants = GuidedSupplyNetwork.Records(chain, "plants").ToArray();
        var rows = new List<HorizonEntry>();
        foreach (var plant in plants.OrderBy(SiteName, StringComparer.CurrentCultureIgnoreCase))
        {
            if (!byWorkCenter)
            {
                var routes = GuidedSupplyNetwork.Records(chain, "productionRoutings")
                    .Count(route => GuidedSupplyNetwork.Id(route, "plantId") == GuidedSupplyNetwork.Id(plant));
                rows.Add(new HorizonEntry(SiteName(plant), "Articles fabriqués et gammes", "Manufactured items and routings",
                    $"{routes} gamme(s)", $"{routes} routing(s)",
                    () => SiteIllustration(SiteKind.Plant, 38), () =>
                    {
                        inspectedPlantArticle = null;
                        expandedRouteGraph = null;
                        targetedRouteOperation = null;
                        plantRoutingPanelExpanded = true;
                        Open(plant);
                    }));
                continue;
            }

            foreach (var center in GuidedSupplyNetwork.Records(plant, "workCenters").OrderBy(SiteName, StringComparer.CurrentCultureIgnoreCase))
            {
                rows.Add(new HorizonEntry(SiteName(center), SiteName(plant), SiteName(plant),
                    preparation ? "Réglages avancés" : "Gammes et paramètres",
                    preparation ? "Advanced settings" : "Routings and settings",
                    () => new SymbolIcon(WorkCenterSymbol(center)) { Foreground = Brush(42, 122, 179) }, () =>
                    {
                        Open(plant);
                        workCenterSection = preparation ? 3 : 2;
                        plantDiagramExpanded = true;
                        Render(restoredWorkCenter: center);
                    }));
            }
        }

        RenderHorizonDirectory(title, englishTitle, Symbol.Setting,
            byWorkCenter ? "Choisissez un poste de charge pour ouvrir ses réglages dans la fiche usine."
                : "Choisissez une usine pour gérer les gammes de ses articles fabriqués.",
            byWorkCenter ? "Choose a work centre to open its settings in the plant record."
                : "Choose a plant to manage routings for its manufactured items.", rows);
    }

    private sealed record HorizonEntry(string Name, string Context, string EnglishContext, string Detail, string EnglishDetail,
        Func<FrameworkElement> Icon, Action Open);

    private void RenderHorizonDirectory(string title, string englishTitle, Symbol icon,
        string description, string englishDescription, IEnumerable<HorizonEntry> entries)
    {
        var source = entries.ToArray();
        UiLanguage.Attach(Location, TextBlock.TextProperty, title, englishTitle);
        Fields.Children.Add(BilingualBanner(icon, title, englishTitle, description, englishDescription));
        var search = UiLanguage.Attach(new TextBox { MaxWidth = 390, HorizontalAlignment = HorizontalAlignment.Stretch },
            TextBox.PlaceholderTextProperty, "Rechercher par nom ou par site", "Search by name or site");
        UiLanguage.Attach(search, AutomationProperties.NameProperty, $"Rechercher dans {title}", $"Search {englishTitle}");
        var results = new StackPanel { Spacing = 6 };
        Fields.Children.Add(InspectorCard(new StackPanel { Spacing = 10, Children = { search, results } }));
        search.TextChanged += (_, _) => Draw();
        Draw();

        void Draw()
        {
            var query = search.Text.Trim();
            results.Children.Clear();
            foreach (var entry in source.Where(row => row.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                row.Context.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                row.EnglishContext.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            {
                var button = BilingualRow(entry.Icon(), entry.Name, entry.Name, entry.Context, entry.EnglishContext,
                    entry.Detail, entry.EnglishDetail);
                button.Click += (_, _) => { if (!busy) entry.Open(); };
                results.Children.Add(button);
            }
            if (results.Children.Count == 0)
                results.Children.Add(MetadataText("Aucune fiche correspondante.", "No matching records."));
        }
    }
}
