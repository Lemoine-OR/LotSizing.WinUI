using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class GuidedSupplyNetworkTests
{
    [Fact]
    public void ProjectsDirectedNativeFlowsAndAttachesDemandOnlyToMatchedCenter()
    {
        var root = XElement.Parse("""
            <lotSizingInstance>
              <closedLoopReturnStreams><closedLoopReturnStream distributionCenterId="4"><recoveryWarehouse kind="plantWarehouse" id="2" /></closedLoopReturnStream></closedLoopReturnStreams>
              <supplyChain>
                <suppliers><supplier id="1" /></suppliers>
                <plants><plant id="2"><warehouse /></plant></plants>
                <standaloneWarehouses><standaloneWarehouse id="3" /></standaloneWarehouses>
                <distributionCenters><distributionCenter id="4" /></distributionCenters>
                <demands><demand distributionCenterId="4" itemId="10" /><demand distributionCenterId="99" itemId="10" /></demands>
                <supplierDeliveries><supplierDelivery supplierId="1"><warehouse kind="plantWarehouse" id="2" /></supplierDelivery></supplierDeliveries>
                <transportLanes><transportLane id="6"><origin kind="plantWarehouse" id="2" /><destination kind="standaloneWarehouse" id="3" /></transportLane></transportLanes>
                <distributionCenterSourcings><distributionCenterSourcing distributionCenterId="4"><warehouse kind="standaloneWarehouse" id="3" /></distributionCenterSourcing></distributionCenterSourcings>
              </supplyChain>
            </lotSizingInstance>
            """);
        var graph = GuidedSupplyNetwork.From(root);
        Assert.Equal(5, graph.Sites.Count);
        Assert.Equal(5, graph.Flows.Count);
        Assert.Single(graph.Sites.Single(site => site.Kind == SiteKind.DistributionCenter).Demands);
        Assert.All(graph.Sites.Where(site => site.Kind != SiteKind.DistributionCenter), site => Assert.Empty(site.Demands));
        var returning = Assert.Single(graph.Flows, flow => flow.Kind == FlowKind.ReturnStream);
        Assert.Equal(SiteKind.DistributionCenter, returning.Origin.Kind);
        Assert.Equal(SiteKind.PlantWarehouse, returning.Destination.Kind);
        Assert.Equal("99", (string?)Assert.Single(graph.Unresolved).Record.Attribute("distributionCenterId"));
    }

    [Fact]
    public void AmbiguousCenterDoesNotClaimDemand()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain>
            <distributionCenters><distributionCenter id="4" /><distributionCenter id="4" /></distributionCenters>
            <demands><demand distributionCenterId="4" /></demands>
            </supplyChain></lotSizingInstance>
            """);
        var graph = GuidedSupplyNetwork.From(root);
        Assert.All(graph.Sites, site => Assert.Empty(site.Demands));
        Assert.Single(graph.Unresolved);
    }
}


