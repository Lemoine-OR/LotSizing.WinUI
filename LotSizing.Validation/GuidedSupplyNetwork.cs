using System.Globalization;
using System.Xml.Linq;

namespace LotSizing.Validation;

/// <summary>Projects the instance's declared physical links without fabricating connections.</summary>
public sealed record GuidedSupplyNetwork(
    IReadOnlyList<SupplySite> Sites, IReadOnlyList<SupplyFlow> Flows, IReadOnlyList<UnresolvedSupplyRecord> Unresolved)
{
    public static GuidedSupplyNetwork From(XElement root)
    {
        var sites = new List<SupplySite>();
        var flows = new List<SupplyFlow>();
        var unresolved = new List<UnresolvedSupplyRecord>();
        if (root.Element("supplyChain") is not XElement chain)
            return new(sites, flows, unresolved);

        foreach (var supplier in Records(chain, "suppliers"))
            sites.Add(new(SiteKind.Supplier, supplier, supplier, []));
        foreach (var plant in Records(chain, "plants"))
        {
            sites.Add(new(SiteKind.Plant, plant, plant, []));
            if (plant.Element("warehouse") is XElement warehouse)
                sites.Add(new(SiteKind.PlantWarehouse, warehouse, plant, []));
        }
        foreach (var warehouse in Records(chain, "standaloneWarehouses"))
            sites.Add(new(SiteKind.StandaloneWarehouse, warehouse, warehouse, []));
        foreach (var center in Records(chain, "distributionCenters"))
        {
            var id = Id(center);
            var unique = id.HasValue && Records(chain, "distributionCenters").Count(record => Id(record) == id) == 1;
            var demands = unique ? Records(chain, "demands").Where(demand => Id(demand, "distributionCenterId") == id).ToArray() : [];
            sites.Add(new(SiteKind.DistributionCenter, center, center, demands));
        }

        foreach (var site in sites.Where(site => site.Kind == SiteKind.PlantWarehouse))
        {
            var owner = sites.Single(candidate => candidate.Record == site.Owner);
            flows.Add(new(FlowKind.Ownership, owner, site, site.Record));
        }

        foreach (var demand in Records(chain, "demands"))
        {
            if (Find(SiteKind.DistributionCenter, Id(demand, "distributionCenterId")) is null)
                unresolved.Add(new("Demande sans centre de distribution identifiable", demand));
        }

        foreach (var sale in Records(chain, "salesOptions"))
        {
            if (Find(SiteKind.DistributionCenter, Id(sale, "distributionCenterId")) is null)
                unresolved.Add(new("Option de vente sans centre de distribution identifiable", sale));
        }

        foreach (var delivery in Records(chain, "supplierDeliveries"))
            Connect(FlowKind.SupplierDelivery, Find(SiteKind.Supplier, Id(delivery, "supplierId")),
                Warehouse(delivery.Element("warehouse")), delivery);
        foreach (var sourcing in Records(chain, "distributionCenterSourcings"))
            Connect(FlowKind.DistributionSourcing, Warehouse(sourcing.Element("warehouse")),
                Find(SiteKind.DistributionCenter, Id(sourcing, "distributionCenterId")), sourcing);
        foreach (var lane in Records(chain, "transportLanes"))
            Connect(FlowKind.TransportLane, Warehouse(lane.Element("origin")), Warehouse(lane.Element("destination")), lane);
        foreach (var lane in Records(chain, "transportResources").SelectMany(resource => Records(resource, "lanes")))
            Connect(FlowKind.TransportLane, Warehouse(lane.Element("origin")), Warehouse(lane.Element("destination")), lane);
        foreach (var stream in Records(root, "closedLoopReturnStreams"))
            Connect(FlowKind.ReturnStream, Find(SiteKind.DistributionCenter, Id(stream, "distributionCenterId")),
                Warehouse(stream.Element("recoveryWarehouse")), stream);

        return new(sites, flows, unresolved);

        void Connect(FlowKind kind, SupplySite? source, SupplySite? target, XElement record)
        {
            if (source is not null && target is not null)
                flows.Add(new(kind, source, target, record));
            else
                unresolved.Add(new($"Extrémité introuvable · {FlowLabel(kind)}", record));
        }

        SupplySite? Find(SiteKind kind, int? id)
        {
            if (!id.HasValue)
                return null;
            var matches = sites.Where(site => site.Kind == kind && Id(site.Owner) == id).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        SupplySite? Warehouse(XElement? reference) => (string?)reference?.Attribute("kind") switch
        {
            "plantWarehouse" => Find(SiteKind.PlantWarehouse, Id(reference)),
            "standaloneWarehouse" => Find(SiteKind.StandaloneWarehouse, Id(reference)),
            _ => null
        };
    }

    public static IEnumerable<XElement> Records(XElement parent, XName collection)
    {
        var name = collection.LocalName;
        var record = name switch
        {
            "lanes" => "transportLane",
            "supplierDeliveries" => "supplierDelivery",
            "inventories" => "inventory",
            "productionSetupFamilies" => "productionSetupFamily",
            _ => name[..^1]
        };
        return parent.Element(collection)?.Elements(collection.Namespace + record) ?? [];
    }

    public static int? Id(XElement? element, XName? attribute = null) =>
        int.TryParse((string?)element?.Attribute(attribute ?? XName.Get("id")), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var id) ? id : null;

    public static string FlowLabel(FlowKind kind) => kind switch
    {
        FlowKind.Ownership => "Rattachement à l’usine",
        FlowKind.SupplierDelivery => "Livraison fournisseur",
        FlowKind.DistributionSourcing => "Approvisionnement du centre",
        FlowKind.TransportLane => "Liaison de transport",
        FlowKind.ReturnStream => "Flux de retour",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}

public enum SiteKind { Supplier, Plant, PlantWarehouse, StandaloneWarehouse, DistributionCenter }
public enum FlowKind { Ownership, SupplierDelivery, DistributionSourcing, TransportLane, ReturnStream }

public sealed record SupplySite(SiteKind Kind, XElement Record, XElement Owner, IReadOnlyList<XElement> Demands);
public sealed record SupplyFlow(FlowKind Kind, SupplySite Origin, SupplySite Destination, XElement Record);
public sealed record UnresolvedSupplyRecord(string Label, XElement Record);
