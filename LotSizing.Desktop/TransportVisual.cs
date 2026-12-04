using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotSizing.Desktop;

internal static class TransportVisual
{
    private const string TypeTarget = "lotsizing-transport-type";

    internal sealed record TransportMode(string Key, string FrenchLabel, string EnglishLabel, string Glyph)
    {
        internal string Label => UiLanguage.Text(FrenchLabel, EnglishLabel);
    }

    internal static readonly TransportMode[] Types =
    [
        new("generic", "Autre moyen", "Other mode", "🌐"),
        new("truck", "Camion", "Truck", "🚛"),
        new("van", "Navette ou fourgon", "Shuttle or van", "🚐"),
        new("rail", "Train", "Train", "🚆"),
        new("ship", "Navire ou barge", "Ship or barge", "🚢"),
        new("air", "Avion", "Aircraft", "✈️"),
        new("bike", "Vélo cargo", "Cargo bike", "🚲"),
        new("drone", "Drone", "Drone", "🚁"),
        new("conveyor", "Convoyeur", "Conveyor", "📦")
    ];

    internal static int TypeIndex(XElement? resource)
    {
        var key = Metadata(resource)?.Data ?? (NamedTypes(resource?.Attribute("name")?.Value ?? "").FirstOrDefault() ?? "generic");
        return Math.Max(0, Array.FindIndex(Types, type => type.Key == key));
    }

    internal static void SetType(XElement resource, int index)
    {
        var key = Types[index].Key;
        if (Metadata(resource) is { } metadata)
            metadata.Data = key;
        else
            resource.AddFirst(new XProcessingInstruction(TypeTarget, key));
    }

    internal static string Glyph(XElement? resource) => Types[TypeIndex(resource)].Glyph;

    internal static TextBlock Icon(XElement? resource, double size = 21) => new()
    {
        Text = Glyph(resource), FontSize = size, VerticalAlignment = VerticalAlignment.Center,
        FontFamily = new FontFamily("Segoe UI Emoji")
    };

    private static XProcessingInstruction? Metadata(XElement? resource) =>
        resource?.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(node => node.Target == TypeTarget);

    internal static ComboBox TypePicker(int selectedIndex) => new()
    {
        Header = UiLanguage.Text("Type de transport", "Transport mode"),
        ItemsSource = Types.Select(type => $"{type.Glyph}  {type.Label}").ToArray(),
        SelectedIndex = selectedIndex,
        MinWidth = 200
    };

    internal static string NameError(string name, int typeIndex)
    {
        if (string.IsNullOrWhiteSpace(name) || typeIndex < 0 || typeIndex >= Types.Length)
            return "";

        var namedTypes = NamedTypes(name).Distinct().Take(2).ToArray();
        if (namedTypes.Length != 1 || namedTypes[0] == Types[typeIndex].Key)
            return "";

        var label = Array.Find(Types, type => type.Key == namedTypes[0])?.Label ?? namedTypes[0];
        return UiTransportPurchasingObjectiveCatalog.Format("Ce nom évoque le type « {0} ». Corrigez le nom ou choisissez le type correspondant.", "The name suggests the mode “{0}”. Change the name or select the matching mode.", label);
    }

    private static IEnumerable<string> NamedTypes(string name)
    {
        foreach (var word in Regex.Split(name.ToLowerInvariant().Replace("train routier", "camion", StringComparison.Ordinal), @"[^\p{L}]+"))
        {
            var key = word switch
            {
                "train" or "trains" or "rail" or "ferroviaire" or "ferroviaires" or "railway" => "rail",
                "bateau" or "navire" or "maritime" or "fluvial" or "barge" or "ship" or "boat" => "ship",
                "avion" or "aérien" or "aircraft" or "airplane" => "air",
                "navette" or "navettes" or "fourgon" or "van" or "shuttle" => "van",
                "camion" or "camions" or "truck" or "trucks" => "truck",
                "vélo" or "vélos" or "bike" or "bikes" => "bike",
                "drone" or "drones" => "drone",
                "convoyeur" or "convoyeurs" or "conveyor" or "conveyors" => "conveyor",
                _ => null
            };
            if (key is not null)
                yield return key;
        }
    }
}
