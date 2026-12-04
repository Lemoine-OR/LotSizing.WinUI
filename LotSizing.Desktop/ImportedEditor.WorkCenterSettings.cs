using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Xml.Linq;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private const string WorkCenterIconTarget = "lotsizing-workcenter-icon";

    private static readonly (string Id, string French, string English, Symbol Symbol)[] WorkCenterIcons =
    [
        ("default", "Poste générique", "Generic work centre", Symbol.Setting),
        ("assembly", "Assemblage", "Assembly", Symbol.Repair),
        ("inspection", "Contrôle qualité", "Quality control", Symbol.View),
        ("packaging", "Conditionnement", "Packaging", Symbol.AllApps),
        ("labelling", "Étiquetage", "Labelling", Symbol.Tag),
        ("storage", "Manutention", "Handling", Symbol.Library),
        ("operator", "Opérateur / opératrice", "Operator", Symbol.Contact),
        ("manual", "Poste manuel", "Manual work centre", Symbol.Edit),
        ("team", "Équipe de production", "Production team", Symbol.People),
        ("training", "Formation au poste", "On-the-job training", Symbol.Help),
        ("machine", "Machine automatisée", "Automated machine", Symbol.Play),
        ("maintenance", "Maintenance", "Maintenance", Symbol.Setting),
        ("measurement", "Mesure et essais", "Measurement and testing", Symbol.Find),
        ("camera", "Inspection par caméra", "Camera inspection", Symbol.Camera),
        ("scan", "Lecture et traçabilité", "Scanning and traceability", Symbol.Scan),
        ("sorting", "Tri", "Sorting", Symbol.Sort),
        ("dispatch", "Expédition", "Dispatch", Symbol.Send),
        ("cutting", "Découpe", "Cutting", Symbol.Cut),
        ("cleaning", "Nettoyage", "Cleaning", Symbol.Clear),
        ("weighing", "Pesée", "Weighing", Symbol.Calculator),
        ("painting", "Peinture et finition", "Painting and finishing", Symbol.Highlight),
        ("heat", "Traitement thermique", "Heat treatment", Symbol.Important),
        ("documents", "Préparation documentaire", "Document preparation", Symbol.Document),
        ("logistics", "Logistique interne", "Internal logistics", Symbol.Map)
    ];

    private static Symbol WorkCenterSymbol(XElement center)
    {
        var key = WorkCenterIcon(center)?.Data;
        var index = Array.FindIndex(WorkCenterIcons, icon => icon.Id == key);
        return WorkCenterIcons[Math.Max(0, index)].Symbol;
    }

    private static XProcessingInstruction? WorkCenterIcon(XElement center) =>
        center.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(node => node.Target == WorkCenterIconTarget);

    private async Task EditWorkCenterSettings(XElement plant, XElement center, XamlRoot xamlRoot)
    {
        if (busy || document is not { } instance || current != plant || center.Parent != plant.Element("workCenters"))
            return;

        var name = UiLanguage.Attach(new TextBox { Text = SiteName(center) }, TextBox.HeaderProperty, "Nom du poste", "Work centre name");
        var icon = UiLanguage.Attach(new ComboBox { MaxDropDownHeight = 400, HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Icône du poste", "Work centre icon");
        foreach (var item in WorkCenterIcons)
            icon.Items.Add(new ComboBoxItem { Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { new SymbolIcon(item.Symbol) { Foreground = Brush(42, 122, 179) }, UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, item.French, item.English) }
            } });
        var previous = Math.Max(0, Array.FindIndex(WorkCenterIcons, item => item.Id == WorkCenterIcon(center)?.Data));
        icon.SelectedIndex = previous;
        var preview = new SymbolIcon(WorkCenterIcons[previous].Symbol) { Foreground = Brush(42, 122, 179) };
        icon.SelectionChanged += (_, _) => preview.Symbol = WorkCenterIcons[Math.Max(0, icon.SelectedIndex)].Symbol;
        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot, Title = UiLanguage.Text("Configurer le poste de charge", "Configure work centre"),
            Content = new StackPanel { Spacing = 12, Children =
            {
                SiteSectionTitle($"Réf. {SiteReference(center)}", Symbol.Setting),
                name, icon, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { preview, UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aperçu dans le schéma de l’usine", "Preview in the plant diagram") } }
            } },
            PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), SecondaryButtonText = UiLanguage.Text("Voir capacités, coûts et gammes", "View capacity, costs and routings"),
            CloseButtonText = UiLanguage.Text("Annuler", "Cancel")
        };
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
        var result = await dialog.ShowAsync();
        if (busy || document != instance || current != plant || center.Parent != plant.Element("workCenters"))
            return;
        if (result == ContentDialogResult.Secondary)
        {
            plantDiagramExpanded = true;
            Render(restoredWorkCenter: center);
            return;
        }

        var selected = Math.Max(0, icon.SelectedIndex);
        var updatedName = name.Text.Trim();
        if (result != ContentDialogResult.Primary || updatedName.Length == 0 ||
            (selected == previous && updatedName == SiteName(center)))
            return;
        center.SetAttributeValue("name", updatedName);
        if (selected != previous)
        {
            WorkCenterIcon(center)?.Remove();
            // An editor-only processing instruction round-trips with the guided copy.
            // Native XML readers ignore it, so the icon never changes planning semantics.
            if (selected > 0)
                center.AddFirst(new XProcessingInstruction(WorkCenterIconTarget, WorkCenterIcons[selected].Id));
        }
        Changed($"Configuration · {updatedName}");
        Render(restoredWorkCenter: center);
        DiagramHistoryButton.Focus(FocusState.Programmatic);
    }
}
