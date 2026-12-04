using System.Globalization;
using System.Xml.Linq;

namespace LotSizing.Validation;

/// <summary>Resolves links declared by the native LotSizing instance model.</summary>
public static class GuidedModelLinks
{
    public static IReadOnlyList<GuidedModelLink> From(XElement root, XElement record)
    {
        if (root.Element("supplyChain") is not XElement chain)
            return [];

        var result = new List<GuidedModelLink>();
        AddReference(record, "itemId", "Article", "items");
        AddReference(record, "parentItemId", "Article parent", "items");
        AddReference(record, "componentItemId", "Composant", "items");
        AddReference(record, "distributionCenterId", "Centre de distribution", "distributionCenters");
        AddReference(record, "supplierId", "Fournisseur", "suppliers");
        AddReference(record, "plantId", "Usine", "plants");
        AddReference(record, "transportResourceId", "Moyen de transport", "transportResources");
        AddReference(record, "laneId", "Liaison", "transportLanes");

        foreach (var name in new[] { "warehouse", "origin", "destination" })
        {
            var reference = record.Name.LocalName == name && record.Attribute("kind") is not null
                ? record : record.Element(name);
            if (reference is null || reference.Attribute("kind") is null)
                continue;

            var label = name switch { "origin" => "Entrepôt d’origine", "destination" => "Entrepôt de destination", _ => "Entrepôt" };
            AddWarehouse(reference, label);
        }

        if (record.Attribute("workCenterId") is XAttribute center)
        {
            var plants = Find(chain.Element("plants")?.Elements(), (string?)record.Attribute("plantId"));
            var target = plants is null ? null : Find(plants.Element("workCenters")?.Elements(), center.Value);
            result.Add(new("Poste de charge", center.Value, target));
        }

        if (record.Parent?.Parent is XElement owner && owner.Name == "plant" && record.Name == "workCenter")
            result.Add(new("Usine de rattachement", (string?)owner.Attribute("id") ?? "", owner));

        return result;

        void AddReference(XElement source, XName attribute, string label, XName collection)
        {
            if (source.Attribute(attribute) is XAttribute value)
                result.Add(new(label, value.Value, Find(chain.Element(collection)?.Elements(), value.Value)));
        }

        void AddWarehouse(XElement reference, string label)
        {
            var id = (string?)reference.Attribute("id");
            var target = (string?)reference.Attribute("kind") switch
            {
                "plantWarehouse" => Find(chain.Element("plants")?.Elements("plant"), id)?.Element("warehouse"),
                "standaloneWarehouse" => Find(chain.Element("standaloneWarehouses")?.Elements(), id),
                _ => null
            };
            if (id is not null)
                result.Add(new(label, id, target));
        }
    }

    private static XElement? Find(IEnumerable<XElement>? records, string? id)
    {
        if (records is null || !int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            return null;
        var matches = records.Where(record =>
            int.TryParse((string?)record.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var candidate)
            && candidate == value).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}

public sealed record GuidedModelLink(string Label, string Identifier, XElement? Destination);


