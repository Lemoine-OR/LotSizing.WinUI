using LotSizing.Validation;
using Microsoft.UI.Xaml;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    internal event EventHandler<string>? HelpRequested;
    internal event EventHandler? HelpContextChanged;
    internal event EventHandler<WorkbookIssue>? IssueHelpRequested;

    private void OnIssueHelp(object sender, RoutedEventArgs args)
    {
        if (sender is Microsoft.UI.Xaml.Controls.Button { Tag: WorkbookIssue issue } && !busy)
        {
            diagnosticsFlyout.Hide();
            IssueHelpRequested?.Invoke(this, issue);
        }
    }

    internal string HelpTopic => diagramOpen ? "network"
        : creationWorkflow && creationStep == CreationSteps.Length - 1 ? "checks"
        : selectedSheet switch
    {
        1 => "articles", 2 => "distribution", 3 => current?.AncestorsAndSelf().Any(node => node.Name == "plant") == true ? "production" : "sites", 4 => "transport",
        5 => "purchasing", 6 => "objectives", _ => "start"
    };

    private void OnContextHelp(object sender, RoutedEventArgs args) => HelpRequested?.Invoke(this, HelpTopic);

    private void OnDiagnosticsHelp(object sender, RoutedEventArgs args)
    {
        diagnosticsFlyout.Hide();
        HelpRequested?.Invoke(this, "checks");
    }

    internal void LoadHelpExample(GuidedInstanceDocument example)
    {
        Load(example, "Démonstration Kit Atlas.xml", path: null);
        RefreshHelpExampleLabels();
    }

    internal void RefreshHelpExampleLabels()
    {
        UiLanguage.Attach(WorkbookTitle, Microsoft.UI.Xaml.Controls.TextBlock.TextProperty, "Démonstration Kit Atlas", "Kit Atlas demo");
        UiLanguage.Attach(SourceLabel, Microsoft.UI.Xaml.Controls.TextBlock.TextProperty, "Copie d’exercice indépendante", "Independent practice copy");
    }

    internal void OpenHelpDestination(string destination, bool demo = false)
    {
        if (document is null || busy)
            return;
        if (destination == "network")
        {
            OpenNetwork();
            if (demo && document.Root.Element("supplyChain") is { } demoChain &&
                GuidedSupplyNetwork.Records(demoChain, "standaloneWarehouses").FirstOrDefault() is { } hub)
            {
                selectOnDiagram?.Invoke(hub);
                OpenDiagramRecord(hub);
            }
            return;
        }
        if (destination == "checks")
        {
            Validate(this, new RoutedEventArgs());
            return;
        }
        var sheet = destination switch
        {
            "articles" => 1, "distribution" => 2, "sites" or "production" => 3,
            "transport" => 4, "purchasing" => 5, "objectives" => 6, _ => 0
        };
        if (creationWorkflow)
        {
            var step = Array.FindIndex(CreationSteps, candidate => candidate.Sheet == sheet);
            GoToCreationStep(Math.Max(0, step));
        }
        else
            OpenSheet(sheet);
        if (!demo || document.Root.Element("supplyChain") is not { } chain)
            return;
        var collection = destination switch
        {
            "distribution" => "distributionCenters",
            "sites" => "standaloneWarehouses",
            "production" => "plants",
            "purchasing" => "supplierDeliveries",
            _ => null
        };
        if (collection is not null && GuidedSupplyNetwork.Records(chain, collection).FirstOrDefault() is { } example)
            Open(example);
    }
}

