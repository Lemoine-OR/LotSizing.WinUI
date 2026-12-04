using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class NetworkLayoutTests
{
    [Fact]
    public void MovesAndZoomReopenWithoutChangingInstance()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var xml = Path.Combine(folder.FullName, "instance.xml");
            File.WriteAllText(xml, "<lotSizingInstance />");
            var layout = NetworkLayout.Load(xml);
            layout.Zoom = 1.25;
            layout.Positions["Plant:7"] = new(300.5, 42);
            layout.Positions["PlantWarehouse:7"] = new(200, 140);
            layout.Save(xml);
            var reopened = NetworkLayout.Load(xml);
            Assert.Equal(1.25, reopened.Zoom);
            Assert.Equal(new NetworkPosition(300.5, 42), reopened.Positions["Plant:7"]);
            Assert.Equal(new NetworkPosition(200, 140), reopened.Positions["PlantWarehouse:7"]);
            Assert.Equal("<lotSizingInstance />", File.ReadAllText(xml));
            layout.Zoom = .75;
            layout.Save(xml);
            Assert.Equal(.75, NetworkLayout.Load(xml).Zoom);
            layout.Zoom = 2;
            Assert.Throws<IOException>(() => layout.Save(xml, overwrite: false));
            Assert.Equal(.75, NetworkLayout.Load(xml).Zoom);
        }
        finally { folder.Delete(recursive: true); }
    }
}


