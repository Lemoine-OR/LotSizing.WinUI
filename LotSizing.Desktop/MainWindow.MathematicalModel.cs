using LotSizingDataModel.Core.DecisionModel.Objectives;
using LotSizingDataModel.Solver.Execution;
using LotSizingDataModel.Instance.Serialization;
using LotSizingDataModel.Solver.Formulation;
using LotSizingDataModel.Solver.Modeling;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private const int OplPageSize = 120;
    private int modelRevision;
    private int modelPage;
    private enum ModelSection { Parameters, Constraints, Opl, Data }
    private ModelSection modelSection;
    private string parametersHtml = "";
    private Action? renderModelLanguage;
    private bool renderingModelLanguage;
    private MathematicalPreview.OplFiles? oplFiles;
    private string[] oplLines = [];
    private IGrouping<string, LinearConstraint>[] families = [];

    private async void RefreshMathematicalModel()
    {
        var revision = ++modelRevision;
        renderModelLanguage = null;
        ModelStatus.Text = T("Génération du modèle de l’instance…", "Generating the instance model…");
        ModelParameters.IsEnabled = ModelConstraints.IsEnabled = ModelViewMode.IsEnabled = ModelData.IsEnabled = false;
        ModelFamily.ItemsSource = null;
        ModelCopy.IsEnabled = false;
        ModelPrevious.IsEnabled = ModelNext.IsEnabled = false;
        ModelPage.Text = "";
        ModelSurface.Visibility = Visibility.Collapsed;

        try
        {
            var (xml, incomplete) = activeInstancePage switch
            {
                "demo" => (HelpDemoView.GetXmlPreview(), false),
                "draft" => (DraftView.GetXmlPreview(), false),
                "copy" => (CopyEditor.GetXmlPreview(), false),
                "import" when ReferenceEquals(importedDocument, editingDocument) => (CopyEditor.GetXmlPreview(), false),
                "import" when importedDocument is not null => (importedDocument.Root.Document!.ToString(), false),
                _ => ("", false)
            };
            if (xml.Length == 0 || incomplete)
            {
                ModelStatus.Text = incomplete ? T("Complétez la saisie guidée pour générer le modèle.", "Complete guided entry to generate the model.")
                    : T("Ouvrez une instance ou commencez une saisie guidée.", "Open an instance or start guided entry.");
                return;
            }

            var result = await Task.Run(async () =>
            {
                var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(xml, validateAfterDeserialization: true);
                var build = await new MathematicalModelBuildService().BuildAsync(instance,
                    LotSizingFormulationRegistryFactory.CreateDefault(), new MathematicalModelBuildOptions());
                if (build.Model is null || !build.IsSuccessful)
                    return (Build: build, Model: (MathematicalModel?)null, Lexicographic: false, Horizon: instance.PlanningHorizon);

                var context = FinancialExecutionModelDecorator.Decorate(instance, build.Model);
                var criteria = MultiObjectiveModelPlanner.ResolveCriteria(instance, context);
                var mode = instance.SupplyChain.ObjectivePolicy?.AggregationMode;
                var model = mode == ObjectiveAggregationMode.WeightedSum
                    ? MultiObjectiveModelPlanner.CreateWeightedSumModel(context, criteria)
                    : MultiObjectiveModelPlanner.CreateLexicographicStageModel(context, criteria[0], []);
                return (Build: build, Model: (MathematicalModel?)model, Lexicographic: mode == ObjectiveAggregationMode.Lexicographic, Horizon: instance.PlanningHorizon);
            });
            if (revision != modelRevision || ModelView.Visibility != Visibility.Visible)
                return;
            if (result.Model is not { } model)
            {
                ModelStatus.Text = UiLanguage.Format("Génération impossible. {0}", "Unable to generate the model. {0}", result.Build.FailureMessage);
                return;
            }

            var activeFamilies = model.Constraints.Where(row => row.IsEnabled).GroupBy(MathematicalPreview.Family).ToArray();
            MathematicalPreview.OplFiles? generatedOpl = null;

            string? oplError = null;
            try
            {
                generatedOpl = await Task.Run(() => MathematicalPreview.Opl(model));

            }
            catch (NotSupportedException error)
            {
                oplError = error.Message;
            }

            if (revision != modelRevision || ModelView.Visibility != Visibility.Visible)
                return;

            oplFiles = generatedOpl;
            renderModelLanguage = () =>
            {
                var familyKey = CurrentFamily()?.Key;
                families = activeFamilies.OrderBy(group => MathematicalPreview.Label(group.Key), StringComparer.CurrentCultureIgnoreCase).ToArray();
                parametersHtml = MathematicalPreview.Parameters(model, result.Horizon, families);
                ModelStatus.Text = $"{FormulationLabel(result.Build.SelectedFormulationName)} · {model.EnabledConstraintCount:N0} {T("contraintes actives", "active constraints")} · {model.VariableCount:N0} {T("variables", "variables")}"
                    + (result.Lexicographic ? T(" · Objectifs lexicographiques : première étape", " · Lexicographic objectives: first stage") : "")
                    + (oplError is null ? "" : UiLanguage.Format(" · OPL indisponible. {0}", " · OPL is unavailable. {0}", oplError));
                ModelFamily.ItemsSource = families.Select(group => $"{MathematicalPreview.Label(group.Key)} ({group.Count():N0})").ToArray();
                var selectedIndex = Array.FindIndex(families, family => family.Key == familyKey);
                ModelFamily.SelectedIndex = families.Length == 0 ? -1 : Math.Max(0, selectedIndex);
            };
            families = [];
            renderModelLanguage();
            ModelParameters.IsEnabled = ModelConstraints.IsEnabled = true;
            ModelViewMode.IsEnabled = ModelData.IsEnabled = oplFiles is not null;
            modelSection = ModelSection.Parameters;
            modelPage = 0;
            await DrawMathematicalPage();
        }
        catch (Exception error)
        {
            if (revision == modelRevision)
                ModelStatus.Text = UiLanguage.Format("Modèle indisponible. {0}", "The model is unavailable. {0}", error.GetBaseException().Message);
        }
    }

    private static string FormulationLabel(string? name) => name == "Standard lot-sizing MILP formulation"
        ? T("Formulation MILP standard de lot-sizing", "Standard lot-sizing MILP formulation")
        : name ?? "";

    private async void RefreshMathematicalLanguage()
    {
        if (ModelView.Visibility != Visibility.Visible || renderModelLanguage is null)
            return;

        renderingModelLanguage = true;
        try
        {
            renderModelLanguage();
        }
        finally
        {
            renderingModelLanguage = false;
        }
        await RunModelAction(DrawMathematicalPage);
    }

    private void RefreshModelClicked(object sender, RoutedEventArgs args) => RefreshMathematicalModel();

    private async void SwitchModelView(object sender, RoutedEventArgs args)
    {
        modelSection = ReferenceEquals(sender, ModelViewMode) ? ModelSection.Opl
            : ReferenceEquals(sender, ModelData) ? ModelSection.Data
            : ReferenceEquals(sender, ModelConstraints) ? ModelSection.Constraints
            : ModelSection.Parameters;
        var source = modelSection == ModelSection.Opl ? oplFiles?.Model : oplFiles?.Data;
        oplLines = source?.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n') ?? [];
        modelPage = 0;
        await RunModelAction(DrawMathematicalPage);
    }

    private async void ModelFamilyChanged(object sender, SelectionChangedEventArgs args)
    {
        if (renderingModelLanguage || ModelFamily.SelectedIndex < 0 || ModelSurface.Visibility == Visibility.Collapsed)
            return;
        modelPage = 0;
        await RunModelAction(DrawMathematicalPage);
    }

    private async void ChangeModelPage(object sender, RoutedEventArgs args)
    {
        modelPage += ReferenceEquals(sender, ModelNext) ? 1 : -1;
        await RunModelAction(DrawMathematicalPage);
    }

    private void CopyModelText(object sender, RoutedEventArgs args)
    {
        var text = modelSection switch
        {
            ModelSection.Opl => oplFiles?.Model,
            ModelSection.Data => oplFiles?.Data,
            ModelSection.Constraints when CurrentFamily() is { } family => MathematicalPreview.CompactLatex(family.Key),
            _ => null
        };
        if (text is null) return;
        var data = new DataPackage();
        data.SetText(text);
        Clipboard.SetContent(data);
    }

    private IGrouping<string, LinearConstraint>? CurrentFamily() =>
        ModelFamily.SelectedIndex >= 0 && ModelFamily.SelectedIndex < families.Length ? families[ModelFamily.SelectedIndex] : null;

    private async Task RunModelAction(Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) { ModelStatus.Text = error.GetBaseException().Message; }
    }

    private Task DrawMathematicalPage()
    {
        var showingOpl = modelSection is ModelSection.Opl or ModelSection.Data;
        var showingParameters = modelSection == ModelSection.Parameters;
        ModelFamily.Visibility = modelSection == ModelSection.Constraints ? Visibility.Visible : Visibility.Collapsed;
        ModelCopy.Visibility = showingParameters ? Visibility.Collapsed : Visibility.Visible;
        ModelPage.Visibility = ModelNext.Visibility = ModelPrevious.Visibility = showingOpl ? Visibility.Visible : Visibility.Collapsed;
        ModelCopy.Label = modelSection switch
        {
            ModelSection.Opl => T("Copier le .mod", "Copy .mod"),
            ModelSection.Data => T("Copier le .dat", "Copy .dat"),
            _ => T("Copier le LaTeX", "Copy LaTeX")
        };
        var family = CurrentFamily();
        var count = showingOpl ? oplLines.Length : 0;
        var pageSize = OplPageSize;
        var pages = Math.Max(1, (count + pageSize - 1) / pageSize);
        modelPage = Math.Clamp(modelPage, 0, pages - 1);
        ModelPage.Text = $"{modelPage + 1:N0} / {pages:N0}";
        ModelPrevious.IsEnabled = modelPage > 0;
        ModelNext.IsEnabled = modelPage + 1 < pages;
        ModelCopy.IsEnabled = showingOpl ? count > 0 : family is not null && MathematicalPreview.CompactLatex(family.Key) is not null;
        var offset = modelPage * pageSize;
        string body;
        if (showingParameters) body = parametersHtml;
        else if (showingOpl)
        {
            body = modelSection == ModelSection.Opl
                ? T("<h2>Formulation OPL (.mod)</h2><p>Le modèle lit les ensembles, les bornes et les coefficients dans le fichier de données associé.</p><pre>",
                    "<h2>OPL formulation (.mod)</h2><p>The model reads sets, bounds, and coefficients from the accompanying data file.</p><pre>")
                : T("<h2>Données OPL (.dat)</h2><p>Données de l’instance active à utiliser avec le modèle .mod.</p><pre>",
                    "<h2>OPL data (.dat)</h2><p>Data from the current instance to use with the .mod model.</p><pre>");
            body += string.Join("\n", oplLines.Skip(offset).Take(pageSize).Select((line, index) =>
                    $"<span class='line'>{offset + index + 1,5}</span>  {MathematicalPreview.Highlight(line)}")) + "</pre>";
        }
        else
        {
            body = family is null ? T("<p>Aucune contrainte active.</p>", "<p>No active constraints.</p>")
                : MathematicalPreview.FamilyIntroduction(family);
        }
        ModelSurface.Content = MathematicalPageView.Render(body);
        ModelSurface.Visibility = Visibility.Visible;
        ModelSurface.ChangeView(0, 0, null, true);
        return Task.CompletedTask;
    }

}

