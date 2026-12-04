using System.Text.Json;
using System.Xml.Linq;

namespace LotSizing.Validation;

public sealed record InstanceAuthor(string Name, string Affiliation, string Orcid, string Email = "");
public sealed record InstanceCitation(string Title, string Venue, string Year, string Doi, string Url, string Pages = "");

public sealed record InstanceBibliography(InstanceAuthor[] Authors, InstanceCitation? Citation)
{
    private const string Target = "lotsizing-bibliography";

    public static InstanceBibliography Read(XElement root)
    {
        var annotation = Annotation(root);
        var credit = (string?)root.Attribute("createdBy");
        var legacy = string.IsNullOrWhiteSpace(credit) ? [] : new[] { new InstanceAuthor(credit, "", "") };
        if (annotation is null)
            return new(legacy, null);

        var value = JsonSerializer.Deserialize<InstanceBibliography>(annotation.Data);
        if (value is null || value.Authors is null || value.Authors.Any(author => author is null || string.IsNullOrWhiteSpace(author.Name)))
            throw new JsonException("La fiche bibliographique est incomplète.");

        return value;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string AuthorCredit => Credit(Authors);

    public void Save(XElement root, bool updateCredit = true)
    {
        var existing = Annotation(root);
        var value = JsonSerializer.Serialize(this);
        if (existing is null)
            root.AddFirst(new XProcessingInstruction(Target, value));
        else
            existing.Data = value;

        if (updateCredit)
            root.SetAttributeValue("createdBy", Authors.Length == 0 ? null : AuthorCredit);
    }

    private static string Credit(IEnumerable<InstanceAuthor> authors) => string.Join("; ", authors.Select(author => author.Name));

    private static XProcessingInstruction? Annotation(XElement root)
    {
        var entries = root.Nodes().OfType<XProcessingInstruction>().Where(node => node.Target == Target).Take(2).ToArray();
        if (entries.Length > 1)
            throw new JsonException("La fiche bibliographique est présente plusieurs fois.");
        return entries.SingleOrDefault();
    }
}
