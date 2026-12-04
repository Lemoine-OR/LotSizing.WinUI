using System.Xml.Linq;
using LotSizingDataModel.Core;
using LotSizingDataModel.Core.LogicalModel;
using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Serialization;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class GuidedInstanceDocumentTests
{
    [Fact]
    public void XmlReplacementPreservesTheRootAndRestoresDocumentLevelMetadata()
    {
        var current = GuidedInstanceDocument.Parse("<?source initial?><lotSizingInstance name='Original'/><!-- fin initiale -->");
        var reference = current.Root;
        var original = current.Snapshot();
        var edited = GuidedInstanceDocument.Parse("<?source modifie?><lotSizingInstance name='Modifié'/><!-- fin modifiée -->");
        var editedSnapshot = edited.Snapshot();

        current.ReplaceContent(edited);
        Assert.Same(reference, current.Root);
        Assert.Equal(editedSnapshot, current.Snapshot());
        Assert.Equal(editedSnapshot, edited.Snapshot());

        current.ReplaceContent(GuidedInstanceDocument.ParseSnapshot(original));
        Assert.Equal(original, current.Snapshot());
    }

    [Fact]
    public void XmlEditRejectsDtd()
    {
        Assert.Throws<System.Xml.XmlException>(() => GuidedInstanceDocument.Parse(
            "<!DOCTYPE lotSizingInstance [<!ENTITY value 'interdit'>]><lotSizingInstance name='&value;'/>"));
    }

    [Fact]
    public void ContractExposesMissingCollectionsAndCopyKeepsSourceIntact()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "instance.xml");
            var chain = new SupplyChain(3);
            chain.Items.Add(new Item(1, "Initial", 0));
            LotSizingInstanceXmlSerializer.SerializeToFile(new LotSizingInstance(chain, name: "Test"), path);
            var original = File.ReadAllText(path);
            var imported = GuidedInstanceDocument.Load(path);
            var document = imported.CreateEditableCopy();
            var supplyChain = Assert.IsType<XElement>(document.Root.Element("supplyChain"));
            var declarations = document.Members(supplyChain);
            Assert.Contains(declarations, member => member.Name == XName.Get("supplierDeliveries") && member.IsRecord);
            Assert.Contains(declarations, member => member.Name == XName.Get("planningHorizon") && member.IsAttribute);
            var items = supplyChain.Element("items")!;
            var declaration = Assert.Single(document.Members(items));
            Assert.True(declaration.IsRepeated);
            var added = document.AddChild(items, declaration);
            added.SetAttributeValue("id", 2);
            added.SetAttributeValue("name", "Ajout");
            var suppliers = supplyChain.Element("suppliers")!;
            var supplier = document.AddChild(suppliers, Assert.Single(document.Members(suppliers)));
            supplier.SetAttributeValue("id", 20);
            supplier.SetAttributeValue("name", "Fournisseur test");
            document.Root.Add(new XElement("extensionMetier", "préservée"));
            var snapshot = document.Snapshot();
            Assert.True(InstanceXmlValidation.Validate(snapshot).IsValid);
            Assert.Single(imported.Root.Element("supplyChain")!.Element("items")!.Elements());
            added.SetAttributeValue("billOfMaterialsLevel", "-1");
            Assert.False(InstanceXmlValidation.Validate(document.Snapshot()).IsValid);
            added.Attribute("billOfMaterialsLevel")!.Remove();
            Assert.True(InstanceXmlValidation.Validate(document.Snapshot()).IsValid);
            GuidedInstanceDocument.SaveNewCopy(snapshot, folder.FullName, "instance.xml");
            GuidedInstanceDocument.SaveNewCopy(snapshot, folder.FullName, "instance.xml");
            Assert.Equal(original, File.ReadAllText(path));
            Assert.True(File.Exists(Path.Combine(folder.FullName, "instance - copie 2.xml")));
            var copy = LotSizingInstanceXmlSerializer.DeserializeFromFile(Path.Combine(folder.FullName, "instance - copie.xml"));
            Assert.Equal(2, copy.SupplyChain.Items.Count);
            Assert.Equal("Fournisseur test", Assert.Single(copy.SupplyChain.Suppliers).Name);
            Assert.Equal("préservée", (string?)XDocument.Load(Path.Combine(folder.FullName, "instance - copie.xml"))
                .Root!.Element("extensionMetier"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void EditableCopyRecoversDeclarationsWithoutConfirmingLegacyOperationOrder()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "legacy.xml");
            File.WriteAllText(path, """
                <lotSizingInstance>
                  <supplyChain>
                    <plants>
                      <plant id="1" />
                      <plant id="2"><manufacturedItemIds><itemId>99</itemId></manufacturedItemIds></plant>
                    </plants>
                    <productionRoutings>
                      <productionRouting id="1" itemId="12" plantId="1">
                        <workCenters>
                          <workCenterReference plantId="1" workCenterId="3" />
                          <workCenterReference plantId="1" workCenterId="1" />
                        </workCenters>
                      </productionRouting>
                      <productionRouting id="2" itemId="12" plantId="1" />
                      <productionRouting id="3" itemId="20" plantId="2" />
                    </productionRoutings>
                  </supplyChain>
                </lotSizingInstance>
                """);
            var imported = GuidedInstanceDocument.Load(path);
            var editable = imported.CreateEditableCopy();

            var sourcePlants = imported.Root.Element("supplyChain")!.Element("plants")!.Elements().ToArray();
            Assert.Null(sourcePlants[0].Element("manufacturedItemIds"));
            var chain = editable.Root.Element("supplyChain")!;
            var plants = chain.Element("plants")!.Elements().ToArray();
            Assert.Equal("12", Assert.Single(plants[0].Element("manufacturedItemIds")!.Elements("itemId")).Value);
            Assert.Equal("99", Assert.Single(plants[1].Element("manufacturedItemIds")!.Elements("itemId")).Value);
            var route = chain.Element("productionRoutings")!.Elements().First();
            Assert.Null(route.Attribute("operationOrderConfirmed"));
            Assert.Equal(new[] { "3", "1" }, route.Element("workCenters")!.Elements().Select(post => (string?)post.Attribute("workCenterId")));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
