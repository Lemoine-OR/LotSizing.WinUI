using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using System.Xml.Serialization;
using LotSizingDataModel.Instance;

namespace LotSizing.Validation;

/// <summary>Edits the serialized instance contract as a navigable set of records and fields.</summary>
public sealed class GuidedInstanceDocument
{
    private static readonly Lazy<XmlSchemaSet> Contract = new(CreateContract);
    private readonly XDocument document;

    private GuidedInstanceDocument(XDocument document)
    {
        this.document = document;
        Root = document.Root ?? throw new InvalidDataException("Le document ne contient aucune instance.");
        if (Root.Name != "lotSizingInstance")
            throw new InvalidDataException("Le fichier ne contient pas une instance LotSizing.");
    }

    public XElement Root { get; }

    public static GuidedInstanceDocument Load(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });
        var xml = LotSizingDataModel.Core.Serialization.TransportXmlMigration.ReadAndMigrate(reader);
        return new GuidedInstanceDocument(xml);
    }

    public static GuidedInstanceDocument Parse(string xml)
    {
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });
        return new GuidedInstanceDocument(LotSizingDataModel.Core.Serialization.TransportXmlMigration.ReadAndMigrate(reader));
    }

    public void ReplaceContent(GuidedInstanceDocument source)
    {
        if (ReferenceEquals(this, source))
            return;

        foreach (var node in document.Nodes().Where(node => node != Root).ToArray())
            node.Remove();

        Root.ReplaceAttributes(source.Root.Attributes());
        Root.ReplaceNodes(source.Root.Nodes());
        Root.AddBeforeSelf(source.Root.NodesBeforeSelf().ToArray());
        Root.AddAfterSelf(source.Root.NodesAfterSelf().ToArray());
    }

    public static GuidedInstanceDocument ParseSnapshot(string snapshot) =>
        new(XDocument.Parse(snapshot, LoadOptions.PreserveWhitespace));

    public string Snapshot() => document.ToString(SaveOptions.DisableFormatting);

    public GuidedInstanceDocument CreateEditableCopy()
    {
        var copy = new GuidedInstanceDocument(new XDocument(document));
        copy.RecoverManufacturedItems();
        _ = copy.Members(copy.Root);
        return copy;
    }

    private void RecoverManufacturedItems()
    {
        if (Root.Element("supplyChain") is not { } chain)
            return;

        var routesByPlant = GuidedSupplyNetwork.Records(chain, "productionRoutings")
            .ToLookup(route => GuidedSupplyNetwork.Id(route, "plantId"));
        foreach (var plant in GuidedSupplyNetwork.Records(chain, "plants"))
        {
            if (GuidedSupplyNetwork.Id(plant) is not > 0 || plant.Element("manufacturedItemIds") is not null)
                continue;

            var itemIds = routesByPlant[GuidedSupplyNetwork.Id(plant)]
                .Select(route => GuidedSupplyNetwork.Id(route, "itemId")).OfType<int>().Where(id => id > 0)
                .Distinct().ToArray();
            if (itemIds.Length == 0)
                continue;

            var member = Members(plant).First(entry => !entry.IsAttribute && entry.Name == "manufacturedItemIds");
            AddChild(plant, member).Add(itemIds.Select(id => new XElement("itemId", id)));
        }
    }

    public static string SaveNewCopy(string snapshot, string folder, string sourceName)
    {
        var baseName = Path.GetFileNameWithoutExtension(sourceName);
        for (var number = 1; ; number++)
        {
            var name = number == 1 ? $"{baseName} - copie.xml" : $"{baseName} - copie {number}.xml";
            var destination = Path.Combine(folder, name);
            if (File.Exists(destination))
                continue;

            // Stage on the same volume and never replace an existing file.
            var staging = Path.Combine(folder, $".lotsizing-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(staging, snapshot, new System.Text.UTF8Encoding(false));
                try
                {
                    File.Move(staging, destination);
                    return destination;
                }
                catch (IOException) when (File.Exists(destination))
                {
                    // Another writer claimed this name. Try the next available copy.
                }
            }
            finally
            {
                File.Delete(staging);
            }
        }
    }

    public IReadOnlyList<GuidedMember> Members(XElement element)
    {
        var schema = FindDeclaration(element);
        if (schema?.ElementSchemaType is not XmlSchemaComplexType complex)
            return [];

        var members = new List<GuidedMember>();
        foreach (XmlSchemaAttribute attribute in complex.AttributeUses.Values)
        {
            var name = ToName(attribute.QualifiedName);
            members.Add(new GuidedMember(name, true, false, false,
                attribute.FixedValue ?? attribute.DefaultValue ?? Options(attribute.AttributeSchemaType).FirstOrDefault() ?? DefaultValue(attribute.AttributeSchemaType?.Datatype), Options(attribute.AttributeSchemaType)));
        }

        foreach (var (child, repeated) in GetChildren(complex.ContentTypeParticle, false))
        {
            var name = ToName(child.QualifiedName);
            var isRecord = child.ElementSchemaType is XmlSchemaComplexType childType &&
                (childType.AttributeUses.Count > 0 || GetChildren(childType.ContentTypeParticle, false).Any());
            members.Add(new GuidedMember(name, false, repeated, isRecord,
                child.FixedValue ?? child.DefaultValue ?? Options(child.ElementSchemaType).FirstOrDefault() ?? DefaultValue(child.ElementSchemaType?.Datatype), Options(child.ElementSchemaType)));
        }
        return members;
    }

    public XmlSchemaDatatype? ScalarDatatype(XObject target) => target switch
    {
        XElement element => FindDeclaration(element)?.ElementSchemaType?.Datatype,
        XAttribute { Parent: XElement owner } attribute when FindDeclaration(owner)?.ElementSchemaType is XmlSchemaComplexType type =>
            (type.AttributeUses[new XmlQualifiedName(attribute.Name.LocalName, attribute.Name.NamespaceName)] as XmlSchemaAttribute)?.AttributeSchemaType?.Datatype,
        _ => null
    };

    public XElement AddChild(XElement destination, GuidedMember member)
    {
        var created = new XElement(member.Name, member.IsRecord ? null : member.DefaultValue);
        var siblings = Members(destination).Where(candidate => !candidate.IsAttribute).Select(candidate => candidate.Name).ToList();
        var target = siblings.IndexOf(member.Name);
        var next = destination.Elements().FirstOrDefault(element => siblings.IndexOf(element.Name) > target);
        if (next is null)
            destination.Add(created);
        else
            next.AddBeforeSelf(created);
        return created;
    }

    private static XmlSchemaElement? FindDeclaration(XElement element)
    {
        var route = element.AncestorsAndSelf().Reverse().ToArray();
        var rootName = new XmlQualifiedName(route[0].Name.LocalName, route[0].Name.NamespaceName);
        var declaration = Contract.Value.GlobalElements[rootName] as XmlSchemaElement;
        foreach (var part in route.Skip(1))
        {
            if (declaration?.ElementSchemaType is not XmlSchemaComplexType complex)
                return null;
            declaration = GetChildren(complex.ContentTypeParticle, false)
                .Select(entry => entry.Element)
                .FirstOrDefault(child => ToName(child.QualifiedName) == part.Name);
        }
        return declaration;
    }

    private static IEnumerable<(XmlSchemaElement Element, bool Repeated)> GetChildren(XmlSchemaParticle? particle, bool repeated)
    {
        switch (particle)
        {
            case XmlSchemaElement child:
                yield return (child, repeated || child.MaxOccurs > 1);
                break;
            case XmlSchemaGroupBase group:
                foreach (var nested in group.Items.OfType<XmlSchemaParticle>())
                {
                    foreach (var result in GetChildren(nested, repeated || group.MaxOccurs > 1))
                        yield return result;
                }
                break;
            case XmlSchemaGroupRef reference:
                foreach (var result in GetChildren(reference.Particle, repeated || reference.MaxOccurs > 1))
                    yield return result;
                break;
        }
    }

    private static XName ToName(XmlQualifiedName name) => XName.Get(name.Name, name.Namespace);

    private static IReadOnlyList<string> Options(XmlSchemaType? type)
    {
        if (type is XmlSchemaSimpleType { Content: XmlSchemaSimpleTypeRestriction restriction })
        {
            var values = restriction.Facets.OfType<XmlSchemaEnumerationFacet>()
                .Select(facet => facet.Value ?? "").ToArray();
            if (values.Length > 0)
                return values;
        }
        return type?.Datatype?.TypeCode == XmlTypeCode.Boolean ? ["true", "false"] : [];
    }

    private static string DefaultValue(XmlSchemaDatatype? type) => type?.TypeCode switch
    {
        XmlTypeCode.Boolean => "false",
        XmlTypeCode.Decimal or XmlTypeCode.Double or XmlTypeCode.Float or XmlTypeCode.Int or XmlTypeCode.Integer
            or XmlTypeCode.Long or XmlTypeCode.UnsignedInt or XmlTypeCode.Short => "0",
        _ => ""
    };

    private static XmlSchemaSet CreateContract()
    {
        var mapping = new XmlReflectionImporter().ImportTypeMapping(typeof(LotSizingInstance));
        var schemas = new XmlSchemas();
        new XmlSchemaExporter(schemas).ExportTypeMapping(mapping);
        var contract = new XmlSchemaSet { XmlResolver = null };
        foreach (XmlSchema schema in schemas)
            contract.Add(schema);
        contract.Compile();
        return contract;
    }
}

public sealed record GuidedMember(XName Name, bool IsAttribute, bool IsRepeated, bool IsRecord, string DefaultValue,
    IReadOnlyList<string> Options);
