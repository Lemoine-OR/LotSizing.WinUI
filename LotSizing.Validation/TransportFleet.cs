using System.Globalization;
using System.Xml.Linq;

namespace LotSizing.Validation;

public sealed record FleetWarehouse(SiteKind Kind, int Id);
public sealed record FleetAllocation(FleetWarehouse Warehouse, int Count);
public sealed record FleetMovement(FleetWarehouse Origin, FleetWarehouse Destination, int Duration, decimal? CostPerVehicle = null);
public sealed record TransportFleet(int VehicleCount, decimal CapacityPerVehicle,
    FleetAllocation[] InitialAllocation, FleetMovement[] EmptyMovements)
{
    public static bool TryRead(XElement resource, out TransportFleet? fleet)
    {
        fleet = null;
        var nodes = resource.Elements("physicalFleet").Take(2).ToArray();
        if (nodes.Length == 0)
            return true;
        if (nodes.Length != 1)
            return false;
        var data = nodes[0];
        try
        {
            fleet = new((int)data.Attribute("vehicleCount")!, (decimal)data.Attribute("capacityPerVehicle")!,
                (data.Element("initialAllocation")?.Elements("allocation") ?? []).Select(row =>
                    new FleetAllocation(Reference(row.Element("warehouse")!), (int)row.Attribute("count")!)).ToArray(),
                (data.Element("emptyMovements")?.Elements("movement") ?? []).Select(row =>
                    new FleetMovement(Reference(row.Element("origin")!), Reference(row.Element("destination")!),
                        (int)row.Attribute("duration")!, (decimal?)row.Attribute("costPerVehicle"))).ToArray());
            return true;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        {
            return false;
        }
    }

    public void Save(XElement resource)
    {
        var fleet = new XElement("physicalFleet", new XAttribute("vehicleCount", VehicleCount),
            new XAttribute("capacityPerVehicle", CapacityPerVehicle),
            new XElement("initialAllocation", InitialAllocation.Select(row => new XElement("allocation",
                new XAttribute("count", row.Count), Reference("warehouse", row.Warehouse)))),
            new XElement("emptyMovements", EmptyMovements.Select(row => new XElement("movement",
                new XAttribute("duration", row.Duration),
                row.CostPerVehicle is decimal cost ? new XAttribute("costPerVehicle", cost) : null, Reference("origin", row.Origin), Reference("destination", row.Destination)))));
        Remove(resource);
        resource.Add(fleet);
    }

    public static void Remove(XElement resource) => resource.Elements("physicalFleet").Remove();

    private static FleetWarehouse Reference(XElement? element)
    {
        var kind = (string?)element?.Attribute("kind") switch
        {
            "plantWarehouse" => SiteKind.PlantWarehouse,
            "standaloneWarehouse" => SiteKind.StandaloneWarehouse,
            _ => throw new FormatException("Type d’entrepôt invalide.")
        };
        return new(kind, (int)element!.Attribute("id")!);
    }

    private static XElement Reference(string element, FleetWarehouse warehouse) => new(element,
        new XAttribute("kind", warehouse.Kind == SiteKind.PlantWarehouse ? "plantWarehouse" : "standaloneWarehouse"),
        new XAttribute("id", warehouse.Id));

    public static FleetWarehouse? Warehouse(SupplySite site) =>
        (site.Kind is SiteKind.PlantWarehouse or SiteKind.StandaloneWarehouse) &&
        GuidedSupplyNetwork.Id(site.Owner) is int id ? new(site.Kind, id) : null;

    public string? Check(IReadOnlySet<FleetWarehouse> warehouses)
    {
        if (VehicleCount <= 0 || CapacityPerVehicle <= 0)
            return "Renseignez un nombre de véhicules et une capacité unitaire strictement positifs.";

        var assigned = new HashSet<FleetWarehouse>();
        long total = 0;
        foreach (var allocation in InitialAllocation)
        {
            if (allocation is null || allocation.Warehouse is null || !warehouses.Contains(allocation.Warehouse) ||
                allocation.Count <= 0 || !assigned.Add(allocation.Warehouse))
                return "La répartition initiale doit utiliser des entrepôts existants, une seule fois par entrepôt.";
            total += allocation.Count;
        }
        if (total != VehicleCount)
            return $"La répartition initiale totalise {total} véhicule(s) sur {VehicleCount}.";

        var routes = new HashSet<(FleetWarehouse, FleetWarehouse)>();
        foreach (var movement in EmptyMovements)
        {
            if (movement?.CostPerVehicle < 0)
                return "Le coût par véhicule d’un trajet à vide doit être positif ou nul.";
            if (movement is null || movement.Origin is null || movement.Destination is null || movement.Origin == movement.Destination ||
                !warehouses.Contains(movement.Origin) || !warehouses.Contains(movement.Destination) ||
                movement.Duration <= 0 || !routes.Add((movement.Origin, movement.Destination)))
                return "Chaque déplacement à vide doit relier deux entrepôts distincts, avec une durée positive et sans doublon.";
        }
        return null;
    }

    internal static IEnumerable<ValidationMessage> Validate(XElement root)
    {
        if (root.Element("supplyChain") is not XElement chain)
            yield break;

        var warehouses = GuidedSupplyNetwork.From(root).Sites.Select(Warehouse).OfType<FleetWarehouse>()
            .GroupBy(warehouse => warehouse).Where(group => group.Count() == 1).Select(group => group.Key).ToHashSet();
        var index = 0;
        foreach (var resource in GuidedSupplyNetwork.Records(chain, "transportResources"))
        {
            var problem = TryRead(resource, out var fleet) ? fleet?.Check(warehouses) : "Les données de flotte sont illisibles.";
            if (problem is not null)
                yield return new(true, "Erreur", "FLOTTE", $"supplyChain.transportResources[{index.ToString(CultureInfo.InvariantCulture)}]", problem);
            index++;
        }
    }
}
