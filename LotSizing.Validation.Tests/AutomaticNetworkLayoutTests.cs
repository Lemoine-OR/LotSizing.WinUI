using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class AutomaticNetworkLayoutTests
{
    [Fact]
    public void AlignsCrossedSupplierLinksAndKeepsPlantWarehousesTogether()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain>
              <suppliers><supplier id="1"/><supplier id="2"/></suppliers>
              <plants><plant id="1"><warehouse/></plant><plant id="2"><warehouse/></plant></plants>
              <supplierDeliveries>
                <supplierDelivery supplierId="1"><warehouse kind="plantWarehouse" id="2"/></supplierDelivery>
                <supplierDelivery supplierId="2"><warehouse kind="plantWarehouse" id="1"/></supplierDelivery>
              </supplierDeliveries>
            </supplyChain></lotSizingInstance>
            """);
        var network = GuidedSupplyNetwork.From(root);
        var layout = AutomaticNetworkLayout.Arrange(network, 80);
        Assert.Equal(network.Sites.Count, layout.Count);
        var deliveries = network.Flows.Where(flow => flow.Kind == FlowKind.SupplierDelivery)
            .OrderBy(flow => layout[flow.Origin].Y).ToArray();
        Assert.True(layout[deliveries[0].Destination].Y < layout[deliveries[1].Destination].Y);
        foreach (var attachment in network.Flows.Where(flow => flow.Kind == FlowKind.Ownership))
        {
            Assert.Equal(layout[attachment.Origin].X, layout[attachment.Destination].X);
            Assert.Equal(102, layout[attachment.Destination].Y - layout[attachment.Origin].Y);
        }
        foreach (var column in network.Sites.GroupBy(site => layout[site].X))
        {
            var positions = column.Select(site => layout[site].Y).Order().ToArray();
            Assert.All(positions.Zip(positions.Skip(1)), pair => Assert.True(pair.Second - pair.First > 80));
        }
        var repeated = AutomaticNetworkLayout.Arrange(network, 80);
        Assert.All(network.Sites, site => Assert.Equal(layout[site], repeated[site]));
    }
}

