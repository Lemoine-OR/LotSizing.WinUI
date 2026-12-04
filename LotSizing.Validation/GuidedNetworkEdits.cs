using System.Globalization;
using System.Xml.Linq;

namespace LotSizing.Validation;

public static class GuidedNetworkEdits
{
    public static IReadOnlyList<SiteKind> NewSiteKinds { get; } =
        [SiteKind.Supplier, SiteKind.Plant, SiteKind.StandaloneWarehouse, SiteKind.DistributionCenter];

    public static FlowOffer? Offer(XElement root, SupplySite origin, SupplySite destination)
    {
        if (ReferenceEquals(origin.Record, destination.Record) ||
            root.Element("supplyChain") is not XElement chain ||
            !HasUniqueId(chain, origin) || !HasUniqueId(chain, destination))
            return null;

        var fromWarehouse = Warehouse(origin);
        var toWarehouse = Warehouse(destination);
        if (fromWarehouse is not null && toWarehouse is not null)
        {
            if ((string?)chain.Attribute("transportFormatVersion") == "1" ||
                Records(chain, "transportResources").Any(resource => resource.Element("lanes") is not null) ||
                Records(chain, "transportLanes").Any(lane => Same(fromWarehouse, lane.Element("origin")) &&
                    Same(toWarehouse, lane.Element("destination"))))
                return null;
            return new(FlowKind.TransportLane, []);
        }

        var kind = origin.Kind == SiteKind.Supplier && toWarehouse is not null ? FlowKind.SupplierDelivery
            : destination.Kind == SiteKind.DistributionCenter && fromWarehouse is not null ? FlowKind.DistributionSourcing
            : origin.Kind == SiteKind.DistributionCenter && toWarehouse is not null ? FlowKind.ReturnStream : (FlowKind?)null;
        if (kind is null)
            return null;

        var warehouse = fromWarehouse ?? toWarehouse!;
        if (kind == FlowKind.ReturnStream && Horizon(chain) is not (> 0 and <= 10_000))
            return null;

        var inventory = Records(chain, "inventories")
            .Where(item => Same(warehouse, item.Element("warehouse")))
            .Select(item => Id(item, "itemId")).ToHashSet();
        var available = Records(chain, "items").Where(item => Id(item) is > 0).GroupBy(item => Id(item))
            .Where(group => group.Count() == 1 && inventory.Contains(group.Key))
            .Select(group => group.Single())
            .Where(item => kind switch
            {
                FlowKind.SupplierDelivery => !Records(chain, "supplierDeliveries").Any(record =>
                    Id(record, "supplierId") == Id(origin.Owner) && Id(record, "itemId") == Id(item) &&
                    Same(warehouse, record.Element("warehouse"))),
                FlowKind.DistributionSourcing => !Records(chain, "distributionCenterSourcings").Any(record =>
                    Id(record, "distributionCenterId") == Id(destination.Owner) && Id(record, "itemId") == Id(item) &&
                    Same(warehouse, record.Element("warehouse"))),
                _ => true
            }).ToArray();
        return available.Length == 0 ? null : new(kind.Value, available);
    }

    public static XElement AddSite(GuidedInstanceDocument document, SiteKind kind, string name, string? warehouse, string? workCenter)
    {
        if (!NewSiteKinds.Contains(kind) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Renseignez le nom du site.");
        if (kind == SiteKind.Plant && (string.IsNullOrWhiteSpace(warehouse) || string.IsNullOrWhiteSpace(workCenter)))
            throw new InvalidOperationException("Renseignez l’entrepôt et le premier poste de charge de l’usine.");

        var chain = document.Root.Element("supplyChain") ?? AddContainer(document, document.Root, "supplyChain");
        var (collection, record) = Collection(kind);
        var element = new XElement(record, new XAttribute("id", NextId(Records(chain, collection))), new XAttribute("name", name.Trim()));
        if (kind == SiteKind.Plant)
        {
            element.Add(new XElement("warehouse", new XAttribute("name", warehouse!.Trim())),
                new XElement("workCenters", new XElement("workCenter", new XAttribute("id", 1), new XAttribute("name", workCenter!.Trim()))));
        }
        (chain.Element(collection) ?? AddContainer(document, chain, collection)).Add(element);
        return element;
    }

    public static XElement AddWorkCenter(GuidedInstanceDocument document, XElement plant, string name, XElement? copyCapacitiesFrom = null)
    {
        if (!IsPlant(document.Root, plant) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Renseignez le nom du poste de charge de cette usine.");

        if (copyCapacitiesFrom is not null &&
            (copyCapacitiesFrom.Name != "workCenter" || copyCapacitiesFrom.Parent is null ||
                copyCapacitiesFrom.Parent != plant.Element("workCenters")))
            throw new InvalidOperationException("Le poste à dupliquer doit appartenir à cette usine.");

        if (copyCapacitiesFrom is not null && !CanCopyWorkCenterCapacities(document.Root, copyCapacitiesFrom))
            throw new InvalidOperationException("Les capacités du poste source doivent être cohérentes avec l’horizon.");

        var centers = plant.Element("workCenters") ?? AddContainer(document, plant, "workCenters");
        var reserved = document.Root.Descendants().Where(record =>
            Id(record, "plantId") == Id(plant) && record.Attribute("workCenterId") is not null)
            .Select(record => Id(record, "workCenterId"));
        var assigned = centers.Elements("workCenter").Select(center => Id(center)).Concat(reserved).ToHashSet();
        var id = 1;
        while (assigned.Contains(id))
            id++;
        var added = new XElement("workCenter", new XAttribute("id", id), new XAttribute("name", name.Trim()));
        if (copyCapacitiesFrom is not null)
            added.Add(copyCapacitiesFrom.Elements("capacityConstraint").Select(capacity => new XElement(capacity)));
        centers.Add(added);
        return added;
    }

    public static bool CanCopyWorkCenterCapacities(XElement root, XElement center)
    {
        var horizon = Horizon(root.Element("supplyChain") ?? root);
        var constraints = center.Elements("capacityConstraint").Take(2).ToArray();
        if (horizon is not (> 0) || constraints.Length != 1)
            return false;
        var periods = constraints[0].Elements("values").ToArray();
        return periods.Length == horizon.Value && periods.All(period => !period.HasElements &&
            double.TryParse(period.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
            double.IsFinite(value) && value >= 0);
    }

    public static string? WorkCenterRemovalProblem(XElement root, XElement plant, XElement center)
    {
        var centers = plant.Element("workCenters");
        if (!IsPlant(root, plant) || center.Name != "workCenter" || centers is null || center.Parent != centers)
            return "Ce poste de charge n’est plus présent dans l’usine.";
        if (centers.Elements("workCenter").Count() < 2)
            return "L’usine doit conserver au moins un poste de charge.";
        if (Id(plant) is int plantId && Id(center) is int centerId && root.Descendants().Any(record =>
            Id(record, "plantId") == plantId && Id(record, "workCenterId") == centerId))
            return "Ce poste de charge est utilisé par le modèle. Retirez d’abord ses références dans les données de production.";
        return null;
    }

    /// <summary>Lists unique articles that preserve an acyclic, duplicate-free bill of materials.</summary>
    public static IEnumerable<XElement> BillOfMaterialsChoices(XElement chain, int? otherId,
        bool chooseParent, XElement? replacing = null)
    {
        var links = Records(chain, "componentRequirements").Where(link => link != replacing).ToArray();
        var from = chooseParent ? "parentItemId" : "componentItemId";
        var to = chooseParent ? "componentItemId" : "parentItemId";
        var byEndpoint = links.ToLookup(link => Id(link, from));
        var forbidden = new HashSet<int>();
        if (otherId is int endpoint)
        {
            var pending = new Stack<int>();
            pending.Push(endpoint);
            while (pending.TryPop(out var id))
            {
                if (!forbidden.Add(id))
                    continue;
                foreach (var link in byEndpoint[id])
                    if (Id(link, to) is int connectedId)
                        pending.Push(connectedId);
            }

            foreach (var link in links.Where(link => Id(link, to) == endpoint))
                if (Id(link, from) is int duplicate)
                    forbidden.Add(duplicate);
        }

        return Records(chain, "items").GroupBy(item => Id(item))
            .Where(group => group.Key is int id && id > 0 && !forbidden.Contains(id) && group.Count() == 1)
            .Select(group => group.Single());
    }

    /// <summary>Identifies the dependents that can be removed together with this post.</summary>
    public static (string? Problem, XElement[] Dependents) PlanWorkCenterRemoval(XElement root, XElement plant, XElement center)
    {
        var chain = root.Element("supplyChain");
        var centers = plant.Element("workCenters");
        if (chain is null || !IsPlant(root, plant) || center.Name != "workCenter" || centers is null || center.Parent != centers)
            return ("Ce poste de charge n’est plus présent dans l’usine.", []);
        var plantId = Id(plant);
        var centerId = Id(center);
        if (plantId is not > 0 || centerId is not > 0 ||
            Records(chain, "plants").Count(candidate => Id(candidate) == plantId) != 1 ||
            centers.Elements("workCenter").Count(candidate => Id(candidate) == centerId) != 1)
            return ("L’identifiant de l’usine ou du poste de charge est manquant ou ambigu.", []);

        var remaining = centers.Elements("workCenter").Where(candidate => candidate != center).ToArray();
        if (remaining.Length == 0)
            return ("L’usine doit conserver au moins un poste de charge.", []);
        if (center.Element("schedulingProfile") is not null)
            return ("Le poste possède un profil d’ordonnancement. Retirez ce profil avant de supprimer le poste.", []);

        var remainingIds = remaining.GroupBy(candidate => Id(candidate))
            .Where(group => group.Key is > 0 && group.Count() == 1).Select(group => group.Key).ToHashSet();
        var routeReferences = new HashSet<XElement>();
        foreach (var route in Records(chain, "productionRoutings"))
        {
            var references = route.Element("workCenters")?.Elements("workCenterReference").ToArray() ?? [];
            var removed = references.Where(Matches).ToArray();
            if (removed.Length == 0)
                continue;
            if (Id(route, "plantId") != plantId)
                return ($"La gamme {RecordReference(route)} utilise une référence à ce poste depuis une autre usine.", []);
            if (!references.Any(reference => Id(reference, "plantId") == plantId &&
                remainingIds.Contains(Id(reference, "workCenterId"))))
                return ($"La gamme {RecordReference(route)} utilise ce poste comme seule opération valide. Modifiez ou supprimez d’abord cette gamme.", []);
            routeReferences.UnionWith(removed);
        }

        var characteristics = Records(chain, "productionCharacteristics")
            .Where(characteristic => characteristic.Elements("workCenter").Count() == 1 &&
                Matches(characteristic.Element("workCenter")!)).ToArray();
        var characteristicReferences = characteristics.Select(characteristic => characteristic.Element("workCenter")!).ToHashSet();
        var blockedReference = root.Descendants().FirstOrDefault(reference =>
            Matches(reference) && !routeReferences.Contains(reference) && !characteristicReferences.Contains(reference));
        if (blockedReference is not null)
        {
            var family = blockedReference.Ancestors("productionSetupFamily").FirstOrDefault();
            return (family is not null
                ? $"La famille de réglage {RecordReference(family)} utilise ce poste. Modifiez d’abord son affectation."
                : "Ce poste est encore référencé par le modèle ou un calendrier d’ordonnancement.", []);
        }

        return (null, [.. routeReferences, .. characteristics]);

        bool Matches(XElement reference) => Id(reference, "plantId") == plantId && Id(reference, "workCenterId") == centerId;
    }

    /// <summary>Identifies the plant declarations that can be removed with an unused article.</summary>
    public static (string? Problem, XElement[] Dependents) PlanArticleRemoval(XElement root, XElement article)
    {
        var chain = root.Element("supplyChain");
        if (chain is null || article.Name != "item" || article.Parent is null || article.Parent != chain.Element("items"))
            return ("Cet article n’est plus présent dans le catalogue.", []);
        var articleId = Id(article);
        if (articleId is not > 0 || Records(chain, "items").Count(candidate => Id(candidate) == articleId) != 1)
            return ("L’identifiant de cet article est manquant ou ambigu.", []);

        var blocker = root.Descendants().FirstOrDefault(record => record.Attributes().Any(attribute =>
            (attribute.Name.LocalName is "itemId" or "parentItemId" or "componentItemId" or "fromItemId" or
                "toItemId" or "initialSetupItemId" or "setupItemId") && Id(record, attribute.Name) == articleId));
        if (blocker is not null)
            return (blocker.Name.LocalName switch
            {
                "productionRouting" => $"La gamme {RecordReference(blocker)} fabrique cet article. Modifiez ou supprimez d’abord cette gamme.",
                "componentRequirement" => "Une nomenclature utilise cet article. Retirez d’abord les liens de nomenclature.",
                "demand" => "Un centre de distribution référence une demande pour cet article. Retirez d’abord cette demande.",
                "productionCharacteristic" => "Des paramètres de production utilisent cet article. Retirez d’abord ces paramètres.",
                "inventory" => "Un entrepôt référence un stock pour cet article. Retirez d’abord ce stock.",
                "supplierDelivery" or "distributionCenterSourcing" or "transportCharacteristic" or "closedLoopReturnStream" =>
                    "Une liaison ou une affectation de transport utilise cet article. Retirez d’abord cette référence.",
                "productionChangeover" or "schedulingProfile" => "Une règle d’ordonnancement utilise cet article. Retirez d’abord cette référence.",
                _ => "Une donnée du modèle utilise cet article. Retirez d’abord sa référence."
            }, []);

        if (chain.Descendants("memberItemIds").Elements("itemId").Any(IsArticle))
            return ("Une famille de réglage utilise cet article. Retirez d’abord son affectation.", []);

        var declarations = Records(chain, "plants").SelectMany(plant => plant.Elements("manufacturedItemIds"))
            .Elements("itemId").Where(IsArticle).ToArray();
        return (null, declarations);

        bool IsArticle(XElement item) => int.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) &&
            id == articleId;
    }

    private static string RecordReference(XElement record) => Id(record)?.ToString(CultureInfo.InvariantCulture) ?? "sans référence";

    private static bool IsPlant(XElement root, XElement plant) =>
        plant.Name == "plant" && plant.Parent is XElement plants && plants == root.Element("supplyChain")?.Element("plants");

    public static XElement AddFlow(GuidedInstanceDocument document, SupplySite origin, SupplySite destination, XElement? article)
    {
        var root = document.Root;
        var chain = root.Element("supplyChain")!;
        var offer = Offer(root, origin, destination);
        if (offer is null || (offer.Articles.Count > 0 && !offer.Articles.Contains(article)))
            throw new InvalidOperationException("Cette liaison ou cet article n’est plus disponible.");

        var itemId = Id(article);
        XElement element;
        XElement parent = chain;
        string collection;
        switch (offer.Kind)
        {
            case FlowKind.TransportLane:
                collection = "transportLanes";
                element = new XElement("transportLane", new XAttribute("id", NextId(Records(chain, collection))),
                    Rename(Warehouse(origin)!, "origin"), Rename(Warehouse(destination)!, "destination"));
                break;
            case FlowKind.SupplierDelivery:
                collection = "supplierDeliveries";
                element = new XElement("supplierDelivery", new XAttribute("supplierId", Id(origin.Owner)!.Value),
                    new XAttribute("itemId", itemId!.Value), new XAttribute("leadTime", 0), Warehouse(destination));
                break;
            case FlowKind.DistributionSourcing:
                collection = "distributionCenterSourcings";
                element = new XElement("distributionCenterSourcing", new XAttribute("distributionCenterId", Id(destination.Owner)!.Value),
                    new XAttribute("itemId", itemId!.Value), Warehouse(origin));
                break;
            case FlowKind.ReturnStream:
                parent = root;
                collection = "closedLoopReturnStreams";
                var periods = Horizon(chain)!.Value;
                element = new XElement("closedLoopReturnStream", new XAttribute("id", NextId(Records(root, collection))),
                    new XAttribute("distributionCenterId", Id(origin.Owner)!.Value), new XAttribute("itemId", itemId!.Value),
                    new XAttribute("recoveryYield", 1),
                    Rename(Warehouse(destination)!, "recoveryWarehouse"),
                    new[] { "returnQuantity", "collectionUnitCost", "recoveryUnitCost", "disposalUnitCost" }
                        .Select(field => new XElement(field, Enumerable.Range(0, periods).Select(_ => new XElement("values", 0)))));
                break;
            default:
                throw new InvalidOperationException("Type de liaison indisponible.");
        }
        (parent.Element(collection) ?? AddContainer(document, parent, collection)).Add(element);
        return element;
    }

    private static XElement AddContainer(GuidedInstanceDocument document, XElement parent, XName name) =>
        document.AddChild(parent, document.Members(parent).Single(member => !member.IsAttribute && member.Name == name));

    private static bool HasUniqueId(XElement chain, SupplySite site) =>
        Id(site.Owner) is int id && id > 0 &&
        Records(chain, Collection(site.Kind).Collection).Count(candidate => Id(candidate) == id) == 1;

    private static (string Collection, string Record) Collection(SiteKind kind) => kind switch
    {
        SiteKind.Supplier => ("suppliers", "supplier"),
        SiteKind.Plant or SiteKind.PlantWarehouse => ("plants", "plant"),
        SiteKind.StandaloneWarehouse => ("standaloneWarehouses", "standaloneWarehouse"),
        SiteKind.DistributionCenter => ("distributionCenters", "distributionCenter"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static XElement? Warehouse(SupplySite site) => site.Kind switch
    {
        SiteKind.PlantWarehouse => new("warehouse", new XAttribute("kind", "plantWarehouse"), new XAttribute("id", Id(site.Owner)!.Value)),
        SiteKind.StandaloneWarehouse => new("warehouse", new XAttribute("kind", "standaloneWarehouse"), new XAttribute("id", Id(site.Owner)!.Value)),
        _ => null
    };

    private static bool Same(XElement reference, XElement? other) =>
        (string?)reference.Attribute("kind") == (string?)other?.Attribute("kind") && Id(reference) == Id(other);

    private static int NextId(IEnumerable<XElement> records)
    {
        var assigned = records.Select(record => Id(record)).ToHashSet();
        var id = 1;
        while (assigned.Contains(id))
            id++;
        return id;
    }

    private static XElement Rename(XElement element, XName name) { element.Name = name; return element; }
    private static int? Horizon(XElement chain) => GuidedSupplyNetwork.Id(chain, "planningHorizon");
    private static int? Id(XElement? element, XName? attribute = null) => GuidedSupplyNetwork.Id(element, attribute);
    private static IEnumerable<XElement> Records(XElement parent, XName collection) => GuidedSupplyNetwork.Records(parent, collection);
}

public sealed record FlowOffer(FlowKind Kind, IReadOnlyList<XElement> Articles);

