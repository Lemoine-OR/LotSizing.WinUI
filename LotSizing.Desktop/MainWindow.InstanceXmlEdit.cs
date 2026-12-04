using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private static string XmlMessage(string french, string english, params object[] values) =>
        string.Format(T(french, english), values);

    private sealed record InstanceXmlEdit(GuidedInstanceDocument? Copy, string? CopySnapshot, ImportedEditor? Target, GuidedInstanceDocument? Imported);
    private InstanceXmlEdit? instanceXmlEdit;
    private bool IsXmlEditable => instanceXmlEdit is not null || LiveXmlButton.IsChecked != true;

    private void BeginInstanceXmlEdit(object sender, RoutedEventArgs args)
    {
        if (xmlBusy || instanceXmlEdit is not null)
            return;

        var editor = activeInstancePage == "draft" ? DraftView : activeInstancePage == "demo" ? HelpDemoView : activeInstancePage == "copy" ||
            activeInstancePage == "import" && ReferenceEquals(importedDocument, editingDocument) ? CopyEditor : null;
        if (editor?.XmlEditDocument is { } current)
        {
            instanceXmlEdit = new(current, current.Snapshot(), editor, null);
        }
        else if (activeInstancePage == "import" && importedDocument is not null)
        {
            if (CopyEditor.HasChanges)
            {
                ResetResult(T("Enregistrez la copie de travail déjà ouverte avant de modifier cette autre instance.", "Save the current working copy before editing this other instance."), InfoBarSeverity.Warning);
                return;
            }
            instanceXmlEdit = new(null, null, null, importedDocument);
        }
        else
        {
            return;
        }

        ResetResult(T("Modifiez le XML, puis sélectionnez Vérifier et appliquer. La saisie guidée sera mise à jour si le contrôle réussit.", "Edit the XML, then select Validate and apply. Guided entry will update if validation succeeds."));
        UpdateXmlControls();
        SendXmlToEditor();
    }

    private void CancelInstanceXmlEdit(object sender, RoutedEventArgs args)
    {
        instanceXmlEdit = null;
        RefreshXml();
    }

    private async void ApplyInstanceXmlEdit(object sender, RoutedEventArgs args)
    {
        if (xmlBusy || instanceXmlEdit is not { } edit)
            return;

        SetBusy(true);
        try
        {
            await ReadXmlFromEditor();
            var xml = XmlInput.Text;
            ResetResult(T("Vérification du XML avant application…", "Checking the XML before applying changes…"));
            var (candidate, report) = await Task.Run(() => PrepareInstanceXml(xml));
            await ReadXmlFromEditor();
            if (XmlView.Visibility != Visibility.Visible || !ReferenceEquals(instanceXmlEdit, edit))
                return;
            if (xml != XmlInput.Text || !IsCurrentXmlTarget(edit))
            {
                ResetResult(T("Le XML ou l’instance a changé pendant l’édition. Vérifiez la version affichée avant de réessayer.", "The XML or instance changed while you were editing. Check the displayed version and try again."), InfoBarSeverity.Warning);
                return;
            }
            if (candidate is null || !report.IsValid)
            {
                ResetResult(UiDiagnostics.Input(report.InputError) ?? T("Corrigez les erreurs bloquantes avant d’appliquer le XML.", "Fix the blocking errors before applying the XML."), InfoBarSeverity.Error);
                PresentXmlDiagnostics(report);
                return;
            }

            var editor = edit.Target ?? CopyEditor;
            if (edit.Target is not null)
                editor.ApplyXmlEdit(candidate);
            else
            {
                CopyEditor.Load(candidate, importedFileName!, importedPath, isUnsaved: true);
                editingDocument = edit.Imported;
                CopyEditor.SetResult(T("XML appliqué à la copie de travail.", "XML applied to the working copy."), InfoBarSeverity.Success);
            }
            if (report.Messages.Count > 0)
                editor.SetResult(XmlMessage("XML appliqué. {0} avertissement(s) à consulter avec Vérifier.", "XML applied. Select Validate to see {0} warning(s).", report.Messages.Count), InfoBarSeverity.Warning);
            instanceXmlEdit = null;
            if (ReferenceEquals(editor, DraftView))
                Navigation.SelectedItem = DraftItem;
            else if (ReferenceEquals(editor, HelpDemoView))
                ShowHelpDemoPage();
            else
            {
                CopyItem.Visibility = DiagnosticsItem.Visibility = Visibility.Visible;
                Navigation.SelectedItem = CopyItem;
            }
        }

        catch (Exception error)
        {
            ResetResult(XmlMessage("Application impossible. {0}", "Unable to apply the XML. {0}", error.GetBaseException().Message), InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    public sealed record XmlDiagnosticRow(string Text, bool IsBlocking, XmlDiagnosticRange? Range)
    {
        public Visibility Normal => IsBlocking ? Visibility.Collapsed : Visibility.Visible;
        public Visibility Critical => IsBlocking ? Visibility.Visible : Visibility.Collapsed;
    }

    private (string Xml, ValidationReport Report)? displayedXmlReport;

    private void PresentXmlDiagnostics(ValidationReport report)
    {
        displayedXmlReport = (XmlInput.Text, report);
        var locations = new XmlDiagnosticLocations(XmlInput.Text);
        var rows = report.Messages.Select(message => DiagnosticRow(UiDiagnostics.Display(message), message.IsBlocking, locations.Find(message.Path))).ToList();
        if (report.InputError is { } error)
            rows.Insert(0, DiagnosticRow(UiDiagnostics.Input(error)!, true, locations.SyntaxError));
        Diagnostics.ItemsSource = rows;
        SendXmlDiagnosticMarks(rows.Where(row => row.IsBlocking && row.Range.HasValue)
            .Select(row => row.Range!.Value).ToArray());

        static XmlDiagnosticRow DiagnosticRow(string message, bool blocking, XmlDiagnosticRange? range) =>
            new(range is { } location ? $"{T("Ligne", "Line")} {location.Line} · {message}" : message, blocking, range);
    }

    private bool IsCurrentXmlTarget(InstanceXmlEdit edit)
    {
        if (edit.Target is { } editor && edit.Copy is { } target)
            return !editor.IsBusy && ReferenceEquals(target, editor.XmlEditDocument) && edit.CopySnapshot == target.Snapshot();
        return !CopyEditor.IsBusy && !CopyEditor.HasChanges && edit.Imported is not null &&
            ReferenceEquals(edit.Imported, importedDocument);
    }

    private static (GuidedInstanceDocument? Candidate, ValidationReport Report) PrepareInstanceXml(string xml)
    {
        try
        {
            var candidate = GuidedInstanceDocument.Parse(xml);
            return (candidate, InstanceXmlValidation.Validate(xml));
        }
        catch (XmlException error)
        {
            return (null, new(XmlMessage("XML illisible à la ligne {0}, colonne {1}. {2}", "Invalid XML at line {0}, column {1}. {2}", error.LineNumber, error.LinePosition, error.Message), []));
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
        {
            return (null, new(XmlMessage("Format d’instance incorrect. {0}", "Invalid instance format. {0}", error.Message), []));
        }
    }
}
