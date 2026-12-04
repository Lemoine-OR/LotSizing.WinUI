using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class InstanceBibliographyTests
{
    [Fact]
    public void StructuredAuthorsAndCitationRoundTripWithoutChangingProvenance()
    {
        var document = GuidedInstanceDocument.Parse(
            "<lotSizingInstance createdBy='Ancien crédit'><sourceInformation>Source existante</sourceInformation></lotSizingInstance>");
        Assert.Equal("Ancien crédit", Assert.Single(InstanceBibliography.Read(document.Root).Authors).Name);
        var authors = new InstanceAuthor[] { new("Léa Martin", "Laboratoire A", "0000-0001-1234-5678", "lea@example.org"),
            new("Samir Diallo", "Laboratoire B", "") };
        var citation = new InstanceCitation("Planification multi-sites ?>", "Actes", "2026", "", "", "123–138");
        new InstanceBibliography(authors, citation).Save(document.Root);

        var reopened = GuidedInstanceDocument.Parse(document.Snapshot());
        var details = InstanceBibliography.Read(reopened.Root);
        Assert.Equal(authors, details.Authors);
        Assert.Equal(citation, details.Citation);
        Assert.Equal("Léa Martin; Samir Diallo", (string?)reopened.Root.Attribute("createdBy"));
        Assert.Equal("Source existante", (string?)reopened.Root.Element("sourceInformation"));
    }

    [Fact]
    public void EditingCitationKeepsAnExplicitXmlCreditAndStructuredAuthors()
    {
        var root = new XElement("lotSizingInstance");
        var authors = new InstanceAuthor[] { new("Léa Martin", "Laboratoire A", "") };
        new InstanceBibliography(authors, null).Save(root);
        root.SetAttributeValue("createdBy", "Crédit renseigné dans le XML");
        var details = InstanceBibliography.Read(root);
        (details with { Citation = new("Publication", "", "", "", "") }).Save(root, updateCredit: false);
        Assert.Equal("Crédit renseigné dans le XML", (string?)root.Attribute("createdBy"));
        Assert.Equal(authors, InstanceBibliography.Read(root).Authors);
    }
}
