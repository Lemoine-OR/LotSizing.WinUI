using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class GuidedModelLinksTests
{
    [Fact]
    public void DemandAndTransportUseNativeReferences()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain>
                <items><item id="100" name="Produit fini" /></items>
                <distributionCenters><distributionCenter id="20" /></distributionCenters>
                <demands><demand itemId="0100" distributionCenterId="999" /></demands>
                <plants><plant id="2"><warehouse/><workCenters><workCenter id="5" /></workCenters></plant></plants>
                <standaloneWarehouses><standaloneWarehouse id="7"/></standaloneWarehouses>
                <transportLanes><transportLane id="4"><origin kind="plantWarehouse" id="2"/><destination kind="standaloneWarehouse" id="7"/></transportLane></transportLanes>
                <productionRoutings><productionRouting plantId="2"><workCenters><workCenterReference plantId="2" workCenterId="5"/></workCenters></productionRouting></productionRoutings>
            </supplyChain></lotSizingInstance>
            """);
        var demand = GuidedModelLinks.From(root, root.Descendants("demand").Single());
        Assert.Same(root.Descendants("item").Single(), demand[0].Destination);
        Assert.Null(demand[1].Destination);
        var lane = GuidedModelLinks.From(root, root.Descendants("transportLane").Single());
        Assert.Same(root.Descendants("warehouse").Single(), lane[0].Destination);
        Assert.Same(root.Descendants("standaloneWarehouse").Single(), lane[1].Destination);
        var workCenter = GuidedModelLinks.From(root, root.Descendants("workCenterReference").Single());
        Assert.Same(root.Descendants("workCenter").Single(), workCenter.Single(link => link.Label == "Poste de charge").Destination);
    }
}


