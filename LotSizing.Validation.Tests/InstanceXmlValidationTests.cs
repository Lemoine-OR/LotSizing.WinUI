using System.Xml.Linq;
using LotSizingDataModel.Core.PhysicalModel;
using LotSizingDataModel.Instance.Creation;
using LotSizingDataModel.Core;
using LotSizingDataModel.Core.LogicalModel;
using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Serialization;
using Xunit;

namespace LotSizing.Validation.Tests;

public class InstanceXmlValidationTests
{
    [Fact]
    public void ValidInstanceReturnsNonBlockingDiagnostics()
    {
        var report = InstanceXmlValidation.Validate(CreateXml(3));
        Assert.True(report.IsValid);
        Assert.Contains(report.Messages, message => message.Code == "LSDM-SEM-010");
    }

    [Fact]
    public void InvalidHorizonReturnsUpstreamStructuralError()
    {
        var report = InstanceXmlValidation.Validate(CreateXml(0));
        Assert.False(report.IsValid);
        Assert.Null(report.InputError);
        Assert.Contains(report.Messages, message => message is { IsBlocking: true, Code: "SC001" });
    }

    [Theory]
    [InlineData("")]
    [InlineData("<LotSizingInstance>")]
    [InlineData("<OtherDocument />")]
    [InlineData("<!DOCTYPE x [<!ENTITY text 'contents'>]><x>&text;</x>")]
    public void UnreadableInputsReturnInputError(string xml)
    {
        var report = InstanceXmlValidation.Validate(xml);
        Assert.False(report.IsValid);
        Assert.NotNull(report.InputError);
    }

    [Fact]
    public void PhysicalFleetRoundTripsAndContributesToPlanningFingerprint()
    {
        var chain = new SupplyChain(3);
        chain.AddStandaloneWarehouse(new StandaloneWarehouse(1, "Lille"));
        chain.AddTransportResource(new TransportResource(2, "Camions"));
        var original = LotSizingInstanceFactory.ComputeSupplyChainFingerprint(chain);
        chain.TransportResources[0].PhysicalFleet = new PhysicalTransportFleet
        {
            VehicleCount = 1,
            CapacityPerVehicle = 20,
            InitialAllocation = [new() { Warehouse = WarehouseReference.ForStandaloneWarehouse(1), Count = 1 }]
        };
        var fingerprint = LotSizingInstanceFactory.ComputeSupplyChainFingerprint(chain);
        Assert.NotEqual(original, fingerprint);
        var xml = LotSizingInstanceXmlSerializer.SerializeToString(new LotSizingInstance(chain), false);
        var reopened = LotSizingInstanceXmlSerializer.DeserializeFromString(xml, false);
        Assert.Equal(20m, reopened.SupplyChain.TransportResources[0].PhysicalFleet!.CapacityPerVehicle);
        Assert.Equal(fingerprint, LotSizingInstanceFactory.ComputeSupplyChainFingerprint(reopened.SupplyChain));
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(30, true)]
    public void ProductionThatCannotArriveWithinHorizonIsReported(int delay, bool expected)
    {
        var xml = System.Xml.Linq.XElement.Parse(CreateXml(20));
        var chain = xml.Element("supplyChain")!;
        chain.Elements("productionRoutings").Remove();
        chain.Add(new System.Xml.Linq.XElement("productionRoutings",
            new System.Xml.Linq.XElement("productionRouting",
                new System.Xml.Linq.XAttribute("id", 1), new System.Xml.Linq.XAttribute("leadTime", delay))));
        var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(CreateXml(20), false);
        var report = InstanceXmlValidation.ValidateInstance(instance, xml);

        if (!expected)
        {
            Assert.DoesNotContain(report.Messages, message => message.Code == "GEN-PROD-HORIZON");
            return;
        }

        var warning = Assert.Single(report.Messages, message => message.Code == "GEN-PROD-HORIZON");
        Assert.False(warning.IsBlocking);
        var target = Assert.IsType<System.Xml.Linq.XAttribute>(GuidedDiagnosticTarget.Resolve(xml, warning.Path));
        Assert.Equal(delay, (int)target);
    }

    private static string CreateXml(int horizon)
    {
        var chain = new SupplyChain(planningHorizon: horizon);
        chain.Items.Add(new Item(id: 1, name: "Produit 1", billOfMaterialsLevel: 0));
        return LotSizingInstanceXmlSerializer.SerializeToString(
            new LotSizingInstance(chain, name: "Instance minimale"), validateBeforeSerialization: false);
    }
}
