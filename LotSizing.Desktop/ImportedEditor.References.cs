using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private static bool WarehouseReference(XElement record) =>
        record.Name.LocalName is "warehouse" or "origin" or "destination" &&
        record.Attribute("kind") is not null && record.Attribute("id") is not null;

    private ComboBox? ReferencePicker(XObject target)
    {
        if (target is not XAttribute attribute || attribute.Parent is not { } reference ||
            document is not { } instance || instance.Root.Element("supplyChain") is not { } chain)
            return null;

        if (reference.Name == "transportAssignment" && attribute.Name.LocalName is "laneId" or "transportResourceId")
        {
            var isLane = attribute.Name == "laneId";
            var otherName = isLane ? "transportResourceId" : "laneId";
            var other = GuidedSupplyNetwork.Id(reference, otherName);
            var occupied = GuidedSupplyNetwork.Records(chain, "transportAssignments")
                .Where(row => row != reference && GuidedSupplyNetwork.Id(row, otherName) == other)
                .Select(row => GuidedSupplyNetwork.Id(row, attribute.Name)).ToHashSet();
            var sites = isLane ? GuidedSupplyNetwork.From(instance.Root).Sites.ToArray() : [];
            string LaneName(XElement lane) =>
                string.Join(" → ", new[] { "origin", "destination" }.Select(end =>
                    sites.FirstOrDefault(site => Same(site, lane.Element(end))) is { } site ? NetworkDiagram.Name(site) : "—"));
            var choices = GuidedSupplyNetwork.Records(chain, isLane ? "transportLanes" : "transportResources")
                .GroupBy(candidate => GuidedSupplyNetwork.Id(candidate)).Where(group => group.Key is > 0 && group.Count() == 1 && !occupied.Contains(group.Key))
                .Select(group => group.Single()).ToArray();
            return Choose(isLane ? "Liaison" : "Moyen de transport",
                choices, candidate => isLane ? LaneName(candidate) : SiteName(candidate),
                candidate => isLane ? new SymbolIcon(Symbol.Link) : TransportVisual.Icon(candidate, 24),
                candidate => GuidedSupplyNetwork.Id(candidate) == GuidedSupplyNetwork.Id(reference, attribute.Name),
                candidate => reference.SetAttributeValue(attribute.Name, GuidedSupplyNetwork.Id(candidate)), isLane ? "Lane" : "Transport resource");
        }

        if (WarehouseReference(reference) && attribute.Name.LocalName is "kind" or "id")
        {
            var owner = reference.Parent;
            var label = reference.Name.LocalName switch
            {
                "origin" => "Entrepôt d’origine", "destination" => "Entrepôt de destination", _ => "Entrepôt"
            };
            var sites = GuidedSupplyNetwork.From(instance.Root).Sites
                .Where(site => site.Kind is SiteKind.PlantWarehouse or SiteKind.StandaloneWarehouse && GuidedSupplyNetwork.Id(site.Owner) is > 0)
                .GroupBy(site => (site.Kind, GuidedSupplyNetwork.Id(site.Owner)))
                .Where(group => group.Count() == 1).Select(group => group.Single())
                .Where(site => Available(site)).OrderBy(NetworkDiagram.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            return Choose(label, sites, NetworkDiagram.Name, site => new Viewbox
            {
                Width = 24, Height = 24, Child = NetworkDiagram.Illustration(site.Kind)
            }, site => Same(site, reference), site =>
            {
                reference.SetAttributeValue("kind", Kind(site));
                reference.SetAttributeValue("id", GuidedSupplyNetwork.Id(site.Owner));
            });

            bool Available(SupplySite site)
            {
                if (owner is null)
                    return true;
                if (reference.Name.LocalName is "origin" or "destination")
                {
                    var opposite = owner.Element(reference.Name == "origin" ? "destination" : "origin");
                    if (Same(site, opposite))
                        return false;
                    var duplicates = owner.Parent?.Elements(owner.Name).Where(row => row != owner) ?? [];
                    return !duplicates.Any(row => Same(site, row.Element(reference.Name)) &&
                        SameReference(opposite, row.Element(opposite?.Name ?? "warehouse")));
                }
                var article = GuidedSupplyNetwork.Id(owner, "itemId");
                if (owner.Name == "inventory" && !Same(site, reference) &&
                    new[] { "supplierDeliveries", "distributionCenterSourcings" }
                        .SelectMany(collection => GuidedSupplyNetwork.Records(chain, collection))
                        .Any(row => GuidedSupplyNetwork.Id(row, "itemId") == article && SameReference(reference, row.Element("warehouse"))))
                    return false;
                if (owner.Name.LocalName is "supplierDelivery" or "distributionCenterSourcing" &&
                    !GuidedSupplyNetwork.Records(chain, "inventories").Any(stock =>
                        GuidedSupplyNetwork.Id(stock, "itemId") == article && Same(site, stock.Element("warehouse"))))
                    return false;
                var association = owner.Name == "supplierDelivery" ? "supplierId" : "distributionCenterId";
                return owner.Name.LocalName is not ("inventory" or "supplierDelivery" or "distributionCenterSourcing") ||
                    !(owner.Parent?.Elements(owner.Name).Any(row => row != owner && GuidedSupplyNetwork.Id(row, "itemId") == article &&
                        GuidedSupplyNetwork.Id(row, association) == GuidedSupplyNetwork.Id(owner, association) &&
                        Same(site, row.Element("warehouse"))) ?? false);
            }
        }

        if (reference.Attribute("workCenterId") is not null && attribute.Name.LocalName is "plantId" or "workCenterId")
        {
            var plantId = GuidedSupplyNetwork.Id(reference, "plantId");
            var route = reference.Ancestors("productionRouting").FirstOrDefault();
            var scope = route is null ? plantId : GuidedSupplyNetwork.Id(route, "plantId");
            var plants = GuidedSupplyNetwork.Records(chain, "plants").Where(plant => GuidedSupplyNetwork.Id(plant) is > 0)
                .GroupBy(plant => GuidedSupplyNetwork.Id(plant)).Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
            var onlyThisPlant = route is not null || plants.Any(plant => GuidedSupplyNetwork.Id(plant) == scope);
            var choices = plants.Where(plant => !onlyThisPlant || GuidedSupplyNetwork.Id(plant) == scope)
                .SelectMany(plant => GuidedSupplyNetwork.Records(plant, "workCenters").Where(center => GuidedSupplyNetwork.Id(center) is > 0)
                    .GroupBy(center => GuidedSupplyNetwork.Id(center)).Where(group => group.Count() == 1)
                    .Select(group => (Plant: plant, Center: group.Single())))
                .Where(choice => WorkCenterAvailable(choice.Plant, choice.Center))
                .OrderBy(choice => SiteName(choice.Center), StringComparer.CurrentCultureIgnoreCase).ToArray();
            return Choose("Poste de charge", choices, choice => SiteName(choice.Center) + " · " + SiteName(choice.Plant),
                choice => new SymbolIcon(WorkCenterSymbol(choice.Center)),
                choice => GuidedSupplyNetwork.Id(choice.Plant) == plantId &&
                    GuidedSupplyNetwork.Id(choice.Center) == GuidedSupplyNetwork.Id(reference, "workCenterId"),
                choice =>
                {
                    reference.SetAttributeValue("plantId", GuidedSupplyNetwork.Id(choice.Plant));
                    reference.SetAttributeValue("workCenterId", GuidedSupplyNetwork.Id(choice.Center));
                });

            bool WorkCenterAvailable(XElement plant, XElement center)
            {
                var owner = reference.Parent;
                var plantKey = GuidedSupplyNetwork.Id(plant);
                var centerKey = GuidedSupplyNetwork.Id(center);
                bool MatchesCenter(XElement? candidate) => GuidedSupplyNetwork.Id(candidate, "plantId") == plantKey &&
                    GuidedSupplyNetwork.Id(candidate, "workCenterId") == centerKey;
                if (owner?.Name == "productionCharacteristic")
                {
                    return !GuidedSupplyNetwork.Records(chain, "productionCharacteristics").Any(row => row != owner &&
                        GuidedSupplyNetwork.Id(row, "itemId") == GuidedSupplyNetwork.Id(owner, "itemId") && MatchesCenter(row.Element("workCenter")));
                }
                if (owner?.Name != "productionSetupFamily")
                    return true;
                var members = owner.Element("memberItemIds")?.Elements("itemId").Select(item => int.TryParse(item.Value, out var id) ? (int?)id : null).ToArray() ?? [];
                return members.All(item => GuidedSupplyNetwork.Records(chain, "productionRoutings").Any(routing =>
                    GuidedSupplyNetwork.Id(routing, "itemId") == item &&
                    routing.Element("workCenters")?.Elements("workCenterReference").Any(MatchesCenter) == true));
            }
        }
        return null;

        ComboBox Choose<T>(string label, T[] choices, Func<T, string> name, Func<T, FrameworkElement> icon,
            Func<T, bool> selected, Action<T> apply, string? englishLabel = null)
        {
            var picker = new ComboBox
            {
                Header = label, HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEditable = false, IsEnabled = choices.Length > 0, MaxDropDownHeight = 350
            };
            UiLanguage.Attach(picker, ComboBox.PlaceholderTextProperty,
                choices.Length == 0 ? "Aucun choix compatible" : "Choisir dans la liste",
                choices.Length == 0 ? "No compatible choice" : "Select from the list");
            if (englishLabel is not null)
            {
                UiLanguage.Attach(picker, ComboBox.HeaderProperty, label, englishLabel);
                UiLanguage.Attach(picker, AutomationProperties.NameProperty, label, englishLabel);
            }
            foreach (var choice in choices)
            {
                AddReferenceOption(picker, name(choice), icon(choice));
            }
            picker.SelectedIndex = Array.FindIndex(choices, choice => selected(choice));
            picker.SelectionChanged += (_, _) =>
            {
                if (busy || picker.SelectedIndex < 0 || instance != document || reference.Document != instance.Root.Document)
                    return;
                apply(choices[picker.SelectedIndex]);
                Changed($"Modification · {label}");
                Render();
            };
            return picker;
        }
    }

    private static void FillWarehouseOptions(ComboBox picker, IEnumerable<SupplySite> sites)
    {
        picker.Items.Clear();
        foreach (var site in sites)
            AddReferenceOption(picker, NetworkDiagram.Name(site), SiteIllustration(site.Kind, 24));
    }

    private static void AddReferenceOption(ComboBox picker, string name, FrameworkElement icon)
    {
        var option = new ComboBoxItem { Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { icon, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } }
        } };
        AutomationProperties.SetName(option, name);
        picker.Items.Add(option);
    }

    private static string Kind(SupplySite site) => site.Kind == SiteKind.PlantWarehouse ? "plantWarehouse" : "standaloneWarehouse";
    private static bool Same(SupplySite site, XElement? reference) =>
        reference is not null && (string?)reference.Attribute("kind") == Kind(site) &&
        GuidedSupplyNetwork.Id(reference) == GuidedSupplyNetwork.Id(site.Owner);

    private static bool SameReference(XElement? left, XElement? right) => left is not null && right is not null &&
        (string?)left.Attribute("kind") == (string?)right.Attribute("kind") &&
        GuidedSupplyNetwork.Id(left) == GuidedSupplyNetwork.Id(right);
}
