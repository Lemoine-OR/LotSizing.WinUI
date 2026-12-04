using System;
using System.IO;
using System.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private const string XmlEditorHost = "xml-editor.lotsizing.test";
    private const string XmlEditorUrl = "https://" + XmlEditorHost + "/index.html";
    private bool xmlEditorStarted;
    private bool xmlEditorReady;
    private int xmlEditorRevision;
    private TaskCompletionSource<string?>? xmlEditorStartup;

    private async void EnsureXmlEditor()
    {
        if (xmlEditorStarted)
            return;

        xmlEditorStarted = true;
        try
        {
            await XmlEditorSurface.EnsureCoreWebView2Async();
            var browser = XmlEditorSurface.CoreWebView2;
            browser.Settings.AreDevToolsEnabled = false;
            browser.Settings.AreDefaultContextMenusEnabled = false;
            browser.SetVirtualHostNameToFolderMapping(XmlEditorHost,
                Path.Combine(AppContext.BaseDirectory, "Assets", "XmlEditor"),
                CoreWebView2HostResourceAccessKind.Deny);
            browser.NavigationStarting += (_, args) => args.Cancel = args.Uri != XmlEditorUrl;
            browser.NewWindowRequested += (_, args) => args.Handled = true;
            browser.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            browser.WebMessageReceived += ReceiveXmlEditorMessage;
            var startup = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            browser.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess && !xmlEditorReady)
                    startup.TrySetResult($"Navigation: {args.WebErrorStatus}");
            };
            browser.ProcessFailed += (_, args) =>
            {
                var reason = $"Process: {args.ProcessFailedKind}";
                if (!startup.TrySetResult(reason) && xmlEditorReady)
                    UseXmlTextFallback(reason);
            };
            xmlEditorStartup = startup;
            browser.Navigate(XmlEditorUrl);
            var completed = await Task.WhenAny(startup.Task, Task.Delay(TimeSpan.FromSeconds(8)));
            if (!xmlEditorReady)
                UseXmlTextFallback(completed == startup.Task ? await startup.Task ?? "CodeMirror not ready" : "CodeMirror ready timeout");
        }
        catch (Exception error)
        {
            UseXmlTextFallback(error.ToString());
        }
    }

    private void UseXmlTextFallback(string reason)
    {
        System.Diagnostics.Trace.TraceWarning("XML editor startup: {0}", reason);
        xmlEditorReady = false;
        XmlEditorSurface.Visibility = Visibility.Collapsed;
        XmlInput.Visibility = Visibility.Visible;
        if (Diagnostics.ItemsSource is null)
        {
            Status.Severity = InfoBarSeverity.Warning;
            UiLanguage.Attach(Status, InfoBar.MessageProperty,
                "Éditeur avancé indisponible. La zone de texte reste accessible.",
                "The advanced editor is unavailable. You can still use the text area.");
        }
    }

    private void ReceiveXmlEditorMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (args.Source != XmlEditorUrl)
            return;

        using var message = JsonDocument.Parse(args.WebMessageAsJson);
        var data = message.RootElement;
        if (data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String)
            return;

        if (kind.GetString() == "ready")
        {
            xmlEditorReady = true;
            xmlEditorStartup?.TrySetResult(null);
            XmlEditorSurface.Visibility = Visibility.Visible;
            XmlInput.Visibility = Visibility.Collapsed;
            SendXmlToEditor();
            if (displayedXmlReport is { } validation && validation.Xml == XmlInput.Text && Diagnostics.ItemsSource is not null)
                PresentXmlDiagnostics(validation.Report);
            if (pendingXmlCheck is not null)
                QueueLiveXmlCheck();
            UpdateXmlControls();
            return;
        }

        if (kind.GetString() == "change" && IsXmlEditable &&
            data.TryGetProperty("revision", out var revision) && revision.ValueKind == JsonValueKind.Number &&
            revision.TryGetInt32(out var number) && number == xmlEditorRevision &&
            data.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
        {
            XmlInput.Text = text.GetString() ?? "";
            RecordXmlEdit();
        }
    }

    private void SendXmlToEditor()
    {
        if (!xmlEditorReady)
            return;

        XmlEditorSurface.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            text = XmlInput.Text,
            readOnly = !IsXmlEditable,
            locale = UiLanguage.Code,
            revision = ++xmlEditorRevision
        }));
    }

    private void SendXmlEditorLanguage()
    {
        if (!xmlEditorReady)
            return;

        XmlEditorSurface.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            kind = "language",
            locale = UiLanguage.Code
        }));
    }

    private void SendXmlDiagnosticMarks(XmlDiagnosticRange[] ranges)
    {
        if (!xmlEditorReady)
            return;

        XmlEditorSurface.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            kind = "diagnostics",
            revision = xmlEditorRevision,
            ranges = ranges.Select(range => new { start = range.Start, end = range.End }),
            text = ranges.Length == 0 ? null : XmlDiagnosticLocations.NormalizeLineEndings(XmlInput.Text)
        }));
    }

    private void GoToXmlDiagnostic(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is not XmlDiagnosticRow { Range: { } range })
            return;

        if (xmlEditorReady)
        {
            XmlEditorSurface.Focus(FocusState.Programmatic);
            XmlEditorSurface.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                kind = "navigate",
                revision = xmlEditorRevision,
                start = range.Start,
                end = range.End,
                text = XmlDiagnosticLocations.NormalizeLineEndings(XmlInput.Text)
            }));
        }
        else
        {
            var start = 0;
            for (var line = 1; line < range.Line; line++)
            {
                var next = XmlInput.Text.IndexOf('\n', start);
                if (next < 0)
                    return;
                start = next + 1;
            }
            XmlInput.Focus(FocusState.Programmatic);
            XmlInput.Select(start, 0);
        }
    }

    private async Task ReadXmlFromEditor()
    {
        if (!xmlEditorReady)
            return;

        var revision = xmlEditorRevision;
        var json = await XmlEditorSurface.ExecuteScriptAsync($"window.readXmlEditor({revision})");
        if (revision != xmlEditorRevision || JsonSerializer.Deserialize<string>(json) is not string text)
            throw new InvalidOperationException(T("Le document est encore en cours de chargement.", "The document is still loading."));
        XmlInput.Text = text;
    }
}
