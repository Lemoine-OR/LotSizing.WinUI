using System.Text.Json;
using System.Xml.Linq;

namespace LotSizing.Validation;

/// <summary>Resizes instance time series and keeps inactive values with their owning series.</summary>
public static class PlanningHorizonEdit
{
    private const string ArchiveTarget = "lotsizing-horizon-tail";

    public static int CountSeries(XElement root) => Series(root).Count();

    public static void Resize(XElement root, int horizon)
    {
        if (horizon is < 1 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(horizon));
        var chain = root.Element("supplyChain") ?? throw new InvalidOperationException("Chaîne logistique introuvable.");
        var operations = Series(root).Select(entry =>
        {
            var archive = entry.Owner.Nodes().OfType<XProcessingInstruction>().SingleOrDefault(node => node.Target == entry.Target);
            var inactive = archive is null ? [] : JsonSerializer.Deserialize<string[]>(Convert.FromBase64String(archive.Data))
                ?? throw new InvalidOperationException("Archive des périodes illisible.");
            return (entry.Owner, entry.Values, entry.Target, Archive: archive, Inactive: inactive);
        }).ToArray();

        foreach (var (owner, values, target, archive, inactive) in operations)
        {
            var activeCount = values.Length;
            archive?.Remove();
            if (horizon < activeCount)
            {
                var tail = values.Skip(horizon).Select(value => value.Value).Concat(inactive).ToArray();
                foreach (var element in values.Skip(horizon))
                {
                    if (element.PreviousNode is XText separator && string.IsNullOrWhiteSpace(separator.Value))
                        separator.Remove();
                    element.Remove();
                }
                owner.Add(new XProcessingInstruction(target,
                    Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(tail))));
            }
            else if (horizon > activeCount)
            {
                var required = horizon - activeCount;
                var startsAtZero = values[0].Name == "quantities" ||
                    owner.Name.LocalName is "cashFlowPolicy" or "periodicOperatingExpenditureBudget";
                var fallback = startsAtZero ? "0" : values[^1].Value;
                var last = values[^1];
                var indentation = last.PreviousNode is XText separator && string.IsNullOrWhiteSpace(separator.Value)
                    ? separator.Value
                    : null;
                for (var index = 0; index < required; index++)
                {
                    var value = new XElement(last.Name, index < inactive.Length ? inactive[index] : fallback);
                    if (indentation is null)
                        last.AddAfterSelf(value);
                    else
                        last.AddAfterSelf(new XText(indentation), value);
                    last = value;
                }
                if (required < inactive.Length)
                    owner.Add(new XProcessingInstruction(target,
                        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(inactive[required..]))));
            }
            else if (archive is not null)
                owner.Add(archive);
        }

        chain.SetAttributeValue("planningHorizon", horizon);
    }

    private static IEnumerable<(XElement Owner, XElement[] Values, string Target)> Series(XElement root)
    {
        foreach (var owner in root.Descendants())
        {
            var names = owner.Name.LocalName switch
            {
                "demand" => new[] { "quantities" },
                "cashFlowPolicy" => new[] { "fixedNetCashFlow", "minimumCashBalance" },
                _ => new[] { "values" }
            };
            foreach (var name in names)
            {
                var values = owner.Elements(name).ToArray();
                if (values.Length > 0 && values.All(value => !value.HasElements && !value.HasAttributes))
                {
                    var target = owner.Name == "cashFlowPolicy" ? $"{ArchiveTarget}-{name}" : ArchiveTarget;
                    yield return (owner, values, target);
                }
            }
        }
    }
}
