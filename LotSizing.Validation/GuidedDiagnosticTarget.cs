using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LotSizing.Validation;

/// <summary>Maps the validator’s object paths to an editable value or its closest existing section.</summary>
public static class GuidedDiagnosticTarget
{
    private static readonly Regex Segment = new(@"^([^\[\]]+)(?:\[([^\]]+)\])?$", RegexOptions.CultureInvariant);
    private static readonly Dictionary<string, string> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lane"] = "laneId",
        ["resource"] = "transportResourceId"
    };

    /// <summary>Resolves model diagnostics that carry a section path rather than the affected field.</summary>
    public static XObject? Resolve(XElement root, ValidationMessage message, int duplicateOccurrence = 0)
    {
        var path = message.Message switch
        {
            "No source information has been recorded for the instance." => "instance.sourceInformation",
            "The instance does not have a human-readable name." => "instance.name",
            _ => message.Path
        };
        if (message.Code.StartsWith("PRODUCTION_SETUP_FAMILY.", StringComparison.Ordinal))
            path = Regex.Replace(path, @"\bproductionSetupFamilies\[(-?\d+)\]", "productionSetupFamilies[id=$1]");

        if (message.Code == "FINANCE.LENGTH" && path.LastIndexOf('.') is var separator && separator >= 0)
            path = path[..separator];

        var target = Resolve(root, path);
        if (target is not XElement section)
            return target;

        if (message.Code == "TRN007" && section.Name == "transportAssignments" &&
            Segment.Match(path.Split('.')[^1]) is { Success: true } duplicate &&
            duplicate.Groups[2].Value is { Length: > 0 } selector &&
            section.Elements("transportAssignment").Where(row => Matches(row, selector))
                .Skip(1).ElementAtOrDefault(duplicateOccurrence) is { } duplicateRow)
            return Field(duplicateRow, "transportResourceId");

        return message.Code switch
        {
            "TRN003" when section.Name == "transportAssignment" => Field(section, "leadTime"),
            "TRN005" when section.Name == "transportLane" => Field(section, "id"),
            "TRN006" when section.Name == "transportAssignment" => AssignmentReference(section),
            "TRN007" when section.Name == "transportAssignment" => Field(section, "transportResourceId"),
            "REF003" when section.Name.LocalName is "warehouse" or "origin" or "destination" => Field(section, "id"),
            "FLEET001" or "FLEET002" or "FLEET003" or "FLEET004" or "FLOTTE" => FleetField(root, section, message.Code, duplicateOccurrence),
            "PRODUCTION_SETUP_FAMILY.INVALID_ID" when section.Name == "productionSetupFamily" => Field(section, "id"),
            _ => target
        };
    }

    private static XObject AssignmentReference(XElement assignment)
    {
        var chain = assignment.Parent?.Parent;
        if (chain is null)
            return assignment;

        if (Missing("laneId", "transportLanes"))
            return Field(assignment, "laneId");
        return Missing("transportResourceId", "transportResources") ? Field(assignment, "transportResourceId") : assignment;

        bool Missing(string attribute, string collection) =>
            GuidedSupplyNetwork.Id(assignment, attribute) is not int id ||
            !GuidedSupplyNetwork.Records(chain, collection).Any(record => GuidedSupplyNetwork.Id(record) == id);
    }

    private static XObject FleetField(XElement root, XElement section, string code, int occurrence)
    {
        var fleet = section.Name == "physicalFleet" ? section : section.Element("physicalFleet");
        if (fleet is null)
            return section;

        if (code is "FLEET001" or "FLOTTE")
        {
            if (!int.TryParse((string?)fleet.Attribute("vehicleCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count <= 0)
                return Field(fleet, "vehicleCount");
            if (!decimal.TryParse((string?)fleet.Attribute("capacityPerVehicle"),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var capacity) || capacity <= 0)
                return Field(fleet, "capacityPerVehicle");
        }

        if (code is "FLEET002" or "FLOTTE")
        {
            var allocations = new HashSet<(string Kind, int Id)>();
            foreach (var allocation in fleet.Element("initialAllocation")?.Elements("allocation") ?? [])
            {
                XObject? invalid = null;
                if (!int.TryParse((string?)allocation.Attribute("count"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var allocated) || allocated <= 0)
                    invalid = Field(allocation, "count");
                else if (allocation.Element("warehouse") is not { } warehouse)
                    invalid = allocation;
                else if (ReadWarehouse(warehouse) is not { } key || !allocations.Add(key))
                    invalid = Field(warehouse, "id");
                if (invalid is not null && occurrence-- == 0)
                    return invalid;
            }
        }

        if (code is "FLEET004" or "FLOTTE")
        {
            var movements = new HashSet<((string Kind, int Id) Origin, (string Kind, int Id) Destination)>();
            foreach (var movement in fleet.Element("emptyMovements")?.Elements("movement") ?? [])
            {
                XObject? invalid = null;
                if (!int.TryParse((string?)movement.Attribute("duration"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var duration) || duration <= 0)
                    invalid = Field(movement, "duration");
                else if (movement.Attribute("costPerVehicle") is { } cost &&
                    (!decimal.TryParse(cost.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var price) || price < 0))
                    invalid = cost;
                else if (movement.Element("origin") is not { } origin || movement.Element("destination") is not { } destination)
                    invalid = movement;
                else if (ReadWarehouse(origin) is not { } from)
                    invalid = Field(origin, "id");
                else if (ReadWarehouse(destination) is not { } to || from == to || !movements.Add((from, to)))
                    invalid = Field(destination, "id");
                if (invalid is not null && occurrence-- == 0)
                    return invalid;
            }
        }

        return code switch
        {
            "FLEET002" or "FLEET003" => fleet.Element("initialAllocation") ?? fleet,
            "FLEET004" => fleet.Element("emptyMovements") ?? fleet,
            _ => fleet
        };

        (string Kind, int Id)? ReadWarehouse(XElement reference)
        {
            if (root.Element("supplyChain") is not { } chain || GuidedSupplyNetwork.Id(reference) is not int id)
                return null;
            var kind = (string?)reference.Attribute("kind");
            return kind switch
            {
                "plantWarehouse" when GuidedSupplyNetwork.Records(chain, "plants").Any(plant =>
                    GuidedSupplyNetwork.Id(plant) == id && plant.Element("warehouse") is not null) => (kind, id),
                "standaloneWarehouse" when GuidedSupplyNetwork.Records(chain, "standaloneWarehouses").Any(
                    warehouse => GuidedSupplyNetwork.Id(warehouse) == id) => (kind, id),
                _ => null
            };
        }
    }

    private static XObject Field(XElement section, string name) => (XObject?)section.Attribute(name) ?? section;

    public static XObject? Resolve(XElement root, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var parts = path.Split('.');
        var offset = parts[0] == "instance" ? 1 : 0;
        var current = root;
        if (offset < parts.Length && root.Element(parts[offset].Split('[')[0]) is null
            && root.Attribute(parts[offset].Split('[')[0]) is null && root.Element("supplyChain") is XElement chain)
        {
            current = chain;
        }

        for (var index = offset; index < parts.Length; index++)
        {
            var match = Segment.Match(parts[index]);
            if (!match.Success)
                break;

            var name = match.Groups[1].Value;
            var selector = match.Groups[2].Value;
            if (selector.Length == 0 && index == parts.Length - 1 && (current.Attribute(name) ?? (name == "referenceId" && current.Attribute("kind") is not null ? current.Attribute("id") : null)) is XAttribute attribute)
                return attribute;

            var children = current.Elements(name).ToArray();
            if (children.Length == 0)
                return ReferenceEquals(current, root) ? null : current;

            if (selector.Length == 0)
            {
                current = children[0];
                continue;
            }

            // Validators use the collection name for wrapper arrays, but direct
            // time series repeat the very same element name.
            var isWrapper = children.Length == 1 && IsCollectionWrapper(children[0]);
            var candidates = isWrapper
                ? children[0].Elements().ToArray()
                : children;

            if (int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var position))
            {
                if (position >= candidates.Length)
                    return isWrapper ? children[0] : current;
                current = candidates[position];
                continue;
            }

            var selected = candidates.Where(candidate => Matches(candidate, selector)).Take(2).ToArray();
            if (selected.Length != 1)
                return isWrapper ? children[0] : current;
            current = selected[0];
        }
        return current;
    }

    private static bool IsCollectionWrapper(XElement element)
    {
        var first = element.Elements().FirstOrDefault();
        if (first is null || element.HasAttributes)
            return false;
        var item = first.Name.LocalName;
        var collection = element.Name.LocalName;
        return (collection, item) is ("initialAllocation", "allocation") or ("memberItemIds", "itemId")
            || collection == item + "s" ||
            (item.EndsWith('y') && collection == item[..^1] + "ies");
    }

    private static bool Matches(XElement candidate, string selector)
    {
        foreach (var condition in selector.Split(','))
        {
            var pair = condition.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2)
                return false;

            var key = Keys.GetValueOrDefault(pair[0], pair[0]);
            var value = (string?)candidate.Attribute(key) ?? (string?)candidate.Element(key);
            if (!string.Equals(value, pair[1], StringComparison.Ordinal))
                return false;
        }
        return true;
    }
}


