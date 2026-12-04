using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class GuidedDiagnosticTargetTests
{
    [Theory]
    [InlineData("instance.supplyChain.demands[0].itemId", "999")]
    [InlineData("instance.supplyChain.demands[0].quantities[1]", "90")]
    [InlineData("instance.supplyChain.plants[id=20].workCenters[id=10].name", "Découpe")]
    [InlineData("instance.supplyChain.transportAssignments[lane=3,resource=5].leadTime", "2")]
    [InlineData("instance.supplyChain.inventories[0].initialInventory", "15")]
    [InlineData("instance.supplyChain.scheduleEntry[0].quantity", "22")]
    public void ResolvesNativePathsToValue(string path, string expected)
    {
        var root = XElement.Parse("""
            <lotSizingInstance>
                <supplyChain>
                    <demands><demand itemId="999"><quantities>120</quantities><quantities>90</quantities></demand></demands>
                    <plants><plant id="20"><workCenters><workCenter id="10" name="Découpe" /></workCenters></plant></plants>
                    <transportAssignments><transportAssignment laneId="3" transportResourceId="5" leadTime="2" /></transportAssignments>
                    <inventories><inventory><initialInventory>15</initialInventory></inventory></inventories>
                    <scheduleEntry><quantity>22</quantity></scheduleEntry>
                </supplyChain>
            </lotSizingInstance>
            """);
        var result = GuidedDiagnosticTarget.Resolve(root, path);
        Assert.Equal(expected, result switch { XAttribute field => field.Value, XElement element => element.Value, _ => null });
    }

    [Theory]
    [InlineData("TRN003", "supplyChain.transportAssignments[lane=2,resource=5]", "leadTime", "-1")]
    [InlineData("TRN005", "supplyChain.transportLanes[id=3]", "id", "3")]
    [InlineData("TRN006", "supplyChain.transportAssignments[lane=3,resource=99]", "transportResourceId", "99")]
    [InlineData("TRN006", "supplyChain.transportAssignments[lane=2,resource=5]", "laneId", "2")]
    [InlineData("REF002", "supplyChain.transportLanes[id=3].origin.referenceId", "id", "0")]
    [InlineData("FLEET001", "supplyChain.transportResources[id=5].physicalFleet", "vehicleCount", "0")]
    [InlineData("FLEET002", "supplyChain.transportResources[id=5].physicalFleet", "count", "-2")]
    [InlineData("FLEET004", "supplyChain.transportResources[id=7].physicalFleet", "costPerVehicle", "-3")]
    [InlineData("FLOTTE", "supplyChain.transportResources[1]", "costPerVehicle", "-3")]
    [InlineData("FINANCE.FIELD", "instance.supplyChain.cashFlowPolicy.receiptDelayPeriods", "receiptDelayPeriods", "-1")]
    [InlineData("RET-RENDEMENT", "instance.closedLoopReturnStreams[0].recoveryYield", "recoveryYield", "2")]
    public void ResolvesModelDiagnosticToSpecificAttribute(string code, string path, string name, string expected)
    {
        var result = Assert.IsType<XAttribute>(Resolve(code, path));
        Assert.Equal(name, result.Name.LocalName);
        Assert.Equal(expected, result.Value);
    }

    [Theory]
    [InlineData("FINANCE.PERIOD", "instance.supplyChain.periodicOperatingExpenditureBudget.values[1]", "values", "-2")]
    [InlineData("FINANCE.LENGTH", "instance.supplyChain.periodicOperatingExpenditureBudget.values[2]", "periodicOperatingExpenditureBudget", "8-2")]
    [InlineData("FINANCE.LENGTH", "instance.supplyChain.cashFlowPolicy.fixedNetCashFlow[0]", "cashFlowPolicy", "-4")]
    [InlineData("FLEET003", "supplyChain.transportResources[id=5].physicalFleet", "initialAllocation", "")]
    [InlineData("PRODUCTION_SETUP_FAMILY.EMPTY", "productionSetupFamilies[20].memberItemIds", "memberItemIds", "")]
    [InlineData("PRODUCTION_SETUP_FAMILY.ITEM_NOT_FOUND", "productionSetupFamilies[21].memberItemIds[1]", "itemId", "9")]
    public void ResolvesCollectionOrTimeSeriesDiagnostic(string code, string path, string name, string expected)
    {
        var result = Assert.IsType<XElement>(Resolve(code, path));
        Assert.Equal(name, result.Name.LocalName);
        Assert.Equal(expected, result.Value);
    }

    [Fact]
    public void TransportDuplicateTargetsEachRepeatedRowInValidatorOrder()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain><transportAssignments>
              <transportAssignment laneId="1" transportResourceId="2" leadTime="1" />
              <transportAssignment laneId="2" transportResourceId="2" leadTime="2" />
              <transportAssignment laneId="1" transportResourceId="2" leadTime="3" />
              <transportAssignment laneId="1" transportResourceId="2" leadTime="4" />
            </transportAssignments></supplyChain></lotSizingInstance>
            """);
        var issue = new ValidationMessage(true, "Erreur", "TRN007",
            "instance.supplyChain.transportAssignments[lane=1,resource=2]", "");
        Assert.Equal("3", Assert.IsType<XAttribute>(GuidedDiagnosticTarget.Resolve(root, issue, 0)).Parent!.Attribute("leadTime")!.Value);
        Assert.Equal("4", Assert.IsType<XAttribute>(GuidedDiagnosticTarget.Resolve(root, issue, 1)).Parent!.Attribute("leadTime")!.Value);
    }

    [Theory]
    [InlineData("FLEET002", "allocation", "warehouse")]
    [InlineData("FLEET004", "movement", "destination")]
    public void FleetDuplicateTargetsTheLaterWarehouseReference(string code, string row, string reference)
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain>
              <standaloneWarehouses><standaloneWarehouse id="1" /><standaloneWarehouse id="2" /></standaloneWarehouses>
              <transportResources><transportResource id="5"><physicalFleet vehicleCount="2" capacityPerVehicle="1">
                <initialAllocation>
                  <allocation count="1"><warehouse kind="standaloneWarehouse" id="1" /></allocation>
                  <allocation count="1"><warehouse kind="standaloneWarehouse" id="1" /></allocation>
                </initialAllocation>
                <emptyMovements>
                  <movement duration="2"><origin kind="standaloneWarehouse" id="1" /><destination kind="standaloneWarehouse" id="2" /></movement>
                  <movement duration="2"><origin kind="standaloneWarehouse" id="1" /><destination kind="standaloneWarehouse" id="2" /></movement>
                </emptyMovements>
              </physicalFleet></transportResource></transportResources>
            </supplyChain></lotSizingInstance>
            """);
        var issue = new ValidationMessage(true, "Erreur", code, "supplyChain.transportResources[id=5].physicalFleet", "");
        Assert.Same(root.Descendants(row).Last().Element(reference)!.Attribute("id"), GuidedDiagnosticTarget.Resolve(root, issue));
        var additionalDuplicate = new XElement(root.Descendants(row).Last());
        root.Descendants(row).Last().AddAfterSelf(additionalDuplicate);
        Assert.Same(additionalDuplicate.Element(reference)!.Attribute("id"), GuidedDiagnosticTarget.Resolve(root, issue, 1));
    }

    private static XObject? Resolve(string code, string path) => GuidedDiagnosticTarget.Resolve(XElement.Parse("""
        <lotSizingInstance>
          <closedLoopReturnStreams><closedLoopReturnStream recoveryYield="2" /></closedLoopReturnStreams>
          <supplyChain>
            <transportLanes><transportLane id="3"><origin kind="plantWarehouse" id="0" /></transportLane></transportLanes>
            <transportAssignments>
              <transportAssignment laneId="2" transportResourceId="5" leadTime="-1" />
              <transportAssignment laneId="3" transportResourceId="99" leadTime="1" />
            </transportAssignments>
            <transportResources>
              <transportResource id="5"><physicalFleet vehicleCount="0" capacityPerVehicle="1">
                <initialAllocation><allocation count="-2"><warehouse kind="plantWarehouse" id="1" /></allocation></initialAllocation>
              </physicalFleet></transportResource>
              <transportResource id="7"><physicalFleet vehicleCount="1" capacityPerVehicle="1">
                <emptyMovements><movement duration="2" costPerVehicle="-3" /></emptyMovements>
              </physicalFleet></transportResource>
            </transportResources>
            <periodicOperatingExpenditureBudget><values>8</values><values>-2</values></periodicOperatingExpenditureBudget>
            <cashFlowPolicy receiptDelayPeriods="-1"><fixedNetCashFlow>-4</fixedNetCashFlow></cashFlowPolicy>
            <productionSetupFamilies>
              <productionSetupFamily id="20"><memberItemIds /></productionSetupFamily>
              <productionSetupFamily id="21"><memberItemIds><itemId>8</itemId><itemId>9</itemId></memberItemIds></productionSetupFamily>
            </productionSetupFamilies>
          </supplyChain>
        </lotSizingInstance>
        """), new ValidationMessage(true, "Erreur", code, path, ""));
}


