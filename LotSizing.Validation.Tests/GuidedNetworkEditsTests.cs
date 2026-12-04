using System.Xml.Linq;
using LotSizingDataModel.Instance.Serialization;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class GuidedNetworkEditsTests
{
    [Fact]
    public void ParentChoicesExcludeTheComponentItsDescendantsAndExistingParents()
    {
        var chain = XElement.Parse("""
            <supplyChain>
              <items><item id="1"/><item id="2"/><item id="3"/><item id="4"/><item id="5"/><item id="6"/><item id="6"/></items>
              <componentRequirements>
                <componentRequirement parentItemId="1" componentItemId="2"/>
                <componentRequirement parentItemId="2" componentItemId="3"/>
                <componentRequirement parentItemId="5" componentItemId="2"/>
              </componentRequirements>
            </supplyChain>
            """);
        var current = chain.Element("componentRequirements")!.Elements().First();
        var choices = GuidedNetworkEdits.BillOfMaterialsChoices(chain, 2, chooseParent: true, current);
        Assert.Equal(new[] { 1, 4 }, choices.Select(article => (int)article.Attribute("id")!));
    }

    [Fact]
    public void CreatesOnlyNativeDirectionsWithRequiredInventoryAndNoDuplicateTransport()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                <lotSizingInstance name="Réseau test">
                  <supplyChain planningHorizon="2">
                    <items><item id="8" name="Article" /></items>
                    <inventories>
                      <inventory itemId="8" initialInventory="0"><warehouse kind="plantWarehouse" id="1" /></inventory>
                    </inventories>
                  </supplyChain>
                </lotSizingInstance>
                """);
            var document = GuidedInstanceDocument.Load(path);
            GuidedNetworkEdits.AddSite(document, SiteKind.Plant, "Usine", "Stock usine", "Atelier");
            GuidedNetworkEdits.AddSite(document, SiteKind.DistributionCenter, "Dépôt", null, null);
            GuidedNetworkEdits.AddSite(document, SiteKind.Supplier, "Métal", null, null);
            GuidedNetworkEdits.AddSite(document, SiteKind.StandaloneWarehouse, "Plateforme", null, null);
            var graph = GuidedSupplyNetwork.From(document.Root);
            var supplier = Site(SiteKind.Supplier);
            var plant = Site(SiteKind.Plant);
            var stock = Site(SiteKind.PlantWarehouse);
            var hub = Site(SiteKind.StandaloneWarehouse);
            var center = Site(SiteKind.DistributionCenter);

            Assert.Null(GuidedNetworkEdits.Offer(document.Root, supplier, center));
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, supplier, plant));
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, supplier, hub));
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, hub, center));
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, stock, stock));
            Assert.Equal(FlowKind.TransportLane, GuidedNetworkEdits.Offer(document.Root, stock, hub)?.Kind);
            GuidedNetworkEdits.AddFlow(document, stock, hub, null);
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, stock, hub));
            Assert.NotNull(GuidedNetworkEdits.Offer(document.Root, hub, stock));

            var article = Assert.Single(GuidedNetworkEdits.Offer(document.Root, supplier, stock)!.Articles);
            GuidedNetworkEdits.AddFlow(document, supplier, stock, article);
            Assert.Null(GuidedNetworkEdits.Offer(document.Root, supplier, stock));
            GuidedNetworkEdits.AddFlow(document, stock, center, article);
            var returning = GuidedNetworkEdits.AddFlow(document, center, stock, article);

            var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(document.Snapshot(), validateAfterDeserialization: false);
            instance.EnsureClosedLoopValid();
            Assert.True(InstanceXmlValidation.Validate(document.Snapshot()).IsValid);
            Assert.Single(instance.SupplyChain.Plants[0].WorkCenters);
            Assert.Single(instance.SupplyChain.TransportLanes);
            Assert.Empty(instance.SupplyChain.Demands);
            Assert.Equal(5, GuidedSupplyNetwork.From(document.Root).Flows.Count);
            returning.Element("recoveryWarehouse")!.SetAttributeValue("id", 3);
            Assert.Contains(InstanceXmlValidation.Validate(document.Snapshot()).Messages,
                issue => issue is { IsBlocking: true, Code: "RET" });

            SupplySite Site(SiteKind kind) => graph.Sites.Single(site => site.Kind == kind);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WorkCenterEditsRespectThePlantAndProductionReferences()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                <lotSizingInstance name="Postes">
                  <supplyChain planningHorizon="2">
                    <plants>
                      <plant id="1"><workCenters><workCenter id="01" name="Assemblage"/></workCenters></plant>
                      <plant id="2"><workCenters><workCenter id="2" name="Contrôle"/></workCenters></plant>
                      <plant id="3"><warehouse name="Stock"/></plant>
                    </plants>
                    <productionRoutings><productionRouting plantId="1"><workCenters>
                      <workCenterReference plantId="1" workCenterId="1"/>
                      <workCenterReference plantId="1" workCenterId="2"/>
                      <workCenterReference plantId="2" workCenterId="3"/>
                    </workCenters></productionRouting></productionRoutings>
                  </supplyChain>
                </lotSizingInstance>
                """);
            var document = GuidedInstanceDocument.Load(path);
            var plant = document.Root.Descendants("plant").First();
            var first = plant.Descendants("workCenter").Single();
            Assert.Contains("au moins un", GuidedNetworkEdits.WorkCenterRemovalProblem(document.Root, plant, first));

            var added = GuidedNetworkEdits.AddWorkCenter(document, plant, "  Conditionnement  ");
            Assert.Equal(3, (int?)added.Attribute("id"));
            Assert.Equal("Conditionnement", (string?)added.Attribute("name"));
            Assert.Contains("utilisé", GuidedNetworkEdits.WorkCenterRemovalProblem(document.Root, plant, first));
            Assert.Null(GuidedNetworkEdits.WorkCenterRemovalProblem(document.Root, plant, added));

            var originalCapacity = new XElement("capacityConstraint", new XElement("values", 110), new XElement("values", 120));
            added.Add(originalCapacity);
            var duplicate = GuidedNetworkEdits.AddWorkCenter(document, plant, "Copie", added);
            Assert.Equal(4, (int?)duplicate.Attribute("id"));
            var duplicateCapacity = duplicate.Element("capacityConstraint")!;
            Assert.True(XNode.DeepEquals(originalCapacity, duplicateCapacity));
            duplicateCapacity.Element("values")!.Value = "90";
            Assert.Equal("110", originalCapacity.Element("values")!.Value);
            Assert.Null(GuidedNetworkEdits.AddWorkCenter(document, plant, "Sans capacité").Element("capacityConstraint"));
            duplicateCapacity.Element("values")!.Value = "-90";
            Assert.False(GuidedNetworkEdits.CanCopyWorkCenterCapacities(document.Root, duplicate));
            Assert.Throws<InvalidOperationException>(() => GuidedNetworkEdits.AddWorkCenter(document, plant, "Invalide", duplicate));

            var emptyPlant = document.Root.Descendants("plant").Last();
            var firstCenter = GuidedNetworkEdits.AddWorkCenter(document, emptyPlant, "Découpe");
            Assert.Same(emptyPlant.Element("workCenters"), firstCenter.Parent);
            Assert.Equal(1, (int?)firstCenter.Attribute("id"));
            Assert.NotNull(GuidedNetworkEdits.WorkCenterRemovalProblem(document.Root, plant, firstCenter));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("multi")]
    [InlineData("last")]
    [InlineData("family")]
    [InlineData("profile")]
    [InlineData("duplicate")]
    public void WorkCenterRemovalPlansOnlySafeProductionChanges(string scenario)
    {
        var root = XElement.Parse("""
            <lotSizingInstance>
              <supplyChain>
                <plants>
                  <plant id="1"><workCenters><workCenter id="1"/><workCenter id="2"/></workCenters></plant>
                  <plant id="2"><workCenters><workCenter id="1"/></workCenters></plant>
                </plants>
                <productionRoutings>
                  <productionRouting id="5" plantId="1" operationOrderConfirmed="true"><workCenters>
                    <workCenterReference plantId="1" workCenterId="1"/>
                    <workCenterReference plantId="1" workCenterId="2"/>
                  </workCenters></productionRouting>
                </productionRoutings>
                <productionCharacteristics>
                  <productionCharacteristic itemId="4"><workCenter plantId="1" workCenterId="1"/></productionCharacteristic>
                  <productionCharacteristic itemId="4"><workCenter plantId="2" workCenterId="1"/></productionCharacteristic>
                </productionCharacteristics>
              </supplyChain>
            </lotSizingInstance>
            """);
        var chain = root.Element("supplyChain")!;
        var plant = root.Descendants("plant").First();
        var post = plant.Descendants("workCenter").First();
        var route = root.Descendants("productionRouting").Single();
        var retained = route.Descendants("workCenterReference").Last();
        switch (scenario)
        {
            case "last":
                retained.Remove();
                break;
            case "family":
                chain.Add(XElement.Parse("<productionSetupFamilies><productionSetupFamily id='1'><workCenter plantId='1' workCenterId='1'/></productionSetupFamily></productionSetupFamilies>"));
                break;
            case "profile":
                post.Add(new XElement("schedulingProfile"));
                break;
            case "duplicate":
                post.AddAfterSelf(new XElement(post));
                break;
        }
        var before = root.ToString();
        var (problem, dependents) = GuidedNetworkEdits.PlanWorkCenterRemoval(root, plant, post);

        Assert.Equal(before, root.ToString());
        if (scenario != "multi")
        {
            Assert.NotNull(problem);
            Assert.Empty(dependents);
            return;
        }

        Assert.Null(problem);
        Assert.Equal(2, dependents.Length);
        XElement[] references = [.. route.Descendants("workCenterReference")];
        Assert.Contains(references[0], dependents);
        Assert.DoesNotContain(retained, dependents);
        dependents.Remove();
        post.Remove();
        Assert.Same(retained, Assert.Single(route.Descendants("workCenterReference")));
        Assert.Equal("true", (string?)route.Attribute("operationOrderConfirmed"));
        Assert.Equal(2, (int?)Assert.Single(root.Descendants("productionCharacteristic")).Element("workCenter")!.Attribute("plantId"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<productionRoutings><productionRouting id='1' itemId='8' /></productionRoutings>")]
    [InlineData("<componentRequirements><componentRequirement parentItemId='9' componentItemId='8' /></componentRequirements>")]
    [InlineData("<demands><demand itemId='8'/></demands>")]
    [InlineData("<productionSetupFamilies><productionSetupFamily><memberItemIds><itemId>8</itemId></memberItemIds></productionSetupFamily></productionSetupFamilies>")]
    public void ArticleRemovalCleansOnlyPlantDeclarationsAndBlocksBusinessReferences(string dependency)
    {
        var root = XElement.Parse($"""
            <lotSizingInstance>
              <supplyChain>
                <items><item id="8"/><item id="9"/></items>
                <plants>
                  <plant id="1"><manufacturedItemIds><itemId>8</itemId></manufacturedItemIds></plant>
                  <plant id="2"><manufacturedItemIds><itemId>08</itemId><itemId>9</itemId></manufacturedItemIds></plant>
                </plants>
                {dependency}
              </supplyChain>
            </lotSizingInstance>
            """);
        var article = root.Descendants("item").First();
        var before = root.ToString();
        var (problem, dependents) = GuidedNetworkEdits.PlanArticleRemoval(root, article);

        Assert.Equal(before, root.ToString());
        if (dependency.Length > 0)
        {
            Assert.NotNull(problem);
            Assert.Empty(dependents);
            return;
        }

        Assert.Null(problem);
        Assert.Equal(2, dependents.Length);
        dependents.Remove();
        article.Remove();
        var declarations = root.Descendants("manufacturedItemIds").ToArray();
        Assert.Equal(2, declarations.Length);
        Assert.Empty(declarations[0].Elements());
        Assert.Equal("9", Assert.Single(declarations[1].Elements()).Value);
    }

}


