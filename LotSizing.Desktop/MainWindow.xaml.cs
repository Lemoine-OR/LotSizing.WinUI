using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Serialization;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace LotSizing.Desktop;

public sealed partial class MainWindow : Window
{
    private string? validationSnapshot;
    private string manualXml = "";
    private string? activeInstancePage;
    private bool xmlBusy;
    private bool refreshingXml;

    public MainWindow()
    {
        UiLanguage.Load();
        InitializeComponent();
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "LotSizing.ico");
        if (File.Exists(iconPath))
            AppWindow.SetIcon(iconPath);
        InitializeLanguage();
        Navigation.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty, (_, _) => UpdateInstitutionLogos());
        UpdateInstitutionLogos();
        XmlInput.TextChanged += OnXmlChanged;
        ConfigureWorkbook(DraftView);
        ConfigureWorkbook(CopyEditor);
        ConfigureWorkbook(HelpDemoView);
        Navigation.SelectedItem = Environment.GetCommandLineArgs().Contains("--guided-demo") ? DraftItem : HomeItem;
    }


    private void ConfigureWorkbook(ImportedEditor editor)
    {
        editor.SaveRequested += SaveImportedCopy;
        editor.HelpRequested += (_, topic) => OpenContextHelp(topic);
        editor.IssueHelpRequested += (_, issue) => ShowIssueHelp(editor, issue);
        editor.HelpContextChanged += (_, _) =>
        {
            if (ReferenceEquals(editor, VisibleWorkbook) && HelpPane.Visibility == Visibility.Visible)
                OpenContextHelp(editor.HelpTopic, moveFocus: false);
        };
        editor.BomExportRequested += ExportBomWorkbook;
        editor.DemandExportRequested += ExportDemandWorkbook;
        editor.PickDemandWorkbook = () => ReadDemandWorkbook(editor);
        editor.PickCapacityCalendar = async () =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            return (await picker.PickSingleFileAsync())?.Path;
        };
        editor.SaveCapacityCalendar = async () =>
        {
            var picker = new FileSavePicker { SuggestedFileName = "Calendrier de fermeture" };
            picker.FileTypeChoices.Add("Calendrier LotSizing", [".json"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            return (await picker.PickSaveFileAsync())?.Path;
        };
        editor.PickProductionPlan = async () =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".xml");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            return (await picker.PickSingleFileAsync())?.Path;
        };
    }

    private string? importedFileName;
    private string? importedPath;
    private IReadOnlyList<ValidationMessage>? displayedImportIssues;
    private GuidedInstanceDocument? importedDocument;
    private GuidedInstanceDocument? editingDocument;
    private bool saving;

    private void UpdateInstitutionLogos()
    {
        LanguagePicker.Visibility = InstitutionLogos.Visibility = Navigation.IsPaneOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNavigationChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (HomeView is null || args.SelectedItem is not NavigationViewItem item)
            return;

        ShowPage(item.Tag as string);
    }

    private void ShowPage(string? page)
    {
        HomeView.Visibility = page == "home" ? Visibility.Visible : Visibility.Collapsed;
        DraftView.Visibility = page == "draft" ? Visibility.Visible : Visibility.Collapsed;
        if (page == "draft")
            DraftView.EnsureCreationWorkflow();
        ImportView.Visibility = page == "import" ? Visibility.Visible : Visibility.Collapsed;
        XmlView.Visibility = page == "xml" ? Visibility.Visible : Visibility.Collapsed;
        ModelView.Visibility = page == "math" ? Visibility.Visible : Visibility.Collapsed;
        if (page == "math")
            RefreshMathematicalModel();
        if (page != "xml")
            pendingXmlCheck = null;
        CopyEditor.Visibility = page == "copy" ? Visibility.Visible : Visibility.Collapsed;
        UpdateHelpNavigation(page);
        if (page is "draft" or "copy" or "demo" || page == "import" && importedDocument is not null)
            activeInstancePage = page;

        if (page == "xml")
        {
            if (LiveXmlButton.IsChecked == true && instanceXmlEdit is null)
                RefreshXml();
            else if (validationSnapshot != XmlInput.Text && XmlInput.Text.Length > 0)
                QueueLiveXmlCheck();
            EnsureXmlEditor();
        }
    }

    private void OnNavigationInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer != DiagnosticsItem)
            return;

        Navigation.SelectedItem = CopyItem;
        CopyEditor.ShowDiagnostics(DiagnosticsItem);
    }

    private void OpenDraft(object sender, RoutedEventArgs args) => Navigation.SelectedItem = DraftItem;

    private async void ImportInstance(object sender, RoutedEventArgs args)
    {
        HomeImportButton.IsEnabled = WorkspaceImportButton.IsEnabled = false;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".xml");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                activeInstancePage = "import";
                Navigation.SelectedItem = ImportItem;
                ImportStatus.IsOpen = true;
                ImportStatus.Severity = InfoBarSeverity.Informational;
                UiLanguage.Detach(ImportStatus, InfoBar.MessageProperty);
                ImportStatus.Message = T("Lecture et contrôle du fichier…", "Reading and validating the file…");
                await ShowImportedInstance(file.Path, file.Name);
            }
        }
        catch (Exception error)
        {
            Navigation.SelectedItem = ImportItem;
            ImportStatus.IsOpen = true;
            ImportStatus.Severity = InfoBarSeverity.Error;
            var repair = ImportSections.Visibility == Visibility.Collapsed && importedDocument is not null;
            var fileStillDisplayed = importedFileName;
            System.Diagnostics.Trace.TraceWarning("Import LotSizing : {0}", error);
            var finance = repair && importedDocument is { } imported ? FinanceDiagnostics.Check(imported.Root).ToArray() : [];
            if (finance.Length > 0)
            {
                displayedImportIssues = finance;
                RenderImportedDiagnostics();
                ImportSections.Visibility = Visibility.Visible;
                ImportSections.SelectedIndex = 0;
                UiLanguage.Attach(ImportStatus, InfoBar.MessageProperty, "Instance importée avec des erreurs financières. Ouvrez la saisie guidée pour les corriger.", "The imported instance has financial errors. Open guided entry to correct them.");
            }
            else
                UiLanguage.AttachDynamic(ImportStatus, InfoBar.MessageProperty, () =>
                    T("Lecture métier impossible. Vérifiez le format et les données du fichier.", "Unable to read the instance. Check the file format and data.") +
                    (repair ? T(" Ouvrez la saisie guidée pour corriger le document.", " Open guided entry to correct the document.")
                        : fileStillDisplayed is null ? "" : UiLanguage.Format(" {0} reste affiché.", " {0} remains displayed.", fileStillDisplayed)));
        }
        finally
        {
            HomeImportButton.IsEnabled = WorkspaceImportButton.IsEnabled = true;
        }
    }

    private async Task ShowImportedInstance(string path, string fileName)
    {
        var imported = await Task.Run(() => GuidedInstanceDocument.Load(path));
        importedFileName = fileName;
        importedPath = path;
        importedDocument = imported;
        if (activeInstancePage == "import" && XmlView.Visibility == Visibility.Visible && LiveXmlButton.IsChecked == true && instanceXmlEdit is null)
            RefreshXml();
        EditImportedButton.IsEnabled = true;
        renderImportLabels = null;
        ImportDetails.Text = fileName;
        ImportSections.Visibility = Visibility.Collapsed;

        var snapshot = imported.Snapshot();
        var result = await Task.Run(() =>
        {
            var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(snapshot, validateAfterDeserialization: false);
            var report = InstanceXmlValidation.ValidateInstance(instance, imported.Root);
            var chain = instance.SupplyChain;
            return (
                chain.PlanningHorizon,
                Items: chain.Items.Select(item => (item.Name, item.Id, item.BillOfMaterialsLevel)).ToArray(),
                Centers: chain.DistributionCenters.Select(center => new ImportedCenter(center.Id, $"{center.Name} ({center.Id})")).ToArray(),
                Demands: chain.Demands.Select(demand => new ImportedSeries(
                    $"{chain.Items.FirstOrDefault(item => item.Id == demand.ItemId)?.Name ?? "—"} ({demand.ItemId}) · " +
                    $"{chain.DistributionCenters.FirstOrDefault(center => center.Id == demand.DistributionCenterId)?.Name ?? "—"} ({demand.DistributionCenterId})",
                    demand)).ToArray(),
                Report: report);
        });

        renderImportLabels = () =>
        {
            ImportDetails.Text = UiLanguage.Format("{0} · {1} période(s) · {2} article(s) · {3} centre(s)",
                "{0} · {1} period(s) · {2} item(s) · {3} center(s)",
                fileName, result.PlanningHorizon, result.Items.Length, result.Centers.Length);
            ImportedItems.ItemsSource = result.Items.Select(item => UiLanguage.Format("{0} · Article {1} · Niveau {2}",
                "{0} · Item {1} · Level {2}", item.Name, item.Id, item.BillOfMaterialsLevel)).ToArray();
        };
        renderImportLabels();
        importedSeries = result.Demands;
        ImportedCenters.ItemsSource = result.Centers;
        ImportedCenters.SelectedIndex = result.Centers.Length > 0 ? 0 : -1;
        RefreshImportedDemands();
        displayedImportIssues = result.Report.Messages;
        RenderImportedDiagnostics();
        ImportSections.Visibility = Visibility.Visible;
        ImportSections.SelectedIndex = 0;

        ImportStatus.IsOpen = true;
        ImportStatus.Severity = !result.Report.IsValid ? InfoBarSeverity.Error
            : result.Report.Messages.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
        if (result.Report.IsValid)
            UiLanguage.Attach(ImportStatus, InfoBar.MessageProperty, "Instance importée. Aucune erreur bloquante.", "Instance imported. No blocking errors.");
        else
            UiLanguage.Attach(ImportStatus, InfoBar.MessageProperty, "Instance importée avec des erreurs bloquantes. Consultez les diagnostics.", "The imported instance has blocking errors. Review the diagnostics.");
    }

    private void RenderImportedDiagnostics()
    {
        if (displayedImportIssues is not { } rows)
            return;
        ImportedDiagnostics.ItemsSource = rows.Count > 0 ? rows.Select(UiDiagnostics.Display).ToArray()
            : new[] { T("Aucun diagnostic.", "No diagnostics.") };
    }

    private async void EditImportedInstance(object sender, RoutedEventArgs args)
    {
        if (CopyEditor.IsBusy)
        {
            ImportStatus.IsOpen = true;
            ImportStatus.Severity = InfoBarSeverity.Informational;
            UiLanguage.Attach(ImportStatus, InfoBar.MessageProperty,
                "Une vérification ou un enregistrement est en cours.", "A validation or save is in progress.");
            return;
        }
        if (importedDocument is not GuidedInstanceDocument imported || importedFileName is not string name || importedPath is not string path)
            return;
        if (ReferenceEquals(editingDocument, imported))
        {
            Navigation.SelectedItem = CopyItem;
            return;
        }
        if (CopyEditor.HasChanges)
        {
            var confirm = new ContentDialog
            {
                XamlRoot = ImportView.XamlRoot,
                Title = T("Ouvrir une autre instance ?", "Open another instance?"),
                Content = T("Les modifications de la copie en cours seront perdues.", "Changes to the current copy will be lost."),
                PrimaryButtonText = T("Ouvrir", "Open"),
                CloseButtonText = T("Annuler", "Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary)
                return;
        }
        EditImportedButton.IsEnabled = false;
        try
        {
            var document = await Task.Run(() =>
            {
                return imported.CreateEditableCopy();
            });
            CopyEditor.Load(document, name, path);
            editingDocument = imported;
            CopyItem.Visibility = DiagnosticsItem.Visibility = Visibility.Visible;
            Navigation.SelectedItem = CopyItem;
        }
        catch (Exception error)
        {
            ImportStatus.IsOpen = true;
            ImportStatus.Severity = InfoBarSeverity.Error;
            var detail = error.GetBaseException().Message;
            UiLanguage.AttachDynamic(ImportStatus, InfoBar.MessageProperty,
                () => UiLanguage.Format("Ouverture de la saisie impossible. {0}", "Unable to open guided entry. {0}", detail));
        }
        finally
        {
            EditImportedButton.IsEnabled = true;
        }
    }

    private async void SaveImportedCopy(object? sender, (string Snapshot, string SourceName) request)
    {
        if (saving || sender is not ImportedEditor editor)
            return;
        saving = true;
        editor.SetBusy(true);
        editor.IsEnabled = false;
        try
        {
            if (editor.IsCreationWorkflow)
            {
                var savePicker = new FileSavePicker { SuggestedFileName = "Instance LotSizing" };
                savePicker.FileTypeChoices.Add("Instance LotSizing", [".xml"]);
                InitializeWithWindow.Initialize(savePicker, WindowNative.GetWindowHandle(this));
                var file = await savePicker.PickSaveFileAsync();
                if (file is not null)
                {
                    await Task.Run(() =>
                    {
                        var staging = Path.Combine(Path.GetDirectoryName(file.Path)!, $".lotsizing-{Guid.NewGuid():N}.tmp");
                        try
                        {
                            File.WriteAllText(staging, request.Snapshot);
                            File.Move(staging, file.Path, overwrite: true);
                        }
                        finally
                        {
                            File.Delete(staging);
                        }
                    });
                    editor.CopySaved();
                    try
                    {
                        await Task.Run(() => editor.SaveNetworkLayout(file.Path, overwrite: true));
                        editor.SetResult($"Instance enregistrée : {file.Name}", InfoBarSeverity.Success);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        editor.SetResult($"Instance enregistrée. Disposition indisponible : {error.Message}", InfoBarSeverity.Warning);
                    }
                }
                return;
            }

            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                var destination = await Task.Run(() => GuidedInstanceDocument.SaveNewCopy(request.Snapshot, folder.Path, request.SourceName));
                editor.CopySaved();
                try
                {
                    await Task.Run(() => editor.SaveNetworkLayout(destination, overwrite: false));
                    editor.SetResult($"Copie enregistrée : {destination}", InfoBarSeverity.Success);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    editor.SetResult($"Copie XML enregistrée. Disposition non copiée : {error.Message}", InfoBarSeverity.Warning);
                }
            }
        }
        catch (Exception error)
        {
            editor.SetResult($"Enregistrement impossible. {error.GetBaseException().Message}", InfoBarSeverity.Error);
        }
        finally
        {
            editor.IsEnabled = true;
            editor.SetBusy(false);
            saving = false;
        }
    }

    private Action? renderImportLabels;
    private ImportedSeries[] importedSeries = [];

    private void OnImportedCenterChanged(object sender, SelectionChangedEventArgs args) => RefreshImportedDemands();

    private void RefreshImportedDemands()
    {
        if (ImportedDemands is null)
            return;
        var series = ImportedCenters.SelectedItem is ImportedCenter center
            && ImportedCenters.Items.OfType<ImportedCenter>().Count(item => item.Id == center.Id) == 1
            ? importedSeries.Where(item => item.Demand.DistributionCenterId == center.Id).ToArray() : [];
        ImportedDemands.ItemsSource = series;
        ImportedDemands.SelectedIndex = series.Length > 0 ? 0 : -1;
    }

    private sealed record ImportedCenter(int Id, string Name)
    {
        public override string ToString() => Name;
    }

    private void OnImportedDemandChanged(object sender, SelectionChangedEventArgs args) => RenderImportedPeriods();

    private void RenderImportedPeriods()
    {
        if (ImportedPeriods is null)
            return;

        ImportedPeriods.ItemsSource = ImportedDemands.SelectedItem is ImportedSeries series
            ? Enumerable.Range(1, series.Demand.PlanningHorizon).Select(period => UiLanguage.Format("Période {0}     {1:G}", "Period {0}     {1:G}", period, series.Demand.GetQuantity(period)))
            : Array.Empty<string>();
    }

    private sealed record ImportedSeries(string Name, LotSizingDataModel.Core.Relationships.Demand Demand)
    {
        public override string ToString() => Name;
    }

    private async Task<DemandWorkbookImport?> ReadDemandWorkbook(ImportedEditor editor)
    {
        if (saving)
            return null;

        saving = true;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".xlsx");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is null)
                return null;

            return await Task.Run(() =>
            {
                using var stream = File.Open(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return DemandWorkbookImport.Read(stream);
            });
        }
        catch (Exception error)
        {
            editor.SetResult($"Classeur illisible. {error.GetBaseException().Message}", InfoBarSeverity.Error);
            return null;
        }
        finally { saving = false; }
    }

    private async void ExportDemandWorkbook(object? sender, DemandWorkbook book)
    {
        if (saving || sender is not ImportedEditor editor)
            return;

        saving = true;
        try
        {
            var invalid = Path.GetInvalidFileNameChars();
            var name = string.Concat(book.Center.Take(100).Select(character => invalid.Contains(character) ? '_' : character)).Trim();
            var picker = new FileSavePicker { SuggestedFileName = $"Demandes - {name}" };
            picker.FileTypeChoices.Add("Classeur Excel", new[] { ".xlsx" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSaveFileAsync();
            if (file is null)
                return;

            await Task.Run(() => book.Write(file.Path));
            editor.SetResult($"Demandes exportées · {file.Name}", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            editor.SetResult($"Export impossible. {error.GetBaseException().Message}", InfoBarSeverity.Error);
        }
        finally
        {
            saving = false;
        }
    }

    private async void ExportBomWorkbook(object? sender, BomWorkbook book)
    {
        if (saving || sender is not ImportedEditor editor)
            return;

        saving = true;
        try
        {
            var invalid = Path.GetInvalidFileNameChars();
            var name = string.Concat(book.Product.Take(100).Select(character => invalid.Contains(character) ? '_' : character)).Trim();
            var picker = new FileSavePicker { SuggestedFileName = $"Nomenclature - {name} - {book.Quantity}" };
            picker.FileTypeChoices.Add("Classeur Excel", new[] { ".xlsx" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSaveFileAsync();
            if (file is null)
                return;

            await Task.Run(() => book.Save(file.Path));
            editor.SetResult($"Nomenclature exportée · {file.Name}", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            editor.SetResult($"Export impossible. {error.GetBaseException().Message}", InfoBarSeverity.Error);
        }
        finally
        {
            saving = false;
        }
    }


    private async void ChangeXmlMode(object sender, RoutedEventArgs args)
    {
        if (LiveXmlButton.IsChecked == true)
        {
            SetBusy(true);
            try
            {
                await ReadXmlFromEditor();
                manualXml = XmlInput.Text;
            }
            catch (Exception error)
            {
                LiveXmlButton.IsChecked = false;
                ResetResult($"Lecture du XML impossible. {error.Message}", InfoBarSeverity.Error);
                return;
            }
            finally
            {
                SetBusy(false);
            }
        }

        RefreshXml();
    }

    private void RefreshXml()
    {
        pendingXmlCheck = null;
        refreshingXml = true;
        try
        {
            UpdateXmlControls();
            if (LiveXmlButton.IsChecked != true)
            {
                XmlInput.Text = manualXml;
                ResetResult("XML libre. Vous pouvez le modifier ou charger un fichier.");
                return;
            }

            var (xml, message) = activeInstancePage switch
            {
                "draft" => (DraftView.GetXmlPreview(), "Aperçu de l’instance en cours de création."),
                "demo" => (HelpDemoView.GetXmlPreview(), "Aperçu de la démonstration Kit Atlas."),
                "copy" => (CopyEditor.GetXmlPreview(), "Aperçu de la copie en cours, avec les modifications non enregistrées."),
                "import" when ReferenceEquals(importedDocument, editingDocument) =>
                    (CopyEditor.GetXmlPreview(), "Aperçu de la copie en cours, avec les modifications non enregistrées."),
                "import" when importedDocument is not null =>
                    (importedDocument.Root.Document!.ToString(), "Aperçu de l’instance importée."),
                _ => ("", "Ouvrez une instance ou la saisie guidée pour afficher son XML.")
            };
            XmlInput.Text = xml;
            ResetResult(message);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            XmlInput.Text = "";
            ResetResult($"Aperçu XML indisponible. {error.GetBaseException().Message}", InfoBarSeverity.Error);
        }
        finally
        {
            refreshingXml = false;
            validationSnapshot = null;
            UpdateXmlControls();
            SendXmlToEditor();
        }
    }

    private async void OpenXml(object sender, RoutedEventArgs args)
    {
        SetBusy(true);
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".xml");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                manualXml = await FileIO.ReadTextAsync(file);
                LiveXmlButton.IsChecked = false;
                RefreshXml();
                ResetResult($"Fichier chargé : {file.Name}. Vous pouvez le modifier avant de valider.");
            }
        }
        catch (Exception error)
        {
            ResetResult($"Ouverture impossible. {error.Message}", InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void ValidateXml(object sender, RoutedEventArgs args)
    {
        SetBusy(true);
        string? snapshot = null;
        try
        {
            if (IsXmlEditable)
                await ReadXmlFromEditor();
            snapshot = validationSnapshot = XmlInput.Text;
            ResetResult(T("Validation en cours…", "Checking the XML…"));
            var report = await Task.Run(() => InstanceXmlValidation.Validate(snapshot));
            if (validationSnapshot != snapshot || XmlInput.Text != snapshot)
                return;
            PresentXmlDiagnostics(report);
            Status.Severity = !report.IsValid ? InfoBarSeverity.Error
                : report.Messages.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
            UiLanguage.AttachDynamic(Status, InfoBar.MessageProperty, () => UiDiagnostics.Input(report.InputError) ?? (report.IsValid
                ? UiLanguage.Format("Aucune erreur bloquante. {0} diagnostic(s).", "No blocking errors. {0} diagnostic(s).", report.Messages.Count)
                : UiLanguage.Format("{0} erreur(s) bloquante(s).", "{0} blocking error(s).", report.Messages.Count(message => message.IsBlocking))));
        }
        catch (Exception error)
        {
            if (snapshot is null || (validationSnapshot == snapshot && XmlInput.Text == snapshot))
                ResetResult($"Validation interrompue. {error.Message}", InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnXmlChanged(object sender, TextChangedEventArgs args) => RecordXmlEdit();

    private void RecordXmlEdit()
    {
        if (refreshingXml || !IsXmlEditable)
            return;
        if (instanceXmlEdit is not null)
        {
            if (XmlInput.Text != validationSnapshot)
            {
                validationSnapshot = null;
                QueueLiveXmlCheck();
            }
            return;
        }
        if (manualXml == XmlInput.Text)
            return;

        manualXml = XmlInput.Text;
        // A deferred TextChanged notification can arrive after validation was started.
        if (XmlInput.Text != validationSnapshot)
        {
            validationSnapshot = null;
            QueueLiveXmlCheck();
            UpdateXmlControls();
        }
    }

    private void ResetResult(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        UiLanguage.Detach(Status, InfoBar.MessageProperty);
        Diagnostics.ItemsSource = null;
        SendXmlDiagnosticMarks([]);
        Status.Severity = severity;
        Status.Message = message;
    }

    private void SetBusy(bool busy)
    {
        xmlBusy = busy;
        if (busy)
        {
            pendingXmlCheck = null;
            xmlChangedDuringCheck = false;
        }
        else if (xmlChangedDuringCheck)
        {
            xmlChangedDuringCheck = false;
            QueueLiveXmlCheck();
        }
        UpdateXmlControls();
    }

    private void UpdateXmlControls()
    {
        var editing = instanceXmlEdit is not null;
        OpenButton.IsEnabled = LiveXmlButton.IsEnabled = !xmlBusy && !editing;
        ValidateButton.IsEnabled = !xmlBusy && (xmlEditorReady && IsXmlEditable ||
            !string.IsNullOrWhiteSpace(XmlInput.Text));
        XmlInput.IsReadOnly = xmlBusy || !IsXmlEditable;
        EditInstanceXmlButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        EditInstanceXmlButton.IsEnabled = !xmlBusy && LiveXmlButton.IsChecked == true && XmlInput.Text.Length > 0;
        ApplyInstanceXmlButton.Visibility = CancelInstanceXmlButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        ApplyInstanceXmlButton.IsEnabled = CancelInstanceXmlButton.IsEnabled = !xmlBusy;
    }
}











