using System.Globalization;
using System.Text.Json;

namespace LotSizing.Validation;

/// <summary>User-authored drawing positions kept separately from the model.</summary>
public sealed class NetworkLayout
{
    public const double MinimumZoom = 0.5;
    public const double MaximumZoom = 2.0;
    public const double MaximumCoordinate = 10_000;
    public double Zoom { get; set; } = 1;
    public Dictionary<string, NetworkPosition> Positions { get; set; } = new(StringComparer.Ordinal);

    public static string? SiteKey(SupplySite site) =>
        GuidedSupplyNetwork.Id(site.Owner) is int id
            ? $"{site.Kind}:{id.ToString(CultureInfo.InvariantCulture)}" : null;

    public static NetworkLayout Load(string xmlPath)
    {
        var path = Sidecar(xmlPath);
        if (!File.Exists(path))
            return new();
        using var input = File.OpenRead(path);
        var layout = JsonSerializer.Deserialize<NetworkLayout>(input) ?? new NetworkLayout();
        layout.Zoom = double.IsFinite(layout.Zoom) ? Math.Clamp(layout.Zoom, MinimumZoom, MaximumZoom) : 1;
        layout.Positions = (layout.Positions ?? new()).Where(pair =>
                pair.Value is not null && IsCoordinate(pair.Value.X) && IsCoordinate(pair.Value.Y))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return layout;
    }

    public void Save(string xmlPath, bool overwrite = true)
    {
        var destination = Sidecar(xmlPath);
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(stream, this);
            File.Move(temp, destination, overwrite: overwrite);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static string Sidecar(string xmlPath) => xmlPath + ".layout.json";
    private static bool IsCoordinate(double value) => double.IsFinite(value) && value is >= 0 and <= MaximumCoordinate;
}

public sealed record NetworkPosition(double X, double Y);


