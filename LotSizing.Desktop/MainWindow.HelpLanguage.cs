using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private static string T(string french, string english) => UiLanguage.Text(french, english);
    private static Guide[] Guides => UiLanguage.Code switch
    {
        "fr" => FrenchGuides,
        "en" => EnglishGuides,
        _ => EnglishGuides.Select(guide => guide with
        {
            Title = UiLanguageCatalog.Translate(UiLanguage.Code, guide.Title),
            Intro = UiLanguageCatalog.Translate(UiLanguage.Code, guide.Intro),
            Steps = guide.Steps.Select(step => UiLanguageCatalog.Translate(UiLanguage.Code, step)).ToArray(),
            Action = guide.Action is null ? null : UiLanguageCatalog.Translate(UiLanguage.Code, guide.Action)
        }).ToArray()
    };

    private static readonly Guide[] EnglishGuides =
    [
        new("start", "Create your first instance", Symbol.Play, "Follow Kit Atlas from the catalogue through saving and reopening.", "start tutorial demo horizon",
            ["Name the instance and set the planning horizon.", "Add Kit Atlas to the catalogue, then declare it at Usine Lille. Stock it at Stock Lille and Hub Centre.", "Create the supply link to Dépôt Paris and enter 24 units for period 1.", "Declare the Métal Nord delivery, validate the instance, save it and reopen the XML."]),
        new("articles", "Items and bills of materials", Symbol.List, "Set up the item catalogue first.", "bom parent component finished item levels echelon demand",
            ["Open the parent item and choose Add component. Enter the quantity per parent.", "Use the flattened view to total components shared across branches.", "A positive distribution demand gives an item finished-item status. A BOM level describes where it sits in the structure."], "Open items"),
        new("sites", "Sites, inventory and capacity", Symbol.MapPin, "Set up sites and the items they can store.", "plant warehouse stock unlimited closed capacity",
            ["Open the warehouse and add Kit Atlas to its stored items.", "Separate item limits from the overall warehouse limit.", "In a capacity grid, right-click to set Unlimited (∞) or Closed (0)."], "Open sites"),
        new("production", "Configure a production routing", Symbol.Setting, "Kit Atlas is manufactured at Usine Lille on Assemblage final.", "production routing manufacturing work center lead time capacity",
            ["At Usine Lille, add Kit Atlas to Manufactured items.", "Add a routing with a one-period lead time and assign its operation to Assemblage final.", "Set the unit capacity usage to 2 and open Assemblage final to review capacity by period."], "Open the plant"),
        new("distribution", "Enter demand by period", Symbol.Calendar, "Use a distribution centre’s demand grid.", "paris demand excel forecast distribution",
            ["Stock the item at an eligible warehouse such as Hub Centre.", "At Dépôt Paris, add the item. You can use an existing supply link or create one from an eligible warehouse.", "Enter 24 in period 1 for Kit Atlas and check the chart."], "Open distribution"),
        new("network", "Create a flow on the network diagram", Symbol.Link, "Edit a site or flow alongside the diagram.", "flow supply link diagram transport",
            ["Select Hub Centre and add an outbound flow.", "Select Dépôt Paris and Kit Atlas, then create the flow.", "Select Hub Centre again to review inbound and outbound flows."], "Open the diagram"),
        new("transport", "Transport resources and lanes", Symbol.Send, "Create a resource before assigning it to a lane.", "truck rail capacity cost fleet routes distances",
            ["Create a transport resource and set its default lead time.", "Assign an existing resource to a lane and adjust the assignment lead time as needed.", "Select the vehicle icon to open the assignment on the diagram."], "Open transport"),
        new("purchasing", "Declare a supplier delivery", Symbol.Shop, "A delivery links a supplier, an item and a receiving warehouse.", "add a supplier purchasing price delivery",
            ["Create Métal Nord and check that Kit Atlas is stocked at Hub Centre.", "Open Supplier deliveries in Purchasing and declare a delivery.", "Select the supplier, warehouse and item. Open the delivery to edit purchasing parameters."], "Open purchasing"),
        new("objectives", "Objectives, budget and cash flow", Symbol.Setting, "Set the criteria and financial limits relevant to your instance.", "criteria objectives budget period cost",
            ["Open the objective policy to choose the criteria.", "Enter the budget or cash flow settings by period.", "Select a diagnostic to jump to the relevant field."], "Open objectives"),
        new("checks", "Understand a diagnostic", Symbol.Accept, "Validate the instance before saving.", "validation consistency error warning save",
            ["Validate the data. A blocking error prevents saving. A warning highlights data to review.", "Use Go to field when the diagnostic has a destination.", "Validate again, save the XML and reopen it from Imported instance."], "Validate this instance"),
        new("xml", "Edit and validate XML", Symbol.Document, "The XML editor reflects the working instance.", "xml diagnostics apply syntax",
            ["Open the XML editor and enable editing.", "Select a diagnostic to jump to its line.", "Validate and apply to update the forms."]),
        new("math", "Read the formulation and OPL code", Symbol.Calculator, "The active instance supplies the model data.", "latex opl constraints math mod dat",
            ["Review sets and parameters, then select a constraint family.", "Open an equation or copy the family’s LaTeX.", "Use the .mod model with its matching .dat file."])
    ];

    private static readonly string[] LanguageCodes = ["fr", "en", "de", "it"];
    private bool switchingLanguage;

    private void AttachShellLanguage()
    {
        UiLanguage.Attach(WorkspaceCaption, TextBlock.TextProperty, "Espace de travail", "Workspace");
        UiLanguage.Attach(WorkspaceTitle, TextBlock.TextProperty, "Instances de planification", "Planning instances");
        UiLanguage.Attach(WorkspaceDescription, TextBlock.TextProperty, "Préparez vos données de lot-sizing avant de les utiliser dans un modèle de planification.", "Prepare your lot-sizing data for use in a planning model.");
        UiLanguage.Attach(WorkspaceHeroTitle, TextBlock.TextProperty, "Préparer une instance", "Prepare an instance");
        UiLanguage.Attach(WorkspaceHeroDescription, TextBlock.TextProperty, "Créez une instance guidée ou vérifiez un fichier LotSizing existant.", "Create an instance with guided entry or validate an existing LotSizing file.");
        UiLanguage.Attach(CreateCardTitle, TextBlock.TextProperty, "Créer une instance", "Create an instance");
        UiLanguage.Attach(CreateCardDescription, TextBlock.TextProperty, "Définissez l’horizon, ajoutez les articles et les centres, puis renseignez les demandes.", "Set the horizon, add items and centres, then enter demand.");
        UiLanguage.Attach(OpenGuidedEntry, ContentControl.ContentProperty, "Ouvrir la saisie guidée", "Open guided entry");
        UiLanguage.Attach(ImportCardTitle, TextBlock.TextProperty, "Importer une instance", "Import an instance");
        UiLanguage.Attach(ImportCardDescription, TextBlock.TextProperty, "Ouvrez un fichier XML LotSizing pour consulter ses données et ses diagnostics.", "Open a LotSizing XML file to view its data and diagnostics.");
        UiLanguage.Attach(HomeImportButton, ContentControl.ContentProperty, "Choisir un fichier XML", "Choose an XML file");
        UiLanguage.Attach(WorkspaceImportButton, ContentControl.ContentProperty, "Choisir un fichier XML", "Choose an XML file");
        UiLanguage.Attach(EditImportedButton, ContentControl.ContentProperty, "Ouvrir dans la saisie guidée", "Open in the guided editor");
        UiLanguage.Attach(ImportDiagnosticsTab, PivotItem.HeaderProperty, "Diagnostics", "Diagnostics");
        UiLanguage.Attach(ImportItemsTab, PivotItem.HeaderProperty, "Articles", "Items");
        UiLanguage.Attach(ImportCentersTab, PivotItem.HeaderProperty, "Centres", "Centers");
        UiLanguage.Attach(ImportedCenters, ComboBox.HeaderProperty, "Centre de distribution", "Distribution center");
        UiLanguage.Attach(ImportedDemands, ComboBox.HeaderProperty, "Demandes du centre par article", "Center demand by item");
        UiLanguage.Attach(ImportedPeriods, ListView.HeaderProperty, "Quantités par période", "Quantities by period");
        UiLanguage.Attach(XmlInput, TextBox.HeaderProperty, "XML de l’instance", "Instance XML");
        UiLanguage.Attach(Diagnostics, ListView.HeaderProperty, "Diagnostics", "Diagnostics");
        UiLanguage.Attach(XmlEditorSurface, AutomationProperties.NameProperty, "Éditeur de code XML", "XML code editor");
        UiLanguage.Attach(ModelFamily, ComboBox.PlaceholderTextProperty, "Famille de contraintes", "Constraint family");
        UiLanguage.Attach(ModelFamily, AutomationProperties.NameProperty, "Famille de contraintes", "Constraint family");
        UiLanguage.Attach(ModelPrevious, AutomationProperties.NameProperty, "Page précédente", "Previous page");
        UiLanguage.Attach(ModelNext, AutomationProperties.NameProperty, "Page suivante", "Next page");
        UiLanguage.Attach(ImportViewTitle, TextBlock.TextProperty, "Instance importée", "Imported instance");
        UiLanguage.Attach(XmlViewTitle, TextBlock.TextProperty, "Éditeur XML", "XML editor");
        UiLanguage.Attach(LiveXmlButton, ContentControl.ContentProperty, "Instance en cours", "Current instance");
        UiLanguage.Attach(OpenButton, ContentControl.ContentProperty, "Ouvrir un XML", "Open XML file");
        UiLanguage.Attach(ValidateButton, ContentControl.ContentProperty, "Valider le XML", "Validate XML");
        UiLanguage.Attach(EditInstanceXmlButton, ContentControl.ContentProperty, "Modifier le XML de l’instance", "Edit the instance XML");
        UiLanguage.Attach(ApplyInstanceXmlButton, ContentControl.ContentProperty, "Vérifier et appliquer", "Validate and apply");
        UiLanguage.Attach(CancelInstanceXmlButton, ContentControl.ContentProperty, "Abandonner les retouches", "Discard edits");
        UiLanguage.Attach(ModelViewTitle, TextBlock.TextProperty, "Modèle mathématique", "Mathematical model");
        UiLanguage.Attach(ModelParameters, AppBarButton.LabelProperty, "Paramètres", "Parameters");
        UiLanguage.Attach(ModelConstraints, AppBarButton.LabelProperty, "Contraintes", "Constraints");
        UiLanguage.Attach(ModelData, AppBarButton.LabelProperty, "Données (.dat)", "Data (.dat)");
        UiLanguage.Attach(ModelRefreshButton, AppBarButton.LabelProperty, "Actualiser", "Refresh");
    }

    private void InitializeLanguage()
    {
        AttachShellLanguage();
        switchingLanguage = true;
        LanguagePicker.SelectedIndex = Math.Max(0, Array.IndexOf(LanguageCodes, UiLanguage.Code));
        switchingLanguage = false;
        ApplyLanguage();
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs args)
    {
        if (switchingLanguage || LanguagePicker is null || LanguagePicker.SelectedIndex < 0 || LanguagePicker.SelectedIndex >= LanguageCodes.Length || HelpSearch is null)
            return;
        LanguageStatus.Visibility = UiLanguage.Set(LanguageCodes[LanguagePicker.SelectedIndex]) ? Visibility.Collapsed : Visibility.Visible;
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        foreach (var item in Navigation.MenuItems.OfType<NavigationViewItem>())
        {
            item.Content = item.Tag switch
            {
                "home" => T("Accueil", "Home"),
                "draft" => T("Saisie guidée", "Guided entry"),
                "import" => T("Instance importée", "Imported instance"),
                "copy" => T("Modifier la copie", "Edit the copy"),
                "math" => T("Modèle mathématique", "Mathematical model"),
                "xml" => T("Éditeur XML", "XML editor"),
                "help" => T("Aide", "Help"),
                _ => item.Content
            };
        }
        if (demoLoaded)
            HelpDemoView.RefreshHelpExampleLabels();
        if (renderImportLabels is null && importedFileName is null)
            ImportDetails.Text = T("Choisissez un fichier XML LotSizing pour afficher son contenu.", "Choose a LotSizing XML file to view its contents.");
        renderImportLabels?.Invoke();
        RenderImportedPeriods();
        RenderImportedDiagnostics();
        SendXmlEditorLanguage();
        RefreshMathematicalLanguage();
        if (displayedXmlReport is { } xml && xml.Xml == XmlInput.Text && Diagnostics.ItemsSource is not null)
            PresentXmlDiagnostics(xml.Report);
        DraftView.RefreshWorkbookLanguage();
        CopyEditor.RefreshWorkbookLanguage();
        HelpDemoView.RefreshWorkbookLanguage();
        AutomationProperties.SetName(LanguagePicker, T("Langue", "Language"));
        DiagnosticsItem.Content = T("Cohérence des données", "Data validation");
        HelpCenterTitle.Text = T("Centre d’aide", "Help centre");
        HelpCenterIntro.Text = T("Retrouvez une procédure ou ouvrez le parcours Kit Atlas.", "Find a procedure or open the Kit Atlas walkthrough.");
        HelpSearch.PlaceholderText = T("Rechercher une action ou un terme métier", "Search for a task or a planning term");
        HelpPaneTitle.Text = T("Aide de cette fiche", "Help for this page");
        LanguageStatus.Text = T("Préférence non enregistrée.", "Language preference could not be saved.");
        AutomationProperties.SetName(HelpSearch, T("Rechercher dans l’aide", "Search help"));
        AutomationProperties.SetName(HelpClose, T("Fermer l’aide", "Close help"));
        if (HelpCenter.Visibility == Visibility.Visible)
        {
            HelpArticle.Content = null;
            DrawHelpResults();
        }
        else if (HelpPane.Visibility == Visibility.Visible)
            OpenContextHelp(paneGuideKey ?? VisibleWorkbook?.HelpTopic ?? "start", moveFocus: false);
    }
}

