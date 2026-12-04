using System;
using System.Threading.Tasks;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private sealed record LiveXmlCheck(string Text, int EditorRevision, InstanceXmlEdit? Session);
    private LiveXmlCheck? pendingXmlCheck;
    private bool liveXmlCheckRunning;
    private bool xmlChangedDuringCheck;

    private void QueueLiveXmlCheck()
    {
        if (XmlView.Visibility != Visibility.Visible || !IsXmlEditable)
            return;

        if (xmlBusy)
        {
            xmlChangedDuringCheck = true;
            return;
        }

        var snapshot = XmlInput.Text;
        if (pendingXmlCheck is { } pending && pending.Text == snapshot && pending.EditorRevision == xmlEditorRevision)
            return;

        ResetResult(T("Vérification du XML en cours…", "Checking the XML…"));
        pendingXmlCheck = new(snapshot, xmlEditorRevision, instanceXmlEdit);
        if (!liveXmlCheckRunning)
            _ = RunLiveXmlChecksAsync();
    }

    private async Task RunLiveXmlChecksAsync()
    {
        liveXmlCheckRunning = true;
        try
        {
            while (pendingXmlCheck is { } check)
            {
                await Task.Delay(400);
                if (!ReferenceEquals(pendingXmlCheck, check))
                    continue;

                try
                {
                    var report = await Task.Run(() => check.Session is null
                        ? InstanceXmlValidation.Validate(check.Text)
                        : PrepareInstanceXml(check.Text).Report);
                    if (!IsCurrentLiveXmlCheck(check))
                        continue;

                    validationSnapshot = check.Text;
                    PresentXmlDiagnostics(report);
                    Status.Severity = !report.IsValid ? InfoBarSeverity.Error
                        : report.Messages.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
                    UiLanguage.AttachDynamic(Status, InfoBar.MessageProperty, () => UiDiagnostics.Input(report.InputError) ?? (!report.IsValid
                        ? T("Corrigez les erreurs bloquantes signalées dans le XML.", "Fix the blocking errors listed in the XML.")
                        : check.Session is not null
                            ? T("Aucune erreur bloquante. Les retouches sont prêtes à être appliquées.", "No blocking errors. The edits are ready to apply.")
                            : T("Aucune erreur bloquante dans le XML.", "No blocking errors in the XML.")));
                }
                catch (Exception error)
                {
                    if (IsCurrentLiveXmlCheck(check))
                        ResetResult(UiLanguage.Format("Vérification du XML interrompue. {0}", "XML validation was interrupted. {0}", error.GetBaseException().Message), InfoBarSeverity.Error);
                }
                finally
                {
                    if (ReferenceEquals(pendingXmlCheck, check))
                        pendingXmlCheck = null;
                }
            }
        }
        finally
        {
            liveXmlCheckRunning = false;
        }
    }

    private bool IsCurrentLiveXmlCheck(LiveXmlCheck check) =>
        ReferenceEquals(pendingXmlCheck, check) && !xmlBusy && IsXmlEditable &&
        XmlView.Visibility == Visibility.Visible && check.EditorRevision == xmlEditorRevision &&
        ReferenceEquals(check.Session, instanceXmlEdit) && XmlInput.Text == check.Text;
}
