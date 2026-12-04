using System.Globalization;
using System.Xml.Linq;
using LotSizingDataModel.Core.DecisionModel.Objectives;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private static (OptimizationObjectiveKind Kind, string Label, Symbol Icon)[] ObjectiveKinds =>
    [
        (OptimizationObjectiveKind.Economic, UiLanguage.Text("Économique", "Economic"), Symbol.Calculator),
        (OptimizationObjectiveKind.Financial, UiLanguage.Text("Financier", "Financial"), Symbol.Shop),
        (OptimizationObjectiveKind.Sustainability, UiLanguage.Text("Développement durable", "Sustainability"), Symbol.Map),
        (OptimizationObjectiveKind.ServiceLevel, UiLanguage.Text("Niveau de service", "Service level"), Symbol.Accept)
    ];

    private void RenderObjectivePolicy(XElement policy)
    {
        var original = policy.Element("criteria");
        var rows = original?.Elements("criterion").Select(row => new XElement(row)).ToList() ?? [];
        var mode = new ComboBox();
        var aggregationIndex = Enum.TryParse<ObjectiveAggregationMode>((string?)policy.Attribute("aggregationMode"), out var aggregation)
            && Enum.IsDefined(aggregation) ? (int)aggregation : 0;
        var refreshingModes = false;
        UiLanguage.AttachDynamic(mode, ComboBox.HeaderProperty, () =>
        {
            var selected = mode.SelectedIndex < 0 ? aggregationIndex : mode.SelectedIndex;
            refreshingModes = true;
            try
            {
                mode.ItemsSource = new[]
                {
                    UiLanguage.Text("Objectif unique", "Single objective"),
                    UiLanguage.Text("Somme pondérée", "Weighted sum"),
                    UiLanguage.Text("Ordre de priorité", "Priority order")
                };
                mode.SelectedIndex = selected;
            }
            finally
            {
                refreshingModes = false;
            }
            return UiLanguage.Text("Combinaison des critères", "Objective aggregation");
        });
                var help = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var cards = new StackPanel { Spacing = 8 };
        var add = new Button { Content = ObjectiveCommand(Symbol.Add, "Ajouter un critère", "Add a criterion") };
        var apply = new Button { Content = ObjectiveCommand(Symbol.Save, "Appliquer la politique", "Apply policy") };
        var removePolicy = new Button { Content = ObjectiveCommand(Symbol.Delete, "Retirer la politique…", "Remove policy…") };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var picker = new MenuFlyout();
        add.Flyout = picker;
        add.ContextFlyout = picker;
        picker.Opening += (_, _) =>
        {
            var labels = ObjectiveKinds.ToDictionary(choice => choice.Kind, choice => choice.Label);
            foreach (var item in picker.Items.OfType<MenuFlyoutItem>())
                if (item.Tag is OptimizationObjectiveKind kind)
                    item.Text = labels[kind];
        };
        Fields.Children.Add(PlanningBanner(Symbol.Setting, "Politique d’optimisation",
            "Choisissez comment le plan combine les critères métier.", "Choose how the plan combines business criteria.", "Optimization policy"));
        Fields.Children.Add(mode);
        Fields.Children.Add(help);
        Fields.Children.Add(cards);
        Fields.Children.Add(PlanningColumns(add, apply, removePolicy));
        Fields.Children.Add(status);
        if (policy.Element("executionCriteria") is { } execution)
            AddRecordLink(UiLanguage.Text("Paramètres avancés des objectifs", "Advanced objective settings"), execution);
        else if (document?.Members(policy).FirstOrDefault(member => member.Name == "executionCriteria") is { } spec)
        {
            var advanced = new Button { Content = ObjectiveCommand(Symbol.Setting, "Configurer les paramètres avancés", "Configure advanced settings") };
            advanced.Click += (_, _) =>
            {
                if (busy || document is not { } instance || current != policy)
                    return;
                var child = instance.AddChild(policy, spec);
                Changed(UiLanguage.Text("Ajouter les paramètres d’exécution", "Add execution settings"), anchor: child);
                Open(child);
            };
            Fields.Children.Add(advanced);
        }
        mode.SelectionChanged += (_, _) =>
        {
            if (!refreshingModes)
                Refresh();
        };
        apply.Click += (_, _) =>
        {
            if (busy || current != policy || !Check())
                return;
            policy.SetAttributeValue("aggregationMode", ((ObjectiveAggregationMode)mode.SelectedIndex).ToString());
            var criteria = new XElement("criteria", rows.Select(row => new XElement(row)));
            if (original is null)
                policy.AddFirst(criteria);
            else
                original.ReplaceWith(criteria);
            Changed(UiLanguage.Text("Modifier la politique d’optimisation", "Change optimization policy"), anchor: policy);
            Render();
        };
        removePolicy.Click += async (_, _) =>
        {
            if (busy || current != policy || policy.Parent is not { } parent)
                return;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = UiLanguage.Text("Retirer la politique d’optimisation ?", "Remove the optimization policy?"),
                Content = UiLanguage.Text("Le modèle utilisera l’objectif économique par défaut.", "The model will use the default economic objective."),
                PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel")
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || current != policy || policy.Parent != parent)
                return;
            policy.Remove();
            Changed(UiLanguage.Text("Retirer la politique d’optimisation", "Remove the optimization policy"), anchor: parent);
            Open(parent);
        };
        Refresh();

        void Refresh()
        {
            UiLanguage.AttachDynamic(help, TextBlock.TextProperty, () => mode.SelectedIndex switch
            {
                1 => UiLanguage.Text("Activez au moins deux critères. Le poids détermine la contribution de chacun. Au moins un poids doit être positif.", "Enable at least two criteria. The weight determines each contribution. At least one weight must be positive."),
                2 => UiLanguage.Text("Activez au moins deux critères avec des priorités distinctes. La priorité la plus faible est traitée en premier.", "Enable at least two criteria with different priorities. The lowest priority number is handled first."),
                _ => UiLanguage.Text("Activez un seul critère.", "Enable one criterion.")
            });
            cards.Children.Clear();
            picker.Items.Clear();
            foreach (var choice in ObjectiveKinds.Where(choice => rows.All(row => Kind(row) != choice.Kind)))
            {
                var item = new MenuFlyoutItem { Text = choice.Label, Icon = new SymbolIcon(choice.Icon), Tag = choice.Kind };
                item.Click += (_, _) =>
                {
                    if (rows.Any(row => Kind(row) == choice.Kind))
                        return;
                    var priorities = rows.Select(row => int.TryParse((string?)row.Attribute("priority"), out var number) ? number : 0).ToHashSet();
                    var priority = Enumerable.Range(0, rows.Count + 1).First(candidate => !priorities.Contains(candidate));
                    rows.Add(new XElement("criterion", new XAttribute("kind", choice.Kind), new XAttribute("weight", 1),
                        new XAttribute("priority", priority), new XAttribute("enabled", mode.SelectedIndex != 0 || rows.All(row => !Enabled(row)))));
                    Refresh();
                };
                picker.Items.Add(item);
            }
            add.IsEnabled = picker.Items.Count > 0;
            foreach (var row in rows)
            {
                var kind = ObjectiveKinds.FirstOrDefault(option => option.Kind == Kind(row));
                var header = new TextBlock { Text = kind.Label ?? UiLanguage.Text("Critère non défini", "Undefined criterion"), FontSize = 17 };
                var toggle = new ToggleSwitch { OnContent = UiLanguage.Text("Actif", "Enabled"), OffContent = UiLanguage.Text("Inactif", "Disabled"), IsOn = Enabled(row) };
                AutomationProperties.SetName(toggle, header.Text);
                toggle.Toggled += (_, _) => { row.SetAttributeValue("enabled", toggle.IsOn); Check(); };
                var delete = new Button { Content = new SymbolIcon(Symbol.Delete) };
                AutomationProperties.SetName(delete, UiBusinessLanguageCatalog.Format("Retirer le critère {0}", "Remove criterion {0}", header.Text));
                ToolTipService.SetToolTip(delete, UiLanguage.Text("Retirer le critère", "Remove criterion"));
                delete.Click += (_, _) => { rows.Remove(row); Refresh(); };
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12,
                    Children = { new SymbolIcon(kind.Label is null ? Symbol.Important : kind.Icon), header, toggle, delete } };
                var content = new StackPanel { Spacing = 8, Children = { line } };
                if (mode.SelectedIndex is 1 or 2)
                {
                    var weight = mode.SelectedIndex == 1;
                    var attribute = weight ? "weight" : "priority";
                    var input = new TextBox
                    {
                        Header = weight ? UiLanguage.Text("Poids", "Weight") : UiLanguage.Text("Priorité", "Priority"),
                        Text = ((string?)row.Attribute(attribute) ?? (weight ? "1" : "0")).Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal),
                        Width = 120, HorizontalAlignment = HorizontalAlignment.Left
                    };
                    NumericInput.Filter(input, weight ? NumericInput.NumberKind.Decimal : NumericInput.NumberKind.Integer);
                    input.TextChanged += (_, _) => { row.SetAttributeValue(attribute, input.Text.Replace(',', '.')); Check(); };
                    content.Children.Add(input);
                }
                cards.Children.Add(new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12),
                    Background = Brush(243, 246, 249), MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left, Child = content });
            }
            if (rows.Count == 0)
                cards.Children.Add(UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Ajoutez un premier critère pour commencer.", "Add a criterion to get started."));
            Check();
        }

        bool Check()
        {
            var enabled = rows.Where(Enabled).ToArray();
            var validWeights = rows.All(row => double.TryParse((string?)row.Attribute("weight") ?? "1",
                NumberStyles.Float, CultureInfo.InvariantCulture, out var weight) && double.IsFinite(weight) && weight >= 0);
            var validPriorities = rows.All(row => int.TryParse((string?)row.Attribute("priority") ?? "0", out var priority) && priority >= 0);
            string Message() => enabled.Length == 0 ? UiLanguage.Text("Activez au moins un critère.", "Enable at least one criterion.")
                : enabled.Any(row => Kind(row) == OptimizationObjectiveKind.Unknown) ? UiLanguage.Text("Retirez ou remplacez le critère non défini.", "Remove or replace the undefined criterion.")
                : enabled.Select(Kind).Distinct().Count() != enabled.Length ? UiLanguage.Text("Chaque critère actif doit être différent.", "Each enabled criterion must be different.")
                : !validWeights || !validPriorities ? UiLanguage.Text("Saisissez des poids et des priorités valides.", "Enter valid weights and priorities.")
                : mode.SelectedIndex == 0 && enabled.Length != 1 ? UiLanguage.Text("L’objectif unique exige exactement un critère actif.", "A single objective requires exactly one enabled criterion.")
                : mode.SelectedIndex != 0 && enabled.Length < 2 ? UiLanguage.Text("Activez au moins deux critères pour ce mode.", "Enable at least two criteria for this mode.")
                : mode.SelectedIndex == 1 && enabled.All(row => double.Parse((string?)row.Attribute("weight") ?? "1", CultureInfo.InvariantCulture) == 0)
                    ? UiLanguage.Text("Au moins un poids doit être positif.", "At least one weight must be positive.")
                : mode.SelectedIndex == 2 && enabled.Select(row => int.Parse((string?)row.Attribute("priority") ?? "0", CultureInfo.InvariantCulture)).Distinct().Count() != enabled.Length
                    ? UiLanguage.Text("Attribuez une priorité différente à chaque critère actif.", "Assign a different priority to each enabled criterion.") : "";
            UiLanguage.AttachDynamic(status, TextBlock.TextProperty, Message);
            var message = status.Text;
            return apply.IsEnabled = message.Length == 0;
        }

        static StackPanel ObjectiveCommand(Symbol icon, string french, string english)
        {
            var command = SupplierCommand(icon, french);
            UiLanguage.Attach(command.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty, french, english);
            return command;
        }

        static bool Enabled(XElement row) => (bool?)row.Attribute("enabled") ?? true;
        static OptimizationObjectiveKind Kind(XElement row) => Enum.TryParse<OptimizationObjectiveKind>((string?)row.Attribute("kind"), out var kind)
            && Enum.IsDefined(kind) ? kind : OptimizationObjectiveKind.Unknown;
    }
}
