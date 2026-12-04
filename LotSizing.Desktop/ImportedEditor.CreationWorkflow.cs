using System.Xml.Linq;
using LotSizing.Validation;
using LotSizingDataModel.Core;
using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private static readonly (string Title, string EnglishTitle, string Instructions, string EnglishInstructions, int Sheet)[] CreationSteps =
    [
        ("Identité et horizon", "Identity and horizon", "Nommez l’instance, puis définissez le nombre de périodes. Ajoutez les auteurs si nécessaire.", "Name the instance and set the number of periods. Add authors if needed.", 0),
        ("Articles et nomenclatures", "Items and bills of materials", "Ajoutez les articles du catalogue. Vous pourrez ensuite composer les nomenclatures à partir de ces articles.", "Add catalogue items. You can then use them to build bills of materials.", 1),
        ("Sites et ressources", "Sites and resources", "Déclarez les usines, les entrepôts, les articles fabriqués et stockés, puis renseignez les gammes et capacités utiles.", "Declare plants, warehouses, manufactured items and stocked items, then enter routings and capacities.", 3),
        ("Distribution", "Distribution", "Déclarez les centres et leurs articles, puis saisissez les demandes dans la grille des périodes.", "Set up centres and their items, then enter demand in the period grid.", 2),
        ("Transport", "Transport", "Créez les moyens et les liaisons, puis affectez les moyens et les articles autorisés.", "Create transport resources and lanes, then assign resources and eligible items.", 4),
        ("Achats", "Purchasing", "Déclarez les fournisseurs, puis ajoutez leurs livraisons pour les articles et sites déjà saisis.", "Create suppliers, then add deliveries for the items and sites already entered.", 5),
        ("Objectifs", "Objectives", "Choisissez les critères et, si nécessaire, renseignez le budget et la trésorerie.", "Choose the criteria and enter any relevant budget and cash flow settings.", 6),
        ("Vérification et enregistrement", "Validation and saving", "Contrôlez la cohérence de l’instance. Les diagnostics ouvrent les fiches à corriger.", "Validate the instance. Diagnostics open the forms where corrections are needed.", 0)
    ];

    private bool creationWorkflow;
    private bool selectingCreationStep;
    private int creationStep;
    internal bool IsCreationWorkflow => creationWorkflow;

    internal void EnsureCreationWorkflow()
    {
        if (creationWorkflow)
            return;

        var now = DateTime.UtcNow;
        var instance = new LotSizingInstance(Guid.NewGuid().ToString("D"), new SupplyChain(12), "Nouvelle instance")
        {
            CreatedAtUtc = now,
            ModifiedAtUtc = now
        };
        var xml = LotSizingInstanceXmlSerializer.SerializeToString(instance,
            validateBeforeSerialization: false, validateCurrentFingerprint: false);
        var draft = GuidedInstanceDocument.Parse(xml).CreateEditableCopy();
        creationWorkflow = true;
        UiLanguage.Attach(WorkbookTitle, TextBlock.TextProperty, "Créer une instance", "Create an instance");
        UiLanguage.Attach(SaveLabel, TextBlock.TextProperty, "Enregistrer l’instance", "Save the instance");
        UiLanguage.Attach(SaveButton, AutomationProperties.NameProperty, "Enregistrer l’instance", "Save the instance");
        WorkbookTabs.Visibility = Visibility.Collapsed;
        CreationNavigation.Visibility = Visibility.Visible;
        selectingCreationStep = true;
        CreationStepPicker.ItemsSource = CreationSteps.Select((step, index) =>
            UiLanguage.AttachDynamic(new ComboBoxItem(), ContentControl.ContentProperty,
                () => $"{index + 1}. {UiLanguage.Text(step.Title, step.EnglishTitle)}")).ToArray();
        selectingCreationStep = false;
        Load(draft, "instance.xml", null, isUnsaved: true);
        UiLanguage.Attach(SourceLabel, TextBlock.TextProperty, "Brouillon de planification", "Planning draft");
        GoToCreationStep(0);
    }

    // Keep interactive controls in place when the user switches languages.
    private static StackPanel BilingualCommand(Symbol icon, string french, string english)
    {
        var command = SupplierCommand(icon, french);
        UiLanguage.Attach(command.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, french, english);
        return command;
    }

    private static StackPanel BilingualSection(string french, string english, Symbol icon)
    {
        var heading = SiteSectionTitle(french, icon);
        UiLanguage.Attach(heading.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, french, english);
        return heading;
    }

    private static Border BilingualBanner(Symbol icon, string frenchTitle, string englishTitle,
        string frenchDescription, string englishDescription)
    {
        var banner = PlanningBanner(icon, frenchTitle, frenchDescription);
        var body = (StackPanel)banner.Child;
        var heading = (StackPanel)body.Children[0];
        UiLanguage.Attach(heading.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, frenchTitle, englishTitle);
        UiLanguage.Attach(body.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, frenchDescription, englishDescription);
        return banner;
    }

    private static Button BilingualRow(FrameworkElement icon, string frenchTitle, string englishTitle,
        string frenchDescription, string englishDescription, string frenchDetail, string englishDetail)
    {
        var button = PlanningRow(icon, frenchTitle, frenchDescription, frenchDetail);
        var row = (Grid)button.Content;
        var labels = row.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().ToArray();
        UiLanguage.Attach(labels[0], TextBlock.TextProperty, frenchTitle, englishTitle);
        UiLanguage.Attach(labels[1], TextBlock.TextProperty, frenchDescription, englishDescription);
        UiLanguage.Attach(row.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, frenchDetail, englishDetail);
        UiLanguage.AttachDynamic(button, AutomationProperties.NameProperty,
            () => $"{UiLanguage.Text(frenchTitle, englishTitle)} · {UiLanguage.Text(frenchDescription, englishDescription)}");
        return button;
    }

    private void OnCreationStepChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!selectingCreationStep && !busy && CreationStepPicker.SelectedIndex >= 0)
            GoToCreationStep(CreationStepPicker.SelectedIndex);
    }

    private void OnCreationPrevious(object sender, RoutedEventArgs args) => GoToCreationStep(creationStep - 1);
    private void OnCreationNext(object sender, RoutedEventArgs args) => GoToCreationStep(creationStep + 1);

    private void GoToCreationStep(int target)
    {
        if (busy || document?.Root.Element("supplyChain") is not XElement chain || target < 0 || target >= CreationSteps.Length)
            return;
        var step = CreationSteps[target];
        UpdateCreationStep(target);

        OpenSheet(step.Sheet);
        if (target == 0)
        {
            Open(document.Root);
            return;
        }
        if (target == CreationSteps.Length - 1)
            RenderCreationReview(chain);
    }

    private void UpdateCreationStep(int target)
    {
        creationStep = target;
        CreationProgress.Value = target + 1;
        selectingCreationStep = true;
        CreationStepPicker.SelectedIndex = target;
        selectingCreationStep = false;
        var step = CreationSteps[target];
        UiLanguage.AttachDynamic(CreationInstructions, TextBlock.TextProperty,
            () => UiLanguage.Format("Étape {0} sur {1} · {2}", "Step {0} of {1} · {2}", target + 1,
                CreationSteps.Length, UiLanguage.Text(step.Instructions, step.EnglishInstructions)));
        CreationPrevious.IsEnabled = target > 0;
        CreationNext.Visibility = target == CreationSteps.Length - 1 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddCreationSettingLink(XElement currentElement, XElement chain)
    {
        var isIdentity = currentElement == document?.Root;
        if (!creationWorkflow || creationStep != 0 || (!isIdentity && currentElement != chain))
            return;

        var toggle = new Button
        {
            Content = BilingualCommand(isIdentity ? Symbol.Calendar : Symbol.Contact,
                isIdentity ? "Définir l’horizon" : "Revenir à l’identité de l’instance",
                isIdentity ? "Set the horizon" : "Back to instance details")
        };
        toggle.Click += (_, _) => { if (!busy && document is not null) Open(isIdentity ? chain : document.Root); };
        Fields.Children.Insert(0, toggle);
    }

    private void RenderCreationReview(XElement chain)
    {
        current = null;
        fields.Clear();
        Fields.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        BackButton.IsEnabled = false;
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Vérification et enregistrement", "Validation and saving");
        var overview = new StackPanel { Spacing = 8 };
        var periods = GuidedSupplyNetwork.Id(chain, "planningHorizon");
        var banner = BilingualBanner(Symbol.Accept, "Vérifier l’instance", "Validate the instance", "", "");
        UiLanguage.AttachDynamic(((StackPanel)banner.Child).Children.OfType<TextBlock>().Single(),
            TextBlock.TextProperty, () => UiLanguage.Format(
                "Horizon de {0} périodes · Ouvrez une rubrique pour compléter les données avant l’enregistrement.",
                "Horizon of {0} periods · Open a section to complete the data before saving.", periods));
        Fields.Children.Add(banner);
        var metrics = new (string Label, string EnglishLabel, string Collection, int Step, Symbol Icon)[]
        {
            ("Articles", "Items", "items", 1, Symbol.List), ("Usines", "Plants", "plants", 2, Symbol.MapPin),
            ("Entrepôts autonomes", "Standalone warehouses", "standaloneWarehouses", 2, Symbol.Home),
            ("Centres de distribution", "Distribution centres", "distributionCenters", 3, Symbol.MapPin),
            ("Séries de demande", "Demand series", "demands", 3, Symbol.Calendar),
            ("Liaisons de transport", "Transport lanes", "transportLanes", 4, Symbol.Link), ("Fournisseurs", "Suppliers", "suppliers", 5, Symbol.Shop)
        };
        foreach (var metric in metrics)
        {
            var count = GuidedSupplyNetwork.Records(chain, metric.Collection).Count();
            var step = CreationSteps[metric.Step];
            var review = BilingualRow(new SymbolIcon(metric.Icon), metric.Label, metric.EnglishLabel,
                step.Title, step.EnglishTitle, $"{count:N0}", $"{count:N0}");
            review.Click += (_, _) => GoToCreationStep(metric.Step);
            overview.Children.Add(review);
        }
        var verify = new Button
        {
            Content = BilingualCommand(Symbol.Accept, "Vérifier la cohérence", "Validate the data"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        verify.Click += Validate;
        overview.Children.Add(verify);
        Fields.Children.Add(InspectorCard(overview));
        FieldsScroll.ChangeView(0, 0, null, true);
    }
}

