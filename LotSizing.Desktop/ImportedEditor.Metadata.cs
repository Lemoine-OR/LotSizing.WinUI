using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private FrameworkElement InstanceAuthorsCard(XElement root)
    {
        var instance = document;
        var body = new StackPanel { Spacing = 10 };
        var card = InspectorCard(body);
        Populate();
        return card;

        void Populate()
        {
            body.Children.Clear();
            body.Children.Add(BilingualSection("Auteurs", "Authors", Symbol.Contact));
            InstanceBibliography record;
            try { record = InstanceBibliography.Read(root); }
            catch (System.Text.Json.JsonException error)
            {
                body.Children.Add(MetadataText(error.Message));
                return;
            }

            if ((string?)root.Attribute("createdBy") is { Length: > 0 } xmlCredit && xmlCredit != record.AuthorCredit)
                body.Children.Add(MetadataText($"Crédit déclaré dans le XML · {xmlCredit}", $"Credit declared in the XML · {xmlCredit}"));
            var add = new Button { Content = BilingualCommand(Symbol.Add, "Ajouter un auteur", "Add an author") };
            add.Click += async (_, _) => await EditAuthor(record, null);
            if (record.Authors.Length == 0)
                body.Children.Add(MetadataText("Aucun auteur renseigné.", "No authors entered."));
            for (var index = 0; index < record.Authors.Length; index++)
            {
                var position = index;
                var author = record.Authors[index];
                var text = new StackPanel { Spacing = 3, Children =
                {
                    new TextBlock { Text = author.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                    MetadataText(string.Join(" · ", new[] { author.Affiliation, author.Orcid, author.Email }.Where(value => !string.IsNullOrWhiteSpace(value))))
                } };
                var edit = new Button { Content = new SymbolIcon(Symbol.Edit) };
                var remove = new Button { Content = new SymbolIcon(Symbol.Delete) };
                UiLanguage.Attach(edit, AutomationProperties.NameProperty, $"Modifier {author.Name}", $"Edit {author.Name}");
                UiLanguage.Attach(remove, AutomationProperties.NameProperty, $"Retirer {author.Name}", $"Remove {author.Name}");
                UiLanguage.Attach(edit, ToolTipService.ToolTipProperty, $"Modifier {author.Name}", $"Edit {author.Name}");
                UiLanguage.Attach(remove, ToolTipService.ToolTipProperty, $"Retirer {author.Name}", $"Remove {author.Name}");
                edit.Click += async (_, _) => await EditAuthor(record, position);
                remove.Click += async (_, _) =>
                {
                    var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiLanguage.Text("Retirer cet auteur ?", "Remove this author?"),
                        Content = MetadataText(author.Name), PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                        DefaultButton = ContentDialogButton.Close };
                    if (!IsCurrent())
                        return;
                    var baseline = instance!.Snapshot();
                    if (await dialog.ShowAsync() == ContentDialogResult.Primary && IsCurrent() && instance.Snapshot() == baseline)
                        Save(record with { Authors = record.Authors.Where((_, i) => i != position).ToArray() }, UiLanguage.Text("Retrait d’un auteur", "Removed an author"));
                };
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { edit, remove } };
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new SymbolIcon(Symbol.Contact) { Foreground = Brush(39, 105, 163), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(text, 1);
                Grid.SetColumn(actions, 2);
                row.Children.Add(icon);
                row.Children.Add(text);
                row.Children.Add(actions);
                body.Children.Add(InspectorCard(row));
            }
            body.Children.Add(add);
            body.Children.Add(BilingualSection("Publication source", "Source publication", Symbol.Library));
            if (record.Citation is { } citation)
            {
                body.Children.Add(new TextBlock { Text = citation.Title, TextWrapping = TextWrapping.Wrap,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                var details = string.Join(" · ", new[] { citation.Venue, citation.Year,
                    string.IsNullOrWhiteSpace(citation.Pages) ? "" : $"Pages {citation.Pages}",
                    string.IsNullOrWhiteSpace(citation.Doi) ? "" : $"DOI {citation.Doi}", citation.Url }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                if (details.Length > 0)
                    body.Children.Add(MetadataText(details));
            }
            var reference = new Button { Content = BilingualCommand(record.Citation is null ? Symbol.Add : Symbol.Edit,
                record.Citation is null ? "Renseigner une publication" : "Modifier la référence",
                record.Citation is null ? "Add a publication" : "Edit the citation") };
            reference.Click += async (_, _) => await EditCitation(record);
            body.Children.Add(reference);
        }

        bool IsCurrent() => !busy && instance is not null && document == instance && instance.Root == root && IsWithin(card, Fields);

        void Save(InstanceBibliography record, string action, bool updateCredit = true)
        {
            record.Save(root, updateCredit);
            Changed(action);
            Populate();
        }

        async System.Threading.Tasks.Task EditAuthor(InstanceBibliography record, int? position)
        {
            if (!IsCurrent())
                return;
            var baseline = instance!.Snapshot();
            var author = position is int index ? record.Authors[index] : new("", "", "");
            var name = BibliographyField("Nom complet", "Full name", author.Name);
            var affiliation = BibliographyField("Affiliation", "Affiliation", author.Affiliation);
            var orcid = BibliographyField("ORCID", "ORCID", author.Orcid);
            var email = BibliographyField("Courriel", "Email", author.Email);
            var dialog = BibliographyDialog(position.HasValue ? UiLanguage.Text("Modifier l’auteur", "Edit the author")
                : UiLanguage.Text("Ajouter un auteur", "Add an author"), name, affiliation, orcid, email);
            name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
            dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsCurrent() || instance.Snapshot() != baseline)
                return;
            var authors = record.Authors.ToList();
            var value = new InstanceAuthor(name.Text.Trim(), affiliation.Text.Trim(), orcid.Text.Trim(), email.Text.Trim());
            if (position is int existing)
                authors[existing] = value;
            else
                authors.Add(value);
            Save(record with { Authors = authors.ToArray() }, position.HasValue ? UiLanguage.Text("Modification d’un auteur", "Edited an author")
                : UiLanguage.Text("Ajout d’un auteur", "Added an author"));
        }

        async System.Threading.Tasks.Task EditCitation(InstanceBibliography record)
        {
            if (!IsCurrent())
                return;
            var baseline = instance!.Snapshot();
            var citation = record.Citation ?? new("", "", "", "", "");
            var title = BibliographyField("Titre de l’article ou du document", "Article or document title", citation.Title);
            var venue = BibliographyField("Revue, conférence ou éditeur", "Journal, conference or publisher", citation.Venue);
            var year = BibliographyField("Année", "Year", citation.Year);
            var doi = BibliographyField("DOI", "DOI", citation.Doi);
            var url = BibliographyField("Lien de la publication", "Publication link", citation.Url);
            var pages = BibliographyField("Pages", "Pages", citation.Pages);
            UiLanguage.Attach(pages, TextBox.PlaceholderTextProperty, "Ex. 123–138", "E.g. 123–138");
            var dialog = BibliographyDialog(UiLanguage.Text("Publication source", "Source publication"), title, venue, year, pages, doi, url);
            if (record.Citation is not null)
                dialog.SecondaryButtonText = UiLanguage.Text("Retirer la référence", "Remove the citation");
            void CheckTitle() => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(title.Text);
            title.TextChanged += (_, _) => CheckTitle();
            CheckTitle();
            var result = await dialog.ShowAsync();
            if (!IsCurrent() || instance.Snapshot() != baseline)
                return;
            if (result == ContentDialogResult.Primary)
                Save(record with { Citation = new(title.Text.Trim(), venue.Text.Trim(), year.Text.Trim(), doi.Text.Trim(), url.Text.Trim(), pages.Text.Trim()) },
                    UiLanguage.Text("Modification de la publication source", "Edited the source publication"), updateCredit: false);
            else if (result == ContentDialogResult.Secondary)
                Save(record with { Citation = null }, UiLanguage.Text("Retrait de la publication source", "Removed the source publication"), updateCredit: false);
        }
    }

    private static TextBox BibliographyField(string french, string english, string? value) =>
        UiLanguage.Attach(new TextBox { Text = value ?? "" }, TextBox.HeaderProperty, french, english);

    private ContentDialog BibliographyDialog(string title, params TextBox[] fields)
    {
        var content = new StackPanel { Spacing = 8 };
        foreach (var field in fields)
            content.Children.Add(field);
        return new ContentDialog { XamlRoot = XamlRoot, Title = title,
            Content = new ScrollViewer { MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content },
            PrimaryButtonText = UiLanguage.Text("Enregistrer", "Save"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel") };
    }

    private static TextBlock MetadataText(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static TextBlock MetadataText(string french, string english) =>
        UiLanguage.Attach(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, french, english);

    private FrameworkElement MetadataCard(string title, Symbol icon, UIElement[] controls, string? english = null)
    {
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(english is null ? SiteSectionTitle(title, icon) : BilingualSection(title, english, icon));
        foreach (var control in controls)
            content.Children.Add(control);
        return InspectorCard(content);
    }

    private UIElement[] TakeMetadataFields()
    {
        var controls = Fields.Children.ToArray();
        Fields.Children.Clear();
        return controls;
    }

    private FrameworkElement MetadataLinks(UIElement[] controls, bool horizonPage)
    {
        if (!horizonPage)
            return MetadataCard("Informations liées", Symbol.List, [PlanningColumns(controls.Cast<FrameworkElement>().ToArray())], "Related information");

        var groups = new StackPanel { Spacing = 8 };
        foreach (var group in controls.GroupBy(control => ((control as Button)?.Tag as string) switch
        {
            "items" or "componentRequirements" or "productionRoutings" or "productionCharacteristics" or "productionSetupFamilies"
                => (French: "Articles et production", English: "Items and production"),
            "plants" or "standaloneWarehouses" or "distributionCenters" or "inventories"
                => (French: "Sites et stocks", English: "Sites and inventory"),
            "suppliers" or "supplierDeliveries" or "transportResources" or "transportLanes" or "transportAssignments"
                => (French: "Achats et transport", English: "Purchasing and transport"),
            _ => (French: "Autres paramètres", English: "Other settings")
        }))
        {
            var shortcuts = PlanningColumns(group.Cast<FrameworkElement>().ToArray());
            shortcuts.MaxWidth = 825;
            groups.Children.Add(UiLanguage.Attach(new Expander
            {
                Content = shortcuts, IsExpanded = true, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            }, Expander.HeaderProperty, group.Key.French, group.Key.English));
        }
        return MetadataCard("Rubriques du modèle", Symbol.List, [groups], "Model sections");
    }

    private FrameworkElement TransportFormatDetails(string version)
    {
        var explanation = version switch
        {
            "2" => ("Chaque liaison est définie une seule fois. Plusieurs moyens peuvent y être affectés, chacun avec son propre délai.",
                "Each lane is defined once. Several resources can be assigned to it, each with its own lead time."),
            "1" => ("Dans cet ancien format, les liaisons sont définies à l’intérieur de chaque moyen de transport.",
                "In this older format, lanes are defined inside each transport resource."),
            "" => ("Le fichier ne porte pas de numéro de format de transport.", "The file has no transport format version."),
            _ => ("Le fichier indique une version du format de transport que l’application ne reconnaît pas.",
                "The file specifies a transport format version that the application does not recognise.")
        };
        return new Expander
        {
            Header = BilingualCommand(Symbol.Setting, "Format XML des liaisons de transport", "Transport lane XML format"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Spacing = 8, Children =
            {
                UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty,
                    version.Length == 0 ? "Version non indiquée" : $"Version {version}",
                    version.Length == 0 ? "Version not specified" : $"Version {version}"),
                MetadataText(explanation.Item1, explanation.Item2),
                MetadataText("Ce numéro concerne l’enregistrement des données. Les moyens et délais se règlent dans la rubrique Transport.",
                    "This number describes the file format. Edit resources and lead times in Transport.")
            } }
        };
    }
}
