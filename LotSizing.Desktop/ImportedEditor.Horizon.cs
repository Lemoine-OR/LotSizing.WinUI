using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private FrameworkElement RenderPlanningHorizon(XAttribute target)
    {
        var instance = document!;
        var initial = GuidedSupplyNetwork.Id(target.Parent, target.Name) ?? 0;
        var input = NumericInput.IntegerBox("", initial);
        UiLanguage.Attach(input, TextBox.HeaderProperty, "Horizon de planification", "Planning horizon");
        UiLanguage.Attach(input, AutomationProperties.NameProperty, "Horizon de planification", "Planning horizon");
        var apply = UiLanguage.Attach(new Button { IsEnabled = false, VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Prévisualiser et appliquer", "Preview and apply");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        input.Width = 175;
        var card = MetadataCard("Calendrier de planification", Symbol.Calendar,
        [
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, apply } },
            MetadataText("Les périodes retirées sont archivées et peuvent être restaurées en agrandissant l’horizon.",
                "Removed periods are archived and can be restored by extending the horizon."),
            error
        ], "Planning calendar");
        fields.Add((input, error, target));
        input.TextChanged += (_, _) => apply.IsEnabled = TryRead(out var value) && value != initial;
        apply.Click += async (_, _) =>
        {
            if (busy || document != instance || !TryRead(out var horizon) || horizon == initial)
                return;

            string snapshot;
            try
            {
                var draft = new XElement(instance.Root);
                PlanningHorizonEdit.Resize(draft, horizon);
                snapshot = draft.ToString(SaveOptions.DisableFormatting);
            }
            catch (Exception problem) when (problem is InvalidOperationException or FormatException or System.Text.Json.JsonException)
            {
                error.Text = problem.Message;
                return;
            }

            var report = InstanceXmlValidation.Validate(snapshot);
            var count = PlanningHorizonEdit.CountSeries(instance.Root);
            var details = horizon < initial
                ? UiLanguage.Format("Les périodes {0} à {1} seront archivées dans la copie. Elles seront restaurées si vous agrandissez l’horizon.",
                    "Periods {0} to {1} will be archived in the copy and restored if you extend the horizon.", horizon + 1, initial)
                : UiLanguage.Text("Les valeurs archivées seront restaurées. Pour les périodes entièrement nouvelles, les demandes commencent à zéro et les autres séries reprennent leur dernière valeur.",
                    "Archived values will be restored. For new periods, demand starts at zero and other series carry forward their last value.");
            var issue = report.Messages.FirstOrDefault(message => message.IsBlocking);
            var blocked = UiDiagnostics.Input(report.InputError) ?? (issue is null ? null : UiDiagnostics.Describe(issue));
            var previous = instance.Snapshot();
            var changedHorizon = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = UiLanguage.Format("Horizon de {0} à {1} périodes", "Change the horizon from {0} to {1} periods", initial, horizon),
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = UiLanguage.Format("{0} série(s) par période.", "{0} period series.", count) +
                    $"\n\n{details}" + (blocked is null ? "" : "\n\n" + UiLanguage.Format("Le nouvel horizon reste incohérent : {0}",
                        "The new horizon still has a validation issue: {0}", blocked)) },
                PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = blocked is null
            };
            if (await changedHorizon.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                instance.Snapshot() != previous)
                return;

            PlanningHorizonEdit.Resize(instance.Root, horizon);
            Changed(UiLanguage.Text($"Horizon · {initial} → {horizon}", $"Planning horizon · {initial} → {horizon}"));
            Render();
        };

        return card;

        bool TryRead(out int horizon) => int.TryParse(input.Text, out horizon) && horizon is >= 1 and <= 10_000;
    }
}
