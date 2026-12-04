using System.Xml.Linq;
using LotSizingDataModel.Core.DecisionModel.Objectives;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void RenderObjectiveExecution(XElement execution)
    {
        var policy = execution.Parent!;
        var mode = (string?)policy.Attribute("aggregationMode");
        var priorityMode = mode == "Lexicographic";
        var weighted = mode == "WeightedSum";
        var cashAvailable = policy.Parent?.Element("cashFlowPolicy") is not null;
        var rows = execution.Elements("criterion").Select(row => new XElement(row)).ToList();
        var cards = new StackPanel { Spacing = 8 };
        var menu = new MenuFlyout();
        var add = new Button { Content = SupplierCommand(Symbol.Add, UiLanguage.Text("Ajouter un critère d’exécution", "Add an execution criterion")), Flyout = menu };
        var apply = new Button { Content = SupplierCommand(Symbol.Save, UiLanguage.Text("Appliquer les paramètres avancés", "Apply advanced settings")) };
        var status = CapacityText("");
        Fields.Children.Add(PlanningBanner(Symbol.Setting, UiLanguage.Text("Paramètres avancés des objectifs", "Advanced objective settings"),
            priorityMode ? UiLanguage.Text("La plus petite priorité passe en premier. La tolérance limite la dégradation d’un objectif déjà traité.", "The lowest priority number comes first. The tolerance limits how far a completed objective can worsen.")
                : weighted ? UiLanguage.Text("Attribuez un poids strictement positif à chaque critère d’exécution.", "Assign a strictly positive weight to each execution criterion.")
                : UiLanguage.Text("Les paramètres avancés s’appliquent aux modes Somme pondérée et Ordre de priorité.", "Advanced settings apply to Weighted sum and Priority order.")));
        if (!cashAvailable)
            Fields.Children.Add(CapacityText(UiLanguage.Text("Le critère financier est disponible après configuration de la trésorerie.", "The financial criterion is available after cash flow is configured.")));
        Fields.Children.Add(cards);
        Fields.Children.Add(PlanningColumns(add, apply));
        Fields.Children.Add(status);
        apply.Click += (_, _) =>
        {
            if (busy || current != execution || !Check())
                return;
            foreach (var row in execution.Elements("criterion").ToArray())
                row.Remove();
            execution.Add(rows.Select(row => new XElement(row)));
            Changed(UiLanguage.Text("Paramètres avancés des objectifs", "Advanced objective settings"), anchor: execution);
            status.Text = UiLanguage.Text("Paramètres appliqués.", "Settings applied.");
        };
        Refresh();

        void Refresh()
        {
            cards.Children.Clear();
            menu.Items.Clear();
            foreach (var choice in ObjectiveKinds.Where(choice => Supported(choice.Kind) && rows.All(row => Kind(row) != choice.Kind)))
            {
                var command = new MenuFlyoutItem { Text = choice.Label, Icon = new SymbolIcon(choice.Icon) };
                command.Click += (_, _) =>
                {
                    if (rows.Any(row => Kind(row) == choice.Kind))
                        return;
                    var assigned = rows.Select(row => TryFinanceInteger((string?)row.Attribute("priority") ?? "0", out var priority) ? priority : 0).ToHashSet();
                    var next = Enumerable.Range(0, rows.Count + 1).First(index => !assigned.Contains(index));
                    rows.Add(new XElement("criterion", new XAttribute("kind", choice.Kind),
                        new XAttribute("weight", 1), new XAttribute("priority", next), new XAttribute("absoluteTolerance", 0)));
                    Refresh();
                };
                menu.Items.Add(command);
            }
            add.IsEnabled = menu.Items.Count != 0;
            foreach (var row in rows)
            {
                var choice = ObjectiveKinds.FirstOrDefault(option => option.Kind == Kind(row));
                var label = choice.Label ?? UiLanguage.Text("Critère non reconnu", "Unrecognized criterion");
                var delete = new Button { Content = new SymbolIcon(Symbol.Delete) };
                AutomationProperties.SetName(delete, UiBusinessLanguageCatalog.Format("Retirer le critère d’exécution {0}", "Remove execution criterion {0}", label));
                ToolTipService.SetToolTip(delete, UiBusinessLanguageCatalog.Format("Retirer {0}", "Remove {0}", label));
                delete.Click += (_, _) => { rows.Remove(row); Refresh(); };
                var content = new StackPanel { Spacing = 8, Children =
                {
                    new StackPanel { Spacing = 12, Orientation = Orientation.Horizontal,
                        Children = { SupplierCommand(choice.Label is null ? Symbol.Important : choice.Icon, label), delete } }
                } };
                if (weighted)
                    content.Children.Add(Input(row, "weight", UiLanguage.Text("Poids d’exécution", "Execution weight"), "1", integer: false));
                if (priorityMode)
                {
                    content.Children.Add(PlanningColumns(Input(row, "priority", UiLanguage.Text("Priorité d’exécution", "Execution priority"), "0", integer: true),
                        Input(row, "absoluteTolerance", UiLanguage.Text("Tolérance absolue", "Absolute tolerance"), "0", integer: false)));
                }
                cards.Children.Add(InspectorCard(content));
            }
            if (rows.Count == 0)
                cards.Children.Add(CapacityText(UiLanguage.Text("Aucun critère d’exécution défini.", "No execution criteria defined.")));
            Check();
        }

        TextBox Input(XElement row, string attribute, string label, string fallback, bool integer)
        {
            var input = new TextBox { Header = label, Text = FrenchNumber((string?)row.Attribute(attribute) ?? fallback),
                Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
            NumericInput.Filter(input, integer ? NumericInput.NumberKind.Integer : NumericInput.NumberKind.Decimal, scientific: !integer);
            input.TextChanged += (_, _) =>
            {
                row.SetAttributeValue(attribute, input.Text.Replace(',', '.'));
                Check();
            };
            return input;
        }

        bool Check()
        {
            var priorities = new HashSet<int>();
            var duplicatePriority = false;
            var invalidNumber = false;
            foreach (var row in rows)
            {
                var validPriority = TryFinanceInteger((string?)row.Attribute("priority") ?? "0", out var priority);
                invalidNumber |= !validPriority ||
                    !TryFinanceAmount((string?)row.Attribute("weight") ?? "1", false, out var weight) || weight <= 0 ||
                    !TryFinanceAmount((string?)row.Attribute("absoluteTolerance") ?? "0", false, out _);
                duplicatePriority |= validPriority && !priorities.Add(priority);
            }
            status.Text = rows.Any(row => !Supported(Kind(row))) ? UiLanguage.Text("Retirez les critères non pris en charge par l’exécution actuelle.", "Remove criteria that the current execution does not support.")
                : rows.Select(Kind).Distinct().Count() != rows.Count ? UiLanguage.Text("Chaque critère d’exécution doit être différent.", "Each execution criterion must be different.")
                : invalidNumber ? UiLanguage.Text("Le poids doit être strictement positif. La priorité et la tolérance doivent être positives ou nulles.", "Weights must be strictly positive. Priorities and tolerances must be zero or greater.")
                : priorityMode && duplicatePriority ? UiLanguage.Text("Attribuez une priorité d’exécution différente à chaque critère.", "Assign a different execution priority to each criterion.")
                : rows.Count == 0 && (weighted || priorityMode) ? UiLanguage.Text("Ajoutez au moins un critère pour préparer l’exécution de ce mode.", "Add at least one criterion to prepare this mode for execution.") : "";
            return apply.IsEnabled = status.Text.Length == 0;
        }

        bool Supported(OptimizationObjectiveKind kind) =>
            kind == OptimizationObjectiveKind.Economic || (kind == OptimizationObjectiveKind.Financial && cashAvailable);

        static OptimizationObjectiveKind Kind(XElement row) =>
            Enum.TryParse<OptimizationObjectiveKind>((string?)row.Attribute("kind"), out var result) ? result : OptimizationObjectiveKind.Unknown;
    }
}
