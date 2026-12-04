using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor : UserControl
{
    private static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["capacityPerVehicle"] = "Capacité par véhicule",
        ["vehicleCount"] = "Nombre de véhicules",
        ["costPerVehicle"] = "Coût par véhicule",
        ["duration"] = "Durée (périodes)",
        ["allocation"] = "Affectation initiale",
        ["movement"] = "Trajet à vide",
        ["emptyMovements"] = "Trajets à vide",
        ["initialAllocation"] = "Répartition initiale",
        ["physicalFleet"] = "Flotte physique",
        ["lotSizingInstance"] = "Instance", ["supplyChain"] = "Chaîne logistique", ["planningHorizon"] = "Horizon de planification",
        ["items"] = "Articles", ["item"] = "Article", ["name"] = "Nom", ["id"] = "Identifiant",
        ["distributionCenters"] = "Centres de distribution", ["distributionCenter"] = "Centre de distribution",
        ["demands"] = "Demandes", ["demand"] = "Demande", ["quantities"] = "Quantités", ["quantity"] = "Quantité",
        ["itemId"] = "Identifiant de l’article", ["distributionCenterId"] = "Identifiant du centre",
        ["billOfMaterialsLevel"] = "Niveau de nomenclature", ["componentRequirements"] = "Nomenclatures",
        ["plants"] = "Usines", ["suppliers"] = "Fournisseurs", ["standaloneWarehouses"] = "Entrepôts autonomes",
        ["inventories"] = "Stocks", ["supplierDeliveries"] = "Livraisons fournisseurs", ["transportResources"] = "Moyens de transport",
        ["productionRoutings"] = "Gammes de production", ["productionCharacteristics"] = "Paramètres de production",
        ["capacityConstraint"] = "Contrainte de capacité", ["fixedUsageCost"] = "Coût fixe d’utilisation",
        ["transportCharacteristics"] = "Paramètres de transport", ["knownResults"] = "Résultats connus",
        ["problemClassification"] = "Classification du problème", ["productStructure"] = "Structure des articles",
        ["instanceId"] = "Identifiant de l’instance",
        ["createdBy"] = "Créé par",
        ["formatVersion"] = "Version du format",
        ["description"] = "Description",
        ["sourceInformation"] = "Source des données",
        ["createdAtUtc"] = "Date de création (UTC)",
        ["modifiedAtUtc"] = "Dernière modification (UTC)",
        ["closedLoopReturnStreams"] = "Flux de retour",
        ["transportLanes"] = "Liaisons de transport",
        ["transportLane"] = "Liaison de transport",
        ["transportAssignments"] = "Affectations de transport",
        ["transportAssignment"] = "Affectation de transport",
        ["transportFormatVersion"] = "Version du format de transport",
        ["transportResource"] = "Moyen de transport",
        ["transportResourceId"] = "Identifiant du moyen de transport",
        ["laneId"] = "Identifiant de la liaison",
        ["origin"] = "Origine",
        ["destination"] = "Destination",
        ["warehouse"] = "Entrepôt",
        ["warehouses"] = "Entrepôts",
        ["standaloneWarehouse"] = "Entrepôt autonome",
        ["inventory"] = "Stock",
        ["supplier"] = "Fournisseur",
        ["plant"] = "Usine",
        ["plantId"] = "Identifiant de l’usine",
        ["supplierId"] = "Identifiant du fournisseur",
        ["workCenters"] = "Postes de charge",
        ["workCenter"] = "Poste de charge",
        ["workCenterId"] = "Identifiant du poste de charge",
        ["parentItemId"] = "Identifiant de l’article parent",
        ["componentItemId"] = "Identifiant du composant",
        ["componentRequirement"] = "Lien de nomenclature",
        ["productionRouting"] = "Gamme de production",
        ["productionCharacteristic"] = "Paramètre de production",
        ["transportCharacteristic"] = "Paramètre de transport",
        ["supplierDelivery"] = "Livraison fournisseur",
        ["distributionCenterSourcings"] = "Approvisionnements des centres",
        ["distributionCenterSourcing"] = "Approvisionnement du centre",
        ["salesOptions"] = "Options de vente",
        ["salesOption"] = "Option de vente",
        ["capacity"] = "Capacité",
        ["capacities"] = "Capacités",
        ["leadTime"] = "Délai",
        ["leadTimes"] = "Délais",
        ["setupTime"] = "Temps de préparation",
        ["setupCost"] = "Coût de préparation",
        ["purchasePrice"] = "Prix d’achat",
        ["purchasePrices"] = "Prix d’achat par période",
        ["sellingPrice"] = "Prix de vente",
        ["productionCost"] = "Coût de production",
        ["transportCost"] = "Coût de transport",
        ["holdingCost"] = "Coût de stockage",
        ["initialInventory"] = "Stock initial",
        ["inventoryBalanceRule"] = "Règle d’équilibre des stocks",
        ["safetyStock"] = "Stock de sécurité",
        ["additionalCapacity"] = "Capacité supplémentaire",
        ["additionalCapacityCost"] = "Coût de la capacité supplémentaire",
        ["referenceId"] = "Identifiant de référence",
        ["kind"] = "Type",
        ["value"] = "Valeur",
        ["values"] = "Valeurs",
        ["comment"] = "Commentaire",
        ["tags"] = "Étiquettes",
        ["tag"] = "Étiquette",
        ["knownResult"] = "Résultat connu",
        ["bestKnownResultId"] = "Identifiant du meilleur résultat connu",
        ["declaredType"] = "Type déclaré",
        ["detectedType"] = "Type détecté",
        ["checkStatus"] = "État du contrôle",
        ["hasCycle"] = "Cycle détecté",
        ["maximumDepth"] = "Profondeur maximale",
        ["analyzerVersion"] = "Version de l’analyseur",
        ["supplyChainFingerprint"] = "Empreinte de la chaîne logistique",
        ["rootItemIds"] = "Identifiants des articles racines",
        ["leafItemIds"] = "Identifiants des articles feuilles",
        ["sharedComponentItemIds"] = "Identifiants des composants partagés",
        ["analyzedAtUtc"] = "Date d’analyse (UTC)",
        ["analysisComment"] = "Commentaire d’analyse",
        ["status"] = "État",
        ["features"] = "Caractéristiques du problème",
        ["matches"] = "Correspondances",
        ["unclassifiedFeatureCodes"] = "Codes des caractéristiques non classées",
        ["warnings"] = "Avertissements",
        ["errors"] = "Erreurs",
        ["primaryProblemTypeCode"] = "Code du type de problème principal",
        ["primaryProblemTypeName"] = "Nom du type de problème principal",
        ["classifierVersion"] = "Version du classificateur",
        ["catalogName"] = "Nom du catalogue",
        ["catalogVersion"] = "Version du catalogue",
        ["classifiedAtUtc"] = "Date de classification (UTC)",
        ["aggregationMode"] = "Mode de combinaison", ["criteria"] = "Critères", ["criterion"] = "Critère",
        ["executionCriteria"] = "Paramètres d’exécution", ["enabled"] = "Actif", ["weight"] = "Poids", ["priority"] = "Priorité",
        ["absoluteTolerance"] = "Tolérance absolue", ["objectivePolicy"] = "Politique d’optimisation",
        ["periodicOperatingExpenditureBudget"] = "Budget d’exploitation par période",
        ["cashFlowPolicy"] = "Trésorerie", ["initialCashBalance"] = "Solde initial",
        ["receiptDelayPeriods"] = "Délai d’encaissement", ["disbursementDelayPeriods"] = "Délai de décaissement",
        ["enforceMinimumCashBalance"] = "Contrôle du solde minimal", ["fixedNetCashFlow"] = "Flux net fixe par période",
        ["minimumCashBalance"] = "Solde minimal par période",
        ["recommendationReport"] = "Recommandations",
        ["productionSetupFamilies"] = "Familles de préparation",
        ["nil"] = "Valeur absente",
        ["unit"] = "Unité",
        ["cost"] = "Coût",
        ["minimumLotSize"] = "Taille de lot minimale",
        ["maximumLotSize"] = "Taille de lot maximale",
        ["period"] = "Période",
        ["closedLoopReturnStream"] = "Flux de retour",
        ["result"] = "Résultat",
    };

    private static readonly Sheet[] Workbook =
    [
        new("Vue du modèle", Symbol.Home, []),
        new("Articles", Symbol.List, ["items", "componentRequirements"]),
        new("Distribution", Symbol.Calendar, ["distributionCenters"]),
        new("Sites et ressources", Symbol.MapPin, ["plants", "standaloneWarehouses", "inventories", "productionRoutings", "productionCharacteristics", "productionSetupFamilies", "productionSetupFamilyTimes"]),
        new("Transport", Symbol.World, ["transportResources", "transportLanes", "transportAssignments", "transportCharacteristics"]),
        new("Achats", Symbol.Shop, ["suppliers", "supplierDeliveries"]),
        new("Objectifs et analyses", Symbol.More, ["objectivePolicy", "periodicOperatingExpenditureBudget", "cashFlowPolicy"])

    ];

    private GuidedInstanceDocument? document;
    private int selectedSheet;
    private bool updatingSheets;
    private XElement? current;
    private XElement? diagramSelection;
    private XElement? flowReturnSite;
    private Action<XElement>? selectOnDiagram;
    private string? diagramCaption;
    private bool diagramOpen;
    private bool ProductCatalogOpen => !diagramOpen && selectedSheet == 1 && current is null && document?.Root.Element("supplyChain") is not null;
    private bool DistributionCenterOpen => !diagramOpen && current?.Name == "distributionCenter";
    private bool plantSheetOpen;
    private bool CanReplayEdits => !busy && (diagramOpen || current?.Name == "supplyChain" || ProductCatalogOpen || DistributionCenterOpen || plantSheetOpen || warehouseStockSheetOpen && current is XElement site && WarehouseSiteKind(site) is not null);
    private Button? refreshDiagram;
    private readonly Stack<DiagramEdit> undoEdits = new();
    private readonly Stack<DiagramEdit> redoEdits = new();
    internal string GetXmlPreview() => document?.Root.Document?.ToString() ?? "";

    private string modelSnapshot = "";
    private string savedSnapshot = "";
    private EditView? beforeMutation;
    private bool replayingEdit;

    private sealed record EditView(int[]? Selection, int[]? Current, int[]? ReturnSite);
    private sealed record WorkCenterBookmark(int[] Path, string? PlantReference, string? Reference, string RecordSnapshot);
    private sealed record PlantRecordReferenceChange(string? PlantReference, string Before, string After, int[]? PlantPath = null);
    private sealed record DiagramEdit(string Before, string After, EditView BeforeView, EditView AfterView, string OriginalLabel, object? Group, WorkCenterBookmark? RemovedCenter, WorkCenterBookmark? DuplicatedCenter, PlantRecordReferenceChange? RecordReferenceChange, Func<string>? LocalizedLabel)
    {
        public string Label => LocalizedLabel?.Invoke() ?? OriginalLabel;
    }
    private string? validatedSnapshot;
    private string sourceName = "";
    private bool busy;
    private readonly List<(FrameworkElement Input, TextBlock Message, XObject Target)> fields = [];

    internal event EventHandler<(string Snapshot, string SourceName)>? SaveRequested;
    internal bool HasChanges { get; private set; }
    internal bool IsBusy => busy;

    private readonly Flyout diagnosticsFlyout;

    public ImportedEditor()
    {
        InitializeComponent();
        UiLanguage.Attach(WorkbookTitle, TextBlock.TextProperty, "Modèle de planification", "Planning model");
        UiCaptions.Attach(WorkbookNetworkButton, ContentControl.ContentProperty, "Schéma logistique");
        UiLanguage.Attach(WorkbookNetworkButton, AutomationProperties.NameProperty, "Schéma logistique", "Network diagram");
        UiLanguage.Attach(WorkbookHelpButton, AutomationProperties.NameProperty, "Aide de cette fiche", "Help for this page");
        UiLanguage.Attach(WorkbookHelpButton, ToolTipService.ToolTipProperty, "Aide de cette fiche (F1)", "Help for this page (F1)");
        UiCaptions.Attach(WorkbookValidateLabel, TextBlock.TextProperty, "Vérifier");
        UiLanguage.Attach(ValidateButton, AutomationProperties.NameProperty, "Vérifier la cohérence", "Validate data");
        UiCaptions.Attach(WorkbookUndoTitle, TextBlock.TextProperty, "Annuler");
        UiCaptions.Attach(WorkbookRedoTitle, TextBlock.TextProperty, "Rétablir");
        UiCaptions.Attach(DiagramHistoryButton, ContentControl.ContentProperty, "Historique");
        UiLanguage.Attach(DiagramHistoryButton, AutomationProperties.NameProperty, "Historique des modifications", "Edit history");
        UiCaptions.Attach(WorkbookInspectorHeading, TextBlock.TextProperty, "Fiche de modification");
        UiCaptions.Attach(WorkbookDiagnosticsHeading, TextBlock.TextProperty, "Cohérence des données");
        UiLanguage.Attach(DiagnosticScope, TextBlock.TextProperty,
            "Ici, vous vérifiez les données. La faisabilité du plan se vérifie après résolution.",
            "Validate the input data here. Check plan feasibility after solving.");
        var compactMenu = new MenuFlyout();
        foreach (var (sheet, index) in Workbook.Select((sheet, index) => (sheet, index)))
        {
            var menuItem = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(sheet.Icon) }, MenuFlyoutItem.TextProperty, sheet.Title);
            menuItem.Click += (_, _) => { if (!busy) OpenSheet(index); };
            compactMenu.Items.Add(menuItem);
        }
        CompactSheets.Flyout = compactMenu;
        SidePanel.Children.Remove(DiagnosticsPanel);
        diagnosticsFlyout = new Flyout { Content = DiagnosticsPanel, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Right };
        AddHistoryShortcut(Windows.System.VirtualKey.Z, undoEdits, () => ReplayEdit(undoEdits, redoEdits, false));
        AddHistoryShortcut(Windows.System.VirtualKey.Y, redoEdits, () => ReplayEdit(redoEdits, undoEdits, true));
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.F10 && IsKeyPressed(Windows.System.VirtualKey.Shift) &&
                OpenFocusedContextMenu())
            {
                args.Handled = true;
                return;
            }

            if (IsKeyPressed(Windows.System.VirtualKey.Control) &&
                args.Key is Windows.System.VirtualKey.Z or Windows.System.VirtualKey.Y &&
                replayStockDraft is { } replayDraft)
            {
                replayDraft(args.Key == Windows.System.VirtualKey.Z);
                args.Handled = true;
                return;
            }
            if (!CanReplayEdits ||
                (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) &
                    Windows.UI.Core.CoreVirtualKeyStates.Down) == 0)
                return;

            if (args.Key == Windows.System.VirtualKey.Z && undoEdits.Count > 0)
            {
                args.Handled = true;
                ReplayEdit(undoEdits, redoEdits, false);
            }
            else if (args.Key == Windows.System.VirtualKey.Y && redoEdits.Count > 0)
            {
                args.Handled = true;
                ReplayEdit(redoEdits, undoEdits, true);
            }
        };
        foreach (var sheet in Workbook)
        {
            Sheets.Items.Add(new ListViewItem
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7,
                    Children = { new SymbolIcon(sheet.Icon), UiCaptions.Attach(new TextBlock(), TextBlock.TextProperty, sheet.Title) }
                }
            });
        }
    }

    private void AddHistoryShortcut(Windows.System.VirtualKey key, Stack<DiagramEdit> history, Action action)
    {
        var shortcut = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
        {
            Key = key, Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        shortcut.Invoked += (_, args) =>
        {
            if (replayStockDraft is { } replayDraft)
            {
                replayDraft(key == Windows.System.VirtualKey.Z);
                args.Handled = true;
                return;
            }
            if (!CanReplayEdits || history.Count == 0)
                return;
            args.Handled = true;
            action();
        };
        KeyboardAccelerators.Add(shortcut);
    }

    private bool OpenFocusedContextMenu()
    {
        if (busy || XamlRoot is not { } root)
            return false;

        for (var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as DependencyObject;
            node is not null && !ReferenceEquals(node, this);
            node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is FrameworkElement { ContextFlyout: { } menu } target)
            {
                menu.ShowAt(target);
                return true;
            }
        }
        return false;
    }

    private void UndoDiagramEdit(object sender, RoutedEventArgs args) => ReplayEdit(undoEdits, redoEdits, false);

    private void RedoDiagramEdit(object sender, RoutedEventArgs args) => ReplayEdit(redoEdits, undoEdits, true);

    private void UpdateHistoryButtons()
    {
        HistoryBar.Visibility = diagramOpen || ProductCatalogOpen || plantSheetOpen ? Visibility.Visible : Visibility.Collapsed;
        DiagramHistoryButton.IsEnabled = CanReplayEdits && (undoEdits.Count > 0 || redoEdits.Count > 0);
        Update(undoEdits, UndoDiagramButton, UndoDiagramLabel, "Annuler", "Ctrl+Z");
        Update(redoEdits, RedoDiagramButton, RedoDiagramLabel, "Rétablir", "Ctrl+Y");

        void Update(Stack<DiagramEdit> history, Button button, TextBlock label, string command, string shortcut)
        {
            history.TryPeek(out var edit);
            string ActionLabel() => edit?.Label ?? UiLanguage.Text("Aucune action", "No action");
            string Description() => $"{UiCaptions.Get(command)} · {ActionLabel()} ({shortcut})";
            UiLanguage.AttachDynamic(label, TextBlock.TextProperty, ActionLabel);
            UiLanguage.AttachDynamic(button, AutomationProperties.NameProperty, Description);
            UiLanguage.AttachDynamic(button, ToolTipService.ToolTipProperty, Description);
            button.IsEnabled = CanReplayEdits && edit is not null;
        }
    }


    private MenuFlyout CreateSheetContextMenu(string title, params (string Text, Symbol Icon, Action Run)[] commands)
    {
        var menu = new MenuFlyout();
        foreach (var (text, icon, run) in commands)
            AddContextCommand(menu, text, icon, () => { if (!busy) run(); });
        AddContextCommand(menu, "Copier le libellé", Symbol.Copy, () =>
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(title);
            try
            {
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                SetResult("Presse-papiers indisponible. Réessayez dans un instant.", InfoBarSeverity.Warning);
            }
        });
        AppendContextHistory(menu);
        return menu;
    }

    private static MenuFlyoutItem AddContextCommand(MenuFlyout menu, string text, Symbol icon, Action run, string shortcut = "")
    {
        var item = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(icon), KeyboardAcceleratorTextOverride = shortcut },
            MenuFlyoutItem.TextProperty, text);
        menu.Opening += (_, _) => item.Text = UiCaptions.Get(text);
        item.Click += (_, _) => run();
        menu.Items.Add(item);
        return item;
    }

    private void AppendContextHistory(MenuFlyout menu)
    {
        menu.Items.Add(new MenuFlyoutSeparator());
        var undo = AddContextCommand(menu, "Annuler", Symbol.Undo, () => ReplayEdit(undoEdits, redoEdits, false), "Ctrl+Z");
        var redo = AddContextCommand(menu, "Rétablir", Symbol.Redo, () => ReplayEdit(redoEdits, undoEdits, true), "Ctrl+Y");
        menu.Opening += (_, _) =>
        {
            undo.IsEnabled = CanReplayEdits && undoEdits.Count > 0;
            redo.IsEnabled = CanReplayEdits && redoEdits.Count > 0;
        };
    }

    private static string ActionCount(int count) => string.Format(
        count == 1 ? UiLanguage.Text("{0} action", "{0} action") : UiLanguage.Text("{0} actions", "{0} actions"), count);

    private void OnDiagramHistoryOpening(object sender, object args)
    {
        if (sender is not MenuFlyout menu)
            return;

        menu.Items.Clear();
        AddDirection("Annuler", undoEdits, redoEdits, false);
        AddDirection("Rétablir", redoEdits, undoEdits, true);

        void AddDirection(string title, Stack<DiagramEdit> source, Stack<DiagramEdit> destination, bool redo)
        {
            var count = source.Count;
            var group = new MenuFlyoutSubItem
            {
                Text = $"{UiCaptions.Get(title)} · {ActionCount(count)}", IsEnabled = count > 0
            };
            menu.Items.Add(group);
            if (!source.TryPeek(out var first))
                return;

            const int visibleActions = 12;
            var steps = 0;
            foreach (var edit in source.Take(visibleActions))
            {
                steps++;
                AddItem(steps, $"{steps}. {edit.Label}");
            }

            if (count > visibleActions)
            {
                group.Items.Add(new MenuFlyoutSeparator());
                AddItem(count, $"{(redo ? UiLanguage.Text("Tout rétablir", "Redo all") : UiLanguage.Text("Tout annuler", "Undo all"))} · {ActionCount(count)}");
            }

            void AddItem(int total, string text)
            {
                var item = new MenuFlyoutItem { Text = text };
                AutomationProperties.SetName(item,
                    $"{UiCaptions.Get(title)} · {ActionCount(total)} · {text}");
                item.Click += (_, _) =>
                {
                    if (source.TryPeek(out var current) && ReferenceEquals(first, current))
                        ReplayEdit(source, destination, redo, total);
                };
                group.Items.Add(item);
            }
        }
    }


    private void ClearEditHistory()
    {
        undoEdits.Clear();
        stockDetailReturn = null;
        plantSheetOpen = false;
        plantCapacityViews.Clear();
        inspectedPlantArticle = null;
        expandedRouteGraph = null;
        plantRoutingPanelExpanded = false;
        plantDiagramResource = null;
        plantDiagramExpanded = false;
        demandGridViews.Clear();
        productDemandReturn = null;
        productDemandPeriod = null;
        demandControlFilter = default;
        demandControlTarget = null;
        redoEdits.Clear();
        UpdateHistoryButtons();
    }


    private string? layoutPath;
    private NetworkLayout networkLayout = new();

    internal void SaveNetworkLayout(string path, bool overwrite = true) => networkLayout.Save(path, overwrite);

    private void PersistNetworkLayout()
    {
        if (layoutPath is null)
            return;
        try
        {
            SaveNetworkLayout(layoutPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetResult($"Disposition conservée pendant cette session. Enregistrement impossible : {error.Message}", InfoBarSeverity.Warning);
        }
    }

    internal GuidedInstanceDocument? XmlEditDocument => document;

    internal void ApplyXmlEdit(GuidedInstanceDocument candidate)
    {
        if (document is null || busy)
            throw new InvalidOperationException("La copie de travail est indisponible.");

        beforeMutation = CaptureEditView();
        document.ReplaceContent(candidate);
        Changed("Application des modifications XML");
        current = null;
        fields.Clear();
        selectedProduct = null;
        expandedProductBranches.Clear();
        flatProductionQuantities.Clear();
        SetSheet(0);
        if (creationWorkflow)
            GoToCreationStep(creationStep);
        else
            RenderOverview();
        SetResult("XML appliqué à la saisie guidée.", InfoBarSeverity.Success);
    }

    internal void Load(GuidedInstanceDocument value, string fileName, string? path, bool isUnsaved = false)
    {
        ClearEditHistory();
        if (document is not null)
            document.Root.Changing -= CaptureBeforeMutation;
        document = value;
        value.Root.Changing += CaptureBeforeMutation;
        beforeMutation = null;
        modelSnapshot = value.Snapshot();
        savedSnapshot = isUnsaved ? "" : modelSnapshot;
        sourceName = fileName;
        UiLanguage.AttachDynamic(SourceLabel, TextBlock.TextProperty, () => path is null
            ? UiLanguage.Text("Instance de travail · Enregistrez une copie pour conserver vos modifications.",
                "Working instance · Save a copy to keep your changes.")
            : $"{fileName} · {UiLanguage.Text("Travaillez sur une copie. Le fichier importé reste intact.", "Work on a copy. The imported file is kept intact.")}");
        current = null;
        SetSheet(0);
        selectedProduct = null;
        expandedProductBranches.Clear();
        flatProductionQuantities.Clear();
        HasChanges = isUnsaved;
        validatedSnapshot = null;
        Issues.ItemsSource = null;
        IssueHint.Text = UiLanguage.Text("Sélectionnez Vérifier pour contrôler l’instance.", "Select Validate to check the instance.");
        SetResult("Choisissez une section ou vérifiez l’instance.", InfoBarSeverity.Informational);
        layoutPath = path;
        try
        {
            networkLayout = path is null ? new NetworkLayout() : NetworkLayout.Load(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            networkLayout = new NetworkLayout();
            SetResult($"Disposition précédente illisible. La disposition automatique est affichée : {error.Message}", InfoBarSeverity.Warning);
        }
        RenderOverview();
    }

    internal void SetBusy(bool value)
    {
        busy = value;
        UpdateHistoryButtons();
        Fields.IsHitTestVisible = !value;
        ValidateButton.IsEnabled = !value;
        SaveButton.IsEnabled = !value && validatedSnapshot is not null;
    }

    internal void CopySaved()
    {
        HasChanges = false;
        savedSnapshot = modelSnapshot;
        ClearEditHistory();
        Result.ActionButton = null;
    }

    internal void SetResult(string message, InfoBarSeverity severity)
    {
        Result.ActionButton = null;
        UiCaptions.Attach(Result, InfoBar.MessageProperty, message);
        UpdateHistoryButtons();
        Result.Severity = severity;
        SaveButton.IsEnabled = !busy && validatedSnapshot is not null;
    }

    private void GoBack(object sender, RoutedEventArgs args)
    {
        if (diagramOpen)
        {
            RenderOverview();
            return;
        }
        if (selectedSheet == 1 && current?.Parent?.Name is XName productCollection &&
            (productCollection == "items" || productCollection == "componentRequirements"))
        {
            OpenSheet(1);
            return;
        }
        if (selectedSheet == 2 && current?.Parent?.Name == "distributionCenters")
        {
            OpenSheet(2);
            return;
        }
        if ((current?.Name == "inventory" || current is { Name.LocalName: "unitUsageCost", Parent.Name.LocalName: "inventory" }) && stockDetailReturn is { } site &&
            site.Document == document?.Root.Document)
        {
            Open(site);
            return;
        }
        if (selectedSheet == 3 && current?.Parent?.Name is XName siteCollection &&
            (siteCollection == "plants" || siteCollection == "standaloneWarehouses"))
        {
            OpenSheet(3);
            return;
        }
        if (current?.Parent is XElement ownerCollection && IsCenterCollection(ownerCollection.Name))
        {
            var center = document is null ? null : GuidedModelLinks.From(document.Root, current)
                .FirstOrDefault(link => link.Label == "Centre de distribution")?.Destination;
            if (center is not null)
                Open(center);
            else
                OpenNetwork();
            return;
        }
        if (current?.Parent is XElement parent && parent != document?.Root.Element("supplyChain"))
            Open(parent);
        else
            OpenSheet(selectedSheet);
    }

    private void OnWorkbookHeaderSizeChanged(object sender, SizeChangedEventArgs args)
    {
        var compact = args.NewSize.Width < 880;
        Grid.SetColumnSpan(WorkbookHeading, compact ? 2 : 1);
        Grid.SetColumn(WorkbookActions, compact ? 0 : 1);
        Grid.SetColumnSpan(WorkbookActions, compact ? 2 : 1);
        Grid.SetRow(WorkbookActions, compact ? 1 : 0);
        var useMenu = args.NewSize.Width < 1050;
        Sheets.Visibility = useMenu ? Visibility.Collapsed : Visibility.Visible;
        CompactSheets.Visibility = useMenu ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FitWorkbookContent(bool fit)
    {
        FieldsScroll.HorizontalScrollMode = fit ? ScrollMode.Disabled : ScrollMode.Enabled;
        FieldsScroll.HorizontalScrollBarVisibility = fit ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    private void OnSheetChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!updatingSheets && document is not null && Sheets.SelectedIndex >= 0)
            OpenSheet(Sheets.SelectedIndex);
    }

    private void SetSheet(int index)
    {
        selectedSheet = index;
        if (creationWorkflow && index > 0)
        {
            var step = Array.FindIndex(CreationSteps, candidate => candidate.Sheet == index);
            if (step >= 0 && step != creationStep)
                UpdateCreationStep(step);
        }
        CompactSheets.Content = SupplierCommand(Workbook[index].Icon, UiCaptions.Get(Workbook[index].Title));
        updatingSheets = true;
        Sheets.SelectedIndex = index;
        updatingSheets = false;
        HelpContextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OpenSheet(int index)
    {
        stockDetailReturn = null;
        plantSheetOpen = false;
        plantCapacityViews.Clear();
        plantDiagramResource = null;
        plantDiagramExpanded = false;
        productDemandReturn = null;
        if (index != 1)
            productDemandPeriod = null;
        if (document is null)
            return;

        SetDiagramMode(false);
        SetSheet(index);
        FitWorkbookContent(index is 0 or 5 or 6);
        Location.ContextFlyout = null;
        if (index == 0)
        {
            RenderOverview();
            return;
        }

        current = null;
        UpdateHistoryButtons();
        fields.Clear();
        Fields.Children.Clear();
        BackButton.IsEnabled = false;
        UiLanguage.Detach(Location, TextBlock.TextProperty);
        Location.Text = UiCaptions.Get(Workbook[index].Title);
        RecordLinks.Visibility = Visibility.Collapsed;
        var chain = document.Root.Element("supplyChain");
        if (index == 1 && chain is not null)
        {
            RenderProductCatalog(chain);
            return;
        }
        if (index == 2 && chain is not null)
        {
            RenderDistributionCenters(chain, chain.Element("distributionCenters"));
            return;
        }
        if (index == 3 && chain is not null)
        {
            RenderSitesCatalog(chain, chain.Element("plants"));
            return;
        }
        if (index == 4 && chain is not null)
        {
            RenderTransport(chain);
            return;
        }
        if (chain is not null && index is 5 or 6)
        {
            RenderPlanningWorkspace(chain, purchasing: index == 5);
            FieldsScroll.ChangeView(0, 0, null, true);
            if (index == 5)
                return;
        }
        var names = Workbook[index].Sections.ToHashSet(StringComparer.Ordinal);
        var advancedStart = Fields.Children.Count;
        if (index == Workbook.Length - 1)
        {
            var covered = Workbook.SelectMany(sheet => sheet.Sections).ToHashSet(StringComparer.Ordinal);
            if (chain is not null)
                AddRecordLink("Paramètres de la chaîne logistique", chain);
            foreach (var child in document.Root.Elements().Where(child => child != chain && RequiresNavigation(child)))
                AddRecordLink(NodeTitle(child), child);
            if (chain is not null)
                names = document.Members(chain).Where(member => !member.IsAttribute)
                    .Select(member => member.Name.LocalName).Concat(chain.Elements().Select(child => child.Name.LocalName))
                    .Where(name => !IsCenterCollection(name) && !covered.Contains(name)).ToHashSet(StringComparer.Ordinal);
        }

        if (chain is null)
            Fields.Children.Add(new TextBlock { Text = "Ajoutez une chaîne logistique depuis la rubrique Instance.", TextWrapping = TextWrapping.Wrap });
        else
        {
            foreach (var name in names)
            {
                if (chain.Element(name) is XElement element)
                    AddRecordLink(Label(element.Name), element);
                else if (document.Members(chain).FirstOrDefault(member => !member.IsAttribute && member.Name == XName.Get(name)) is GuidedMember declaration)
                {
                    var add = new Button { Content = $"Ajouter · {Label(declaration.Name)}" };
                    add.Click += (_, _) =>
                    {
                        var added = document.AddChild(chain, declaration);
                        Changed();
                        Open(added);
                    };
                    Fields.Children.Add(add);
                }
            }
        }
        if (index == Workbook.Length - 1 && chain is not null && Fields.Children.Count > advancedStart)
        {
            var advanced = new StackPanel { Spacing = 7 };
            while (Fields.Children.Count > advancedStart)
            {
                var control = Fields.Children[advancedStart];
                Fields.Children.RemoveAt(advancedStart);
                advanced.Children.Add(control);
            }
            Fields.Children.Add(UiLanguage.Attach(new Expander { Content = advanced,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }, Expander.HeaderProperty, "Autres paramètres et analyses", "Other settings and analyses"));
        }
        FieldsScroll.ChangeView(0, 0, null, true);
    }

    private void ShowNetwork(object sender, RoutedEventArgs args) => OpenNetwork();

    private void OpenNetwork()
    {
        if (document is null || busy)
            return;

        stockDetailReturn = null;
        plantSheetOpen = false;
        plantCapacityViews.Clear();
        plantDiagramResource = null;
        plantDiagramExpanded = false;
        SetSheet(0);
        SetDiagramMode(true);
        diagramSelection = null;
        flowReturnSite = null;
        diagramCaption = null;
        current = null;
        fields.Clear();
        Fields.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        InspectorIcon.Content = null;
        InspectorEditIcon.Visibility = Visibility.Visible;
        InspectorTitle.Text = UiLanguage.Text("Fiche de sélection", "Selection details");
        InspectorTitle.ContextFlyout = null;
        InspectorHint.Text = "Sélectionnez un site ou une liaison pour modifier ses données.";
        BackButton.IsEnabled = true;
        Location.ContextFlyout = null;
        UiLanguage.Detach(Location, TextBlock.TextProperty);
        Location.Text = UiLanguage.Text("Schéma de la chaîne logistique", "Supply chain diagram");
        RenderDiagram();
        DiagramScroll.ChangeView(0, 0, null, true);
    }

    private void SetDiagramMode(bool value)
    {
        if (diagramOpen == value)
            return;

        diagramOpen = value;
        HelpContextChanged?.Invoke(this, EventArgs.Empty);
        UpdateHistoryButtons();
        var from = value ? MainPanel : InspectorPanel;
        var to = value ? InspectorPanel : MainPanel;
        from.Children.Remove(FieldsScroll);
        to.Children.Add(FieldsScroll);
        SideColumn.Width = new GridLength(value ? 400 : 0);
        SidePanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        DiagramScroll.Visibility = Inspector.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        if (!value)
        {
            DiagramScroll.Content = null;
            refreshDiagram = null;
            selectOnDiagram = null;
            flowReturnSite = null;
        }
    }

    private void RenderDiagram()
    {
        if (document is null)
            return;

        var network = GuidedSupplyNetwork.From(document.Root);
        diagramCaption = DescribeSelection(network, diagramSelection);
        if (current is not null)
            InspectorHint.Text = diagramCaption ?? "Modifiez les données de la sélection.";
        refreshDiagram = new Button { Content = "Actualiser le schéma", Visibility = Visibility.Collapsed };
        refreshDiagram.Click += (_, _) => RenderDiagram();
        var diagram = NetworkDiagram.Create(network, record => OpenDiagramRecord(record), OpenDiagramTransportAssignment, AddNetworkSite,
            (origin, destination) => GuidedNetworkEdits.Offer(document.Root, origin, destination),
            AddNetworkFlow, networkLayout, PersistNetworkLayout, diagramSelection, out var selectRecord);
        selectOnDiagram = selectRecord;
        DiagramScroll.Content = new StackPanel { Spacing = 10, Children = { refreshDiagram, diagram } };
    }


    private void OpenDiagramTransportAssignment(XElement lane, XElement assignment)
    {
        if (busy || document is null || !ReferenceEquals(lane.Document, document.Root.Document) ||
            !ReferenceEquals(assignment.Document, document.Root.Document))
            return;

        flowReturnSite = null;
        diagramSelection = lane;
        diagramCaption = DescribeSelection(GuidedSupplyNetwork.From(document.Root), lane);
        Open(assignment);
    }

    private void OpenDiagramRecord(XElement record, XElement? returnSite = null)
    {
        if (busy || document is null)
            return;
        if (!ReferenceEquals(record.Document, document.Root.Document) || record.Parent is null)
        {
            RenderDiagram();
            return;
        }

        flowReturnSite = returnSite;
        diagramSelection = record;
        diagramCaption = DescribeSelection(GuidedSupplyNetwork.From(document.Root), record);
        Open(record);
    }

    private void AddSiteFlows(GuidedSupplyNetwork network, SupplySite site, XElement? chain)
    {
        var flows = network.Flows.Where(flow => flow.Kind != FlowKind.Ownership).ToArray();
        AddDirection("Flux entrants", flows.Where(flow => flow.Destination == site), flow => flow.Origin, true);
        AddDirection("Flux sortants", flows.Where(flow => flow.Origin == site), flow => flow.Destination, false);

        void AddDirection(string title, IEnumerable<SupplyFlow> direction, Func<SupplyFlow, SupplySite> otherEnd, bool incoming)
        {
            var group = new StackPanel { Spacing = 5 };
            var rows = direction.ToArray();
            var header = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 0, 0, 3) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = incoming ? "↘" : "↗", FontSize = 17, Foreground = Brush(15, 64, 158) },
                    new TextBlock { Text = $"{title} · {rows.Length}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center }
                }
            });
            var add = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 5,
                    Children = { new SymbolIcon(Symbol.Add), UiCaptions.Attach(new TextBlock(), TextBlock.TextProperty, incoming ? "Ajouter une entrée" : "Ajouter une sortie") }
                }
            };
            UiCaptions.Attach(add, AutomationProperties.NameProperty, incoming ? "Ajouter une entrée" : "Ajouter une sortie");
            var formHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
            add.Click += (_, _) =>
            {
                if (busy)
                    return;
                var show = formHost.Visibility != Visibility.Visible;
                formHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                formHost.Content = show ? BuildSiteFlowForm(site, incoming, () => formHost.Visibility = Visibility.Collapsed) : null;
            };
            Grid.SetColumn(add, 1);
            header.Children.Add(add);
            group.Children.Add(header);
            group.Children.Add(formHost);
            if (rows.Length == 0)
                group.Children.Add(new TextBlock { Text = "Aucun flux" });

            foreach (var flow in rows)
            {
                var siteName = NetworkDiagram.Name(otherEnd(flow));
                var kind = GuidedSupplyNetwork.FlowLabel(flow.Kind);
                var itemId = GuidedSupplyNetwork.Id(flow.Record, "itemId");
                var item = itemId is int id && chain is not null ? GuidedSupplyNetwork.Records(chain, "items")
                    .FirstOrDefault(record => GuidedSupplyNetwork.Id(record) == id) : null;
                var detail = itemId is int number ? (string?)item?.Attribute("name") ?? $"Article {number}"
                    : (string?)flow.Record.Attribute("name") ?? kind;
                var entry = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(8, 4, 8, 4),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8,
                        Children =
                        {
                            new Microsoft.UI.Xaml.Shapes.Rectangle
                            {
                                Width = 4, Height = 16, Fill = NetworkDiagram.FlowColor(flow.Kind),
                                VerticalAlignment = VerticalAlignment.Center
                            },
                            NetworkDiagram.FlowIcon(flow, 15),
                            new TextBlock { Text = $"{siteName} · {detail}", TextTrimming = TextTrimming.CharacterEllipsis },
                        }
                    }
                };
                AutomationProperties.SetName(entry, $"{title} · {siteName} · {kind} · {detail}");
                ToolTipService.SetToolTip(entry, $"{siteName} · {kind} · {detail}");
                entry.Click += (_, _) =>
                {
                    if (busy)
                        return;
                    selectOnDiagram?.Invoke(flow.Record);
                    OpenDiagramRecord(flow.Record, site.Record);
                };
                var delete = new Button { Content = new SymbolIcon(Symbol.Delete), Padding = new Thickness(6, 3, 6, 3) };
                var route = $"{NetworkDiagram.Name(flow.Origin)} → {NetworkDiagram.Name(flow.Destination)}";
                AutomationProperties.SetName(delete, $"Supprimer {route} · {detail}");
                ToolTipService.SetToolTip(delete, $"Supprimer {route}");
                delete.Click += async (_, _) => await ConfirmRemoveSiteFlow(site, flow, detail);
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                entry.ContextFlyout = CreateSheetContextMenu(route,
                    ("Ouvrir la liaison", Symbol.OpenFile, () =>
                    {
                        selectOnDiagram?.Invoke(flow.Record);
                        OpenDiagramRecord(flow.Record, site.Record);
                    }),
                    ("Supprimer la liaison", Symbol.Delete, async () => await ConfirmRemoveSiteFlow(site, flow, detail)));
                row.Children.Add(entry);
                Grid.SetColumn(delete, 1);
                row.Children.Add(delete);
                group.Children.Add(row);
            }
            Fields.Children.Add(InspectorCard(group));
        }
    }


    private async Task ConfirmRemoveSiteFlow(SupplySite site, SupplyFlow flow, string detail)
    {
        if (busy || document is not { } instance || flow.Record.Document != instance.Root.Document ||
            flow.Record.Parent is null)
            return;

        XElement[] assignments = [];
        if (flow.Kind == FlowKind.TransportLane && flow.Record.Parent.Name == "transportLanes" &&
            instance.Root.Element("supplyChain") is XElement chain && GuidedSupplyNetwork.Id(flow.Record) is int laneId &&
            GuidedSupplyNetwork.Records(chain, "transportLanes").Count(lane => GuidedSupplyNetwork.Id(lane) == laneId) == 1)
        {
            assignments = GuidedSupplyNetwork.Records(chain, "transportAssignments")
                .Where(record => GuidedSupplyNetwork.Id(record, "laneId") == laneId).ToArray();
        }

        var description = new StackPanel { Spacing = 8 };
        description.Children.Add(new TextBlock
        {
            Text = $"{NetworkDiagram.Name(flow.Origin)} → {NetworkDiagram.Name(flow.Destination)}",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        });
        description.Children.Add(new TextBlock
        {
            Text = $"{GuidedSupplyNetwork.FlowLabel(flow.Kind)} · {detail}", TextWrapping = TextWrapping.Wrap
        });
        description.Children.Add(new TextBlock
        {
            Text = assignments.Length == 0 ? "Le flux sera retiré de la copie de travail."
                : $"Le flux et ses affectations de transport ({assignments.Length}) seront retirés de la copie de travail.",
            TextWrapping = TextWrapping.Wrap
        });
        var confirm = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Supprimer ce flux ?", Content = description,
            PrimaryButtonText = "Supprimer le flux", CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Close
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
            flow.Record.Document != instance.Root.Document)
            return;

        foreach (var assignment in assignments)
            assignment.Remove();
        flow.Record.Remove();
        Changed($"Suppression · {NetworkDiagram.Name(flow.Origin)} → {NetworkDiagram.Name(flow.Destination)}", anchor: site.Record);
        diagramSelection = site.Record;
        RenderDiagram();
        OpenDiagramRecord(site.Record);
        SetResult("Flux supprimé de la copie. Le schéma est à jour.", InfoBarSeverity.Success);
        var undo = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Annuler", "Cancel");
        AutomationProperties.SetName(undo, "Annuler la suppression du flux");
        ToolTipService.SetToolTip(undo, "Annuler la suppression (Ctrl+Z)");
        undo.Click += (_, _) => ReplayEdit(undoEdits, redoEdits, false);
        Result.ActionButton = undo;
    }

    private void ReplayEdit(Stack<DiagramEdit> source, Stack<DiagramEdit> destination, bool redo, int steps = 1)
    {
        if (!CanReplayEdits || document is null || steps < 1 || steps > source.Count)
            return;

        var inHorizon = current?.Name == "supplyChain" && !diagramOpen;
        var inPlant = plantSheetOpen;
        var displayedWarehousePath = warehouseStockSheetOpen ? ElementPath(current) : null;
        var displayedPlantPath = inPlant ? ElementPath(current) : null;
        var originalPlantReference = inPlant ? (string?)current?.Attribute("id") : null;
        var displayedPlantReference = originalPlantReference;
        var inDistribution = DistributionCenterOpen;
        var displayedCenterId = inDistribution ? GuidedSupplyNetwork.Id(current!) : null;
        var focusedDemandCell = inDistribution && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) is TextBox cell
            ? AutomationProperties.GetName(cell) : null;
        var inProductCatalog = ProductCatalogOpen;
        var displayedProduct = inProductCatalog ? ElementPath(selectedProduct) : null;
        var displayedProductId = inProductCatalog ? GuidedSupplyNetwork.Id(selectedProduct) : null;
        var expanded = inProductCatalog && selectedProduct is not null && expandedProductBranches.TryGetValue(selectedProduct, out var branches)
            ? branches : null;
        var horizontalOffset = FieldsScroll.HorizontalOffset;
        var verticalOffset = FieldsScroll.VerticalOffset;

        var restoredCenters = new List<WorkCenterBookmark>();
        var redonePlantEdits = new List<DiagramEdit>();
        var edit = source.Pop();
        for (var index = 0; index < steps; index++)
        {
            if (index > 0)
                edit = source.Pop();
            destination.Push(edit with { Group = null });
            if (!inPlant)
                continue;
            displayedPlantReference = FollowPlantReference(displayedPlantReference, displayedPlantPath, edit, redo);
            if (redo)
                redonePlantEdits.Add(edit);
            else if (edit.RemovedCenter is { } removed)
                restoredCenters.Add(removed);
        }

        var snapshot = redo ? edit.After : edit.Before;
        var root = document.Root;
        var restored = GuidedInstanceDocument.ParseSnapshot(snapshot);
        replayingEdit = true;
        try
        {
            document.ReplaceContent(restored);
        }
        finally
        {
            replayingEdit = false;
            beforeMutation = null;
        }
        modelSnapshot = snapshot;

        current = null;
        fields.Clear();
        if (inProductCatalog)
        {
            var catalog = root.Element("supplyChain")?.Element("items");
            selectedProduct = Find(displayedProduct);
            if (selectedProduct is null || selectedProduct.Parent != catalog || GuidedSupplyNetwork.Id(selectedProduct) != displayedProductId)
            {
                var matches = displayedProductId is int id
                    ? catalog?.Elements("item").Where(item => GuidedSupplyNetwork.Id(item) == id).Take(2).ToArray()
                    : null;
                selectedProduct = matches is { Length: 1 } ? matches[0] : null;
            }
            expandedProductBranches.Clear();
            if (selectedProduct is not null && expanded is not null)
                expandedProductBranches[selectedProduct] = expanded;

            OpenSheet(1);
            if (productDemandPeriod.HasValue)
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            else
            {
                FieldsScroll.UpdateLayout();
                FieldsScroll.ChangeView(horizontalOffset, verticalOffset, null, true);
            }
        }
        else if (inPlant)
        {
            var plants = root.Element("supplyChain")?.Element("plants");
            var plant = Find(displayedPlantPath);
            if (plant is null || plant.Name != "plant" || plant.Parent != plants || (string?)plant.Attribute("id") != displayedPlantReference)
            {
                var matches = displayedPlantReference is string reference
                    ? plants?.Elements("plant").Where(entry => (string?)entry.Attribute("id") == reference).Take(2).ToArray()
                    : null;
                plant = matches is { Length: 1 } ? matches[0] : null;
            }

            if (plant is null)
                OpenSheet(3);
            else
            {
                current = plant;
                var restoredCenter = Find((redo ? edit.DuplicatedCenter : edit.RemovedCenter)?.Path);
                var workCenters = plant.Element("workCenters");
                if (restoredCenter?.Name != "workCenter" || restoredCenter.Parent != workCenters)
                    restoredCenter = null;

                if (restoredCenter is null && originalPlantReference is not null && redonePlantEdits.Any(step => step.DuplicatedCenter is not null))
                {
                    var candidate = FindRedoneWorkCenter(originalPlantReference);
                    if (candidate?.Parent == workCenters)
                        restoredCenter = candidate;
                }

                // The exact path applies at the boundary snapshot. Earlier deletions need an identity check.
                if (restoredCenter is null && restoredCenters.Count > 0 && workCenters is not null)
                {
                    var plantReference = (string?)plant.Attribute("id");
                    if (plantReference is not null && plants!.Elements("plant").Count(candidate =>
                        (string?)candidate.Attribute("id") == plantReference) == 1)
                    {
                        foreach (var removed in restoredCenters.AsEnumerable().Reverse())
                        {
                            if (removed.PlantReference != plantReference || removed.Reference is null)
                                continue;
                            var matches = workCenters.Elements("workCenter").Where(center =>
                                (string?)center.Attribute("id") == removed.Reference).Take(2).ToArray();
                            if (matches.Length == 1 &&
                                matches[0].ToString(SaveOptions.DisableFormatting) == removed.RecordSnapshot)
                            {
                                restoredCenter = matches[0];
                                break;
                            }
                        }
                    }
                }
                var inspectorOffset = plantInspectorScroll?.VerticalOffset;
                Render(restoredWorkCenter: restoredCenter);
                FieldsScroll.UpdateLayout();
                FieldsScroll.ChangeView(horizontalOffset, verticalOffset, null, true);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
                if (restoredCenter is null && inspectorOffset is double offset && plantInspectorScroll is { } scroll)
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (plantInspectorScroll != scroll || current != plant)
                            return;
                        FieldsScroll.ChangeView(horizontalOffset, verticalOffset, null, true);
                        scroll.UpdateLayout();
                        scroll.ChangeView(null, offset, null, true);
                    });
            }
        }
        else if (inHorizon && root.Element("supplyChain") is { } restoredChain)
            Open(restoredChain);
        else if (displayedWarehousePath is not null)
        {
            if (Find(displayedWarehousePath) is { } warehouse && WarehouseSiteKind(warehouse) is not null)
                Open(warehouse);
            else
                OpenSheet(3);
        }
        else if (inDistribution)
        {
            var chain = root.Element("supplyChain");
            var centers = chain is null ? [] : GuidedSupplyNetwork.Records(chain, "distributionCenters")
                .Where(center => GuidedSupplyNetwork.Id(center) == displayedCenterId).Take(2).ToArray();
            if (centers.Length == 1)
            {
                Open(centers[0]);
                if (focusedDemandCell is not null)
                    fields.Select(field => field.Input).OfType<TextBox>()
                        .FirstOrDefault(input => AutomationProperties.GetName(input) == focusedDemandCell)?.Focus(FocusState.Programmatic);
                FieldsScroll.UpdateLayout();
                FieldsScroll.ChangeView(horizontalOffset, verticalOffset, null, true);
            }
            else
                OpenSheet(selectedSheet);
        }
        else
        {
            var view = redo ? edit.AfterView : edit.BeforeView;
            diagramSelection = Find(view.Selection);
            flowReturnSite = Find(view.ReturnSite);
            var target = Find(view.Current) ?? diagramSelection;
            if (target is null)
                OpenNetwork();
            else
            {
                RenderDiagram();
                Open(target);
            }
        }
        InvalidateValidation();
        if (refreshDiagram is not null)
            refreshDiagram.Visibility = Visibility.Collapsed;
        var result = steps == 1
            ? $"{(redo ? "Action refaite" : "Action annulée")} · {edit.Label}"
            : $"{steps} actions {(redo ? "refaites" : "annulées")} · {edit.Label}";
        SetResult($"{result}. {(inProductCatalog ? "La nomenclature est à jour." : inDistribution ? "La grille et le graphique sont à jour." : inPlant ? "La fiche usine est à jour." : displayedWarehousePath is not null ? "La fiche entrepôt est à jour." : inHorizon ? "Les séries par période sont à jour." : "Le schéma est à jour.")}", InfoBarSeverity.Success);

        XElement? FindRedoneWorkCenter(string plantReference)
        {
            var duplicatedReferences = new List<string>();
            ILookup<string, XElement>? centers = null;
            foreach (var step in redonePlantEdits)
            {
                plantReference = FollowPlantReference(plantReference, displayedPlantPath, step, redo: true)!;
                var stepRoot = ReferenceEquals(step, edit) ? root : XElement.Parse(step.After);
                var matches = GuidedSupplyNetwork.Records(stepRoot.Element("supplyChain") ?? stepRoot, "plants")
                    .Where(candidate => (string?)candidate.Attribute("id") == plantReference).Take(2).ToArray();
                var plantCenters = matches.Length == 1 ? matches[0].Element("workCenters")?.Elements("workCenter") : null;
                centers = (plantCenters ?? []).Where(center => center.Attribute("id") is not null)
                    .ToLookup(center => (string)center.Attribute("id")!, StringComparer.Ordinal);

                if (step.RecordReferenceChange is { } change && change.PlantReference == plantReference)
                {
                    var trackedIndex = duplicatedReferences.IndexOf(change.Before);
                    if (trackedIndex >= 0)
                        duplicatedReferences[trackedIndex] = change.After;
                }

                // A later edit may delete the copy and reuse its reference. Track it only while it is present.
                duplicatedReferences.RemoveAll(reference => centers[reference].Count() != 1);
                if (step.DuplicatedCenter is { } duplicated && duplicated.PlantReference == plantReference &&
                    duplicated.Reference is string reference && centers[reference].Count() == 1)
                    duplicatedReferences.Add(reference);
            }

            return duplicatedReferences.Count > 0 ? centers![duplicatedReferences[^1]].Single() : null;
        }

        XElement? Find(int[]? path)
        {
            if (path is null)
                return null;
            XElement? node = root;
            foreach (var index in path)
                node = node?.Elements().ElementAtOrDefault(index);
            return node;
        }
    }

    private static string? FollowPlantReference(string? reference, int[]? plantPath, DiagramEdit edit, bool redo)
    {
        if (edit.RecordReferenceChange is not { PlantReference: null, PlantPath: { } changedPath } change ||
            plantPath is null || !plantPath.SequenceEqual(changedPath))
            return reference;

        var prior = redo ? change.Before : change.After;
        return reference == prior ? (redo ? change.After : change.Before) : reference;
    }

    private int[]? ElementPath(XElement? node)
    {
        if (node is null || document is null || node.Document != document.Root.Document)
            return null;
        return node.AncestorsAndSelf().Reverse().Skip(1).Select(element => element.ElementsBeforeSelf().Count()).ToArray();
    }


    private static Border InspectorCard(FrameworkElement content) => new()
    {
        Child = content, CornerRadius = new CornerRadius(8), Padding = new Thickness(10),
        BorderThickness = new Thickness(1),
        Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
        BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"]
    };

    private FrameworkElement BuildSiteFlowForm(SupplySite site, bool incoming, Action close)
    {
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(0, 4, 0, 6) };
        if (document is not { } instance)
            return body;

        var choices = GuidedSupplyNetwork.From(instance.Root).Sites
            .Select(other => (Site: other, Offer: incoming
                ? GuidedNetworkEdits.Offer(instance.Root, other, site)
                : GuidedNetworkEdits.Offer(instance.Root, site, other)))
            .Where(option => option.Offer is not null)
            .OrderBy(option => NetworkDiagram.Name(option.Site), StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        body.Children.Add(new TextBlock
        {
            Text = $"{(incoming ? "Destination" : "Origine")} · {NetworkDiagram.Name(site)}",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        });
        if (choices.Length == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = "Aucun autre site ne peut être relié dans ce sens avec les données actuelles.",
                TextWrapping = TextWrapping.Wrap
            });
            return body;
        }

        var partner = new ComboBox
        {
            Header = incoming ? "Site d’origine" : "Site de destination",
            PlaceholderText = UiLanguage.Text("Choisir un site autorisé", "Choose an eligible site"), HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = choices.Select(choice => $"{NetworkDiagram.Name(choice.Site)} · {GuidedSupplyNetwork.FlowLabel(choice.Offer!.Kind)}").ToArray()
        };
        var article = new ComboBox
        {
            Header = UiLanguage.Text("Article", "Item"), PlaceholderText = UiLanguage.Text("Choisir un article", "Choose an item"), HorizontalAlignment = HorizontalAlignment.Stretch,
            Visibility = Visibility.Collapsed
        };
        var create = new Button
        {
            Content = UiLanguage.Text("Créer le flux", "Create flow"), IsEnabled = false, Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        var cancel = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Annuler", "Cancel");
        cancel.Click += (_, _) => close();
        var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        body.Children.Add(partner);
        body.Children.Add(article);
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { create, cancel } });
        body.Children.Add(feedback);

        IReadOnlyList<XElement> articles = [];
        partner.SelectionChanged += (_, _) =>
        {
            articles = partner.SelectedIndex >= 0 ? choices[partner.SelectedIndex].Offer!.Articles : [];
            article.ItemsSource = articles.Select(NodeTitle).ToArray();
            article.Visibility = articles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            article.SelectedIndex = articles.Count == 1 ? 0 : -1;
            Update();
        };
        article.SelectionChanged += (_, _) => Update();
        create.Click += (_, _) =>
        {
            if (busy || document != instance || partner.SelectedIndex < 0)
                return;

            var other = choices[partner.SelectedIndex].Site;
            try
            {
                var record = GuidedNetworkEdits.AddFlow(instance, incoming ? other : site, incoming ? site : other,
                    article.SelectedIndex >= 0 ? articles[article.SelectedIndex] : null);
                var route = incoming ? (Origin: other, Destination: site) : (Origin: site, Destination: other);
                Changed($"Ajout · {NetworkDiagram.Name(route.Origin)} → {NetworkDiagram.Name(route.Destination)}", anchor: site.Record, createdFlow: record);
                diagramSelection = record;
                RenderDiagram();
                OpenDiagramRecord(record, site.Record);
                SetResult("Flux créé dans la copie. Vérifiez l’instance avant de l’enregistrer.", InfoBarSeverity.Success);
            }
            catch (InvalidOperationException error)
            {
                feedback.Text = error.Message;
                feedback.Visibility = Visibility.Visible;
            }
        };
        return body;

        void Update()
        {
            create.IsEnabled = partner.SelectedIndex >= 0 && (articles.Count == 0 || article.SelectedIndex >= 0);
            feedback.Visibility = Visibility.Collapsed;
        }
    }


    private static string? DescribeSelection(GuidedSupplyNetwork network, XElement? record)
    {
        var flow = network.Flows.FirstOrDefault(item => item.Kind != FlowKind.Ownership && ReferenceEquals(item.Record, record));
        if (flow is not null)
            return $"{NetworkDiagram.Name(flow.Origin)} → {NetworkDiagram.Name(flow.Destination)}";

        var site = network.Sites.FirstOrDefault(item => ReferenceEquals(item.Record, record));
        if (site is null)
            return null;

        var incoming = network.Flows.Count(item => item.Kind != FlowKind.Ownership && item.Destination == site);
        var outgoing = network.Flows.Count(item => item.Kind != FlowKind.Ownership && item.Origin == site);
        return $"{incoming} flux entrant{(incoming == 1 ? "" : "s")} · {outgoing} flux sortant{(outgoing == 1 ? "" : "s")}";
    }


    private async void AddNetworkSite()
    {
        if (document is null || busy)
            return;
        var kinds = GuidedNetworkEdits.NewSiteKinds;
        var selector = new ComboBox
        {
            Header = UiLanguage.Text("Type de site", "Site type"), ItemsSource = kinds.Select(NetworkDiagram.SiteLabel).ToArray(), SelectedIndex = 0
        };
        var name = UiLanguage.Attach(new TextBox(), TextBox.HeaderProperty, "Nom du site", "Site name");
        var warehouse = new TextBox { Header = "Nom de l’entrepôt de l’usine" };
        var workCenter = new TextBox { Header = "Nom du premier poste de charge" };
        var body = new StackPanel { Spacing = 8, Children = { selector, name, warehouse, workCenter } };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Ajouter un site", Content = body,
            PrimaryButtonText = "Ajouter au schéma", CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Primary
        };
        void Update()
        {
            var plant = selector.SelectedIndex >= 0 && kinds[selector.SelectedIndex] == SiteKind.Plant;
            warehouse.Visibility = workCenter.Visibility = plant ? Visibility.Visible : Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = selector.SelectedIndex >= 0 && !string.IsNullOrWhiteSpace(name.Text)
                && (!plant || !string.IsNullOrWhiteSpace(warehouse.Text) && !string.IsNullOrWhiteSpace(workCenter.Text));
        }
        selector.SelectionChanged += (_, _) => Update();
        name.TextChanged += (_, _) => Update();
        warehouse.TextChanged += (_, _) => Update();
        workCenter.TextChanged += (_, _) => Update();
        Update();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        try
        {
            GuidedNetworkEdits.AddSite(document, kinds[selector.SelectedIndex], name.Text, warehouse.Text, workCenter.Text);
            Changed();
            OpenNetwork();
            SetResult("Site ajouté à la copie. Vérifiez l’instance avant de l’enregistrer.", InfoBarSeverity.Success);
        }
        catch (InvalidOperationException error) { SetResult(error.Message, InfoBarSeverity.Error); }
    }

    private async void AddNetworkFlow(SupplySite origin, SupplySite destination)
    {
        if (document is null || busy || GuidedNetworkEdits.Offer(document.Root, origin, destination) is not FlowOffer offer)
            return;
        var picker = new ComboBox
        {
            Header = "Article en stock à l’entrepôt",
            ItemsSource = offer.Articles.Select(NodeTitle).ToArray(),
            SelectedIndex = offer.Articles.Count == 1 ? 0 : -1
        };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = $"{NetworkDiagram.Name(origin)} → {NetworkDiagram.Name(destination)}",
            TextWrapping = TextWrapping.Wrap
        });
        if (offer.Articles.Count > 0)
            body.Children.Add(picker);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = GuidedSupplyNetwork.FlowLabel(offer.Kind), Content = body,
            PrimaryButtonText = UiLanguage.Text("Créer la liaison", "Create lane"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
            IsPrimaryButtonEnabled = offer.Articles.Count == 0 || picker.SelectedIndex >= 0
        };
        picker.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = picker.SelectedIndex >= 0;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        try
        {
            GuidedNetworkEdits.AddFlow(document, origin, destination, picker.SelectedIndex >= 0 ? offer.Articles[picker.SelectedIndex] : null);
            Changed($"Ajout · {NetworkDiagram.Name(origin)} → {NetworkDiagram.Name(destination)}", anchor: origin.Record);
            OpenNetwork();
            SetResult("Liaison créée dans la copie. Vérifiez l’instance avant de l’enregistrer.", InfoBarSeverity.Success);
        }
        catch (InvalidOperationException error) { SetResult(error.Message, InfoBarSeverity.Error); }
    }

    private void AddCenterRecords(XElement center)
    {
        if (document?.Root.Element("supplyChain") is not XElement chain)
            return;

        var id = GuidedSupplyNetwork.Id(center);
        if (id is not > 0 || GuidedSupplyNetwork.Records(chain, "distributionCenters").Count(record => GuidedSupplyNetwork.Id(record) == id) != 1)
            return;

        AddOwned("demands", "Demandes de ce centre", "Ajouter une demande");
        AddOwned("salesOptions", "Options de vente de ce centre", "Ajouter une vente supplémentaire");
        AddOwned("distributionCenterSourcings", "Approvisionnements de ce centre", "Ajouter un approvisionnement");

        IEnumerable<int?> SuppliedArticles() => GuidedSupplyNetwork.From(document.Root).Flows
            .Where(flow => flow.Kind == FlowKind.DistributionSourcing && ReferenceEquals(flow.Destination.Record, center))
            .Select(flow => GuidedSupplyNetwork.Id(flow.Record, "itemId"));

        void AddOwned(string collection, string label, string action)
        {
            var records = GuidedSupplyNetwork.Records(chain, collection)
                .Where(record => GuidedSupplyNetwork.Id(record, "distributionCenterId") == id)
                .ToArray();
            if (collection == "demands" && selectedSheet == 2 && !diagramOpen)
            {
                AddDemandGrid(chain, records);
                AddCenterArticleAction(center);
                return;
            }
            else if (records.Length > 0)
                AddCollection(label, records, null);

            if (collection == "salesOptions")
            {
                Fields.Children.Add(new TextBlock
                {
                    Text = "Ventes supplémentaires facultatives : renseignez une quantité maximale et un prix unitaire par période, en plus de la demande à satisfaire.",
                    TextWrapping = TextWrapping.Wrap
                });
            }

            var articles = Array.Empty<(int Id, string Name)>();
            ComboBox? articlePicker = null;
            if (collection == "demands")
            {
                var supplied = SuppliedArticles().ToHashSet();
                var assigned = records.Select(record => GuidedSupplyNetwork.Id(record, "itemId")).ToHashSet();
                articles = GuidedSupplyNetwork.Records(chain, "items").GroupBy(item => GuidedSupplyNetwork.Id(item))
                    .Where(group => group.Key is > 0 && group.Count() == 1 && supplied.Contains(group.Key) && !assigned.Contains(group.Key))
                    .Select(group => (Id: group.Key!.Value, Name: ProductName(group.Single())))
                    .OrderBy(article => article.Name).ToArray();
                if (articles.Length == 0)
                {
                    Fields.Children.Add(new TextBlock
                    {
                        Text = supplied.Count == 0
                            ? "Ajoutez d’abord un approvisionnement pour rattacher un article à ce centre."
                            : "Aucun article approvisionné dans ce centre ne reste à ajouter aux demandes.",
                        TextWrapping = TextWrapping.Wrap
                    });
                    return;
                }

                articlePicker = new ComboBox
                {
                    PlaceholderText = "Choisir un article approvisionné",
                    ItemsSource = articles.Select(article => $"{article.Name} · Réf. {article.Id}").ToArray()
                };
            }

            var add = new Button { Content = action, IsEnabled = articlePicker is null };
            if (articlePicker is not null)
                articlePicker.SelectionChanged += (_, _) => add.IsEnabled = articlePicker.SelectedIndex >= 0;
            add.Click += (_, _) =>
            {
                var currentCenterId = GuidedSupplyNetwork.Id(center);
                if (busy || !currentCenterId.HasValue || GuidedSupplyNetwork.Records(chain, "distributionCenters")
                    .Count(candidate => GuidedSupplyNetwork.Id(candidate) == currentCenterId) != 1)
                    return;
                var articleId = articlePicker is { SelectedIndex: >= 0 } ? articles[articlePicker.SelectedIndex].Id : (int?)null;
                if (collection == "demands" && (!articleId.HasValue ||
                    !SuppliedArticles().Contains(articleId) ||
                    GuidedSupplyNetwork.Records(chain, "demands").Any(record =>
                        GuidedSupplyNetwork.Id(record, "distributionCenterId") == currentCenterId &&
                        GuidedSupplyNetwork.Id(record, "itemId") == articleId)))
                    return;

                var container = chain.Element(collection);
                if (container is null)
                {
                    var parentMember = document.Members(chain).FirstOrDefault(member => !member.IsAttribute && member.Name == XName.Get(collection));
                    if (parentMember is null)
                        return;
                    container = document.AddChild(chain, parentMember);
                }

                var declaration = document.Members(container).FirstOrDefault(member => !member.IsAttribute && member.IsRepeated);
                if (declaration is null)
                    return;
                var record = document.AddChild(container, declaration);
                record.SetAttributeValue("distributionCenterId", currentCenterId.Value);
                if (articleId.HasValue)
                    record.SetAttributeValue("itemId", articleId.Value);
                if (collection == "demands" && GuidedSupplyNetwork.Id(chain, "planningHorizon") is int periods && periods is > 0 and <= 10_000)
                {
                    for (var period = 0; period < periods; period++)
                        record.Add(new XElement("quantities", 0));
                }
                Changed(collection == "demands" ? "Ajout d’une demande" : "Modification des données");
                Open(collection == "demands" ? center : record);
            };
            if (articlePicker is null)
                Fields.Children.Add(add);
            else
                Fields.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { articlePicker, add } });
        }
    }

    private static bool IsCenterCollection(XName name) =>
        name == "demands" || name == "salesOptions" || name == "distributionCenterSourcings";

    private void RenderOverview()
    {
        SetDiagramMode(false);
        FitWorkbookContent(true);
        UpdateHistoryButtons();
        if (document is null)
            return;

        current = null;
        fields.Clear();
        Fields.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        BackButton.IsEnabled = false;
        UiCaptions.Attach(Location, TextBlock.TextProperty, "Carte du modèle");

        var root = document.Root;
        var chain = root.Element("supplyChain");
        var name = (string?)root.Attribute("name");
        var horizon = (string?)chain?.Attribute("planningHorizon");
        Fields.Children.Add(PlanningBanner(Symbol.Map, string.IsNullOrWhiteSpace(name) ? "Instance LotSizing" : name, "",
            localizedSubtitle: () => string.IsNullOrWhiteSpace(horizon)
                ? UiLanguage.Text("Horizon à renseigner", "Planning horizon required")
                : UiLanguage.Format("{0} périodes · {1} articles · {2} usines", "{0} periods · {1} items · {2} plants", horizon, Count("items"), Count("plants"))));

        var network = OverviewAction("Ouvrir le schéma logistique", Symbol.MapPin, OpenNetwork);
        network.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        var properties = OverviewAction("Propriétés de l’instance", Symbol.Document, () => Open(root));
        var settings = new List<FrameworkElement> { network, properties };
        if (chain is not null)
            settings.Add(OverviewAction("Horizon et paramètres", Symbol.Calendar, () => Open(chain)));
        Fields.Children.Add(PlanningColumns(settings.ToArray()));

        var entries = new (int Sheet, string Title, Symbol Icon, string Detail, string DetailEn, Func<string>? State)[]
        {
            (1, "Articles", Symbol.List, "Parcourir le catalogue et les nomenclatures.", "Browse the catalogue and bills of materials.", () => UiLanguage.Format("{0} articles", "{0} items", Count("items"))),
            (2, "Distribution", Symbol.Calendar, "Saisir et contrôler les demandes par dépôt.", "Enter and check demand by distribution centre.", () => UiLanguage.Format("{0} centres", "{0} centres", Count("distributionCenters"))),
            (3, "Sites et ressources", Symbol.MapPin, "Gérer les usines, les postes de charge et les stocks.", "Manage plants, work centres and inventories.", () => UiLanguage.Format("{0} usines · {1} stocks", "{0} plants · {1} inventories", Count("plants"), Count("inventories"))),
            (4, "Transport", Symbol.World, "Configurer les liaisons, les moyens et les affectations.", "Manage lanes, transport resources and assignments.", () => UiLanguage.Format("{0} liaisons", "{0} lanes", Count("transportLanes"))),
            (5, "Achats", Symbol.Shop, "Gérer les fournisseurs et les livraisons.", "Manage suppliers and deliveries.", () => UiLanguage.Format("{0} fournisseurs", "{0} suppliers", Count("suppliers"))),
            (6, "Objectifs et analyses", Symbol.Setting, "Configurer la politique, le budget et la trésorerie.", "Configure the policy, budget and cash flow.", null)
        };
        var authorSummary = (string?)root.Attribute("createdBy");
        var authors = PlanningCard("Auteurs", "Gérer les auteurs et la publication source.",
            string.IsNullOrWhiteSpace(authorSummary) ? "À renseigner" : authorSummary, Symbol.Contact,
            "Manage authors and the source publication.", string.IsNullOrWhiteSpace(authorSummary) ? "To be completed" : authorSummary);
        UiLanguage.Attach(authors, AutomationProperties.NameProperty, "Auteurs et publication source", "Authors and source publication");
        authors.Click += (_, _) => { if (!busy) Open(root); };
        var notation = PlanningCard("Notation", "Lire la classification scientifique de cette instance.", "", Symbol.Tag,
            descriptionEn: "Read the scientific classification of this instance.");
        UiLanguage.Attach(notation, AutomationProperties.NameProperty, "Ouvrir la notation de l’instance", "Open instance notation");
        notation.Click += (_, _) =>
        {
            if (busy)
                return;
            jumpToInstanceNotation = true;
            try { Open(root); }
            finally { jumpToInstanceNotation = false; }
        };
        Fields.Children.Add(PlanningColumns(entries.Select(entry =>
        {
            var card = PlanningCard(entry.Title, entry.Detail, "", entry.Icon, entry.DetailEn, localizedState: entry.State);
            UiCaptions.Attach(card, AutomationProperties.NameProperty, entry.Title);
            card.Click += (_, _) => OpenSheet(entry.Sheet);
            return (FrameworkElement)card;
        }).Concat([authors, notation]).ToArray()));
        FieldsScroll.ChangeView(0, 0, null, true);

        int Count(string collection) => chain?.Element(collection)?.Elements().Count() ?? 0;

        Button OverviewAction(string label, Symbol icon, Action action)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new SymbolIcon(icon), UiCaptions.Attach(new TextBlock(), TextBlock.TextProperty, label) } };
            var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Left };
            UiCaptions.Attach(button, AutomationProperties.NameProperty, label);
            button.Click += (_, _) => { if (!busy) action(); };
            return button;
        }
    }

    private void RefreshLinks()
    {
        RecordLinks.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        if (document is null || current is null)
            return;

        var links = GuidedModelLinks.From(document.Root, current);
        if (links.Count == 0)
            return;

        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(UiLanguage.Attach(new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, TextBlock.TextProperty, "Objets liés", "Related records"));
        var buttons = new StackPanel { Orientation = diagramOpen || selectedSheet is 5 or 6 ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var link in links)
        {
            var item = new Button
            {
                Margin = new Thickness(0, 0, 8, 5),
                IsEnabled = link.Destination is not null
            };
            UiLanguage.AttachDynamic(item, ContentControl.ContentProperty, () => link.Destination is XElement target
                    ? $"{UiCaptions.Get(link.Label)} · {(string?)target.Attribute("name") ?? link.Identifier}  →"
                    : $"{UiCaptions.Get(link.Label)} · {link.Identifier} ({UiLanguage.Text("à vérifier", "check required")})");
            item.Click += (_, _) =>
            {
                if (link.Destination is not XElement target || busy)
                    return;
                if (!diagramOpen)
                    SelectSheetFor(target);
                Open(target);
            };
            buttons.Children.Add(item);
        }
        content.Children.Add(buttons);
        RecordLinks.Children.Add(new Border
        {
            Child = content, Padding = new Thickness(12), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"]
        });
        RecordLinks.Visibility = Visibility.Visible;
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush Brush(byte red, byte green, byte blue) =>
        new(Windows.UI.Color.FromArgb(255, red, green, blue));

    private void SelectSheetFor(XElement node)
    {
        var chain = document?.Root.Element("supplyChain");
        var section = node.AncestorsAndSelf().FirstOrDefault(item => item.Parent is not null && item.Parent == chain);
        if (section is null)
        {
            SetSheet(node == document?.Root ? 0 : Workbook.Length - 1);
            return;
        }
        var index = IsCenterCollection(section.Name) ? 2 : Array.FindIndex(Workbook, sheet => sheet.Sections.Contains(section.Name.LocalName));
        SetSheet(index >= 0 ? index : Workbook.Length - 1);
    }

    private static XElement? PlantOwner(XElement? element) =>
        element?.AncestorsAndSelf().FirstOrDefault(node => node.Name == "plant" && node.Parent?.Name == "plants");

    private void Open(XElement element) => Open(element, true);

    private void Open(XElement element, bool useSiteSheet)
    {
        if (!ReferenceEquals(PlantOwner(current), PlantOwner(element)))
        {
            plantCapacityViews.Clear();
            plantDiagramResource = null;
            plantDiagramExpanded = false;
        }
        var isStockDetail = element.Name == "inventory" ||
            element is { Name.LocalName: "unitUsageCost", Parent.Name.LocalName: "inventory" };
        stockDetailReturn = isStockDetail && current is { } previous && WarehouseSiteKind(previous) is not null ? previous : null;
        current = element;
        UpdateHistoryButtons();
        Render(usePlantSheet: useSiteSheet);
        HelpContextChanged?.Invoke(this, EventArgs.Empty);
        FieldsScroll.ChangeView(0, 0, null, true);
    }

    private ScrollViewer? plantInspectorScroll;

    private void Render(bool usePlantSheet = true, XElement? restoredWorkCenter = null)
    {
        if (document is null || current is not XElement element)
            return;

        FitWorkbookContent(!diagramOpen && usePlantSheet && (element.Name.LocalName is
            "periodicOperatingExpenditureBudget" or "cashFlowPolicy" or "objectivePolicy" or "executionCriteria" or
            "suppliers" or "supplier" or "supplierDeliveries" or "supplierDelivery"));
        warehouseStockSheetOpen = false;
        replayStockDraft = null;
        fields.Clear();
        Fields.Children.Clear();
        BackButton.IsEnabled = true;
        var heading = diagramOpen ? InspectorTitle : Location;
        heading.ContextFlyout = !diagramOpen && element.Name == "distributionCenter" && document.Root.Element("supplyChain") is XElement distributionChain
            ? CreateSheetContextMenu(NodeTitle(element), ("Contrôle multi-dépôts", Symbol.View, () => ShowDemandControl(distributionChain)))
            : CreateSheetContextMenu(NodeTitle(element));
        if (diagramOpen)
        {
            InspectorTitle.Text = NodeTitle(element);
            var network = GuidedSupplyNetwork.From(document.Root);
            var site = network.Sites.FirstOrDefault(item => ReferenceEquals(item.Record, element));
            var flow = network.Flows.FirstOrDefault(item => item.Kind != FlowKind.Ownership && ReferenceEquals(item.Record, element));
            XElement? transport = null;
            if (element.Name == "transportAssignment" && document.Root.Element("supplyChain") is { } chain &&
                GuidedSupplyNetwork.Id(element, "transportResourceId") is int resourceId)
            {
                transport = GuidedSupplyNetwork.Records(chain, "transportResources")
                    .FirstOrDefault(resource => GuidedSupplyNetwork.Id(resource) == resourceId);
                if (transport is not null)
                    InspectorTitle.Text = $"Affectation · {SiteName(transport)}";
            }
            InspectorIcon.Content = transport is not null ? TransportVisual.Icon(transport, 22) : site is not null
                ? new Viewbox { Width = 28, Height = 28, Child = site.Kind == SiteKind.Supplier ? SupplierIcon(site.Record) : NetworkDiagram.Illustration(site.Kind) }
                : flow is not null ? NetworkDiagram.FlowIcon(flow, 22) : null;
            InspectorEditIcon.Visibility = InspectorIcon.Content is null ? Visibility.Visible : Visibility.Collapsed;
            InspectorHint.Text = diagramCaption ?? "Modifiez les données de la sélection.";
            if (flowReturnSite is { Parent: not null } returnSite)
            {
                var back = new Button { Content = $"← Retour à {(string?)returnSite.Attribute("name") ?? NodeTitle(returnSite)}" };
                back.Click += (_, _) =>
                {
                    if (busy)
                        return;
                    selectOnDiagram?.Invoke(returnSite);
                    OpenDiagramRecord(returnSite);
                };
                Fields.Children.Add(back);
            }
            if (diagramSelection is { Parent: not null } selected && !ReferenceEquals(element, selected))
                AddRecordLink("Revenir à la sélection du schéma", selected);
        }
        else
        {
            UiLanguage.AttachDynamic(Location, TextBlock.TextProperty, () => element == document.Root
                ? UiLanguage.Text("Informations générales", "General information")
                : string.Join("  /  ", element.AncestorsAndSelf().Reverse().Skip(1).Select(NodeTitle)));
        }
        plantSheetOpen = usePlantSheet && !diagramOpen && element.Name == "plant" && element.Parent?.Name == "plants";
        UpdateHistoryButtons();
        if (plantSheetOpen)
        {
            RenderPlantSheet(element, restoredWorkCenter);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }
        if (usePlantSheet && !diagramOpen && WarehouseSiteKind(element) is SiteKind warehouseKind)
        {
            RenderWarehouseStockSheet(element, warehouseKind);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }
        if (!diagramOpen && selectedSheet == 3 &&
            PlantOwner(element) is XElement ownerPlant)
            AddRecordLink("Retour à la fiche usine", ownerPlant);

        if (usePlantSheet && element.Name == "transportLane" && document.Root.Element("supplyChain") is XElement transportChain &&
            GuidedSupplyNetwork.Id(element) is > 0 &&
            GuidedSupplyNetwork.Records(transportChain, "transportLanes").Count(lane => GuidedSupplyNetwork.Id(lane) == GuidedSupplyNetwork.Id(element)) == 1)
        {
            Fields.Children.Add(CreateTransportInspector(transportChain, element));
            PresentFieldIssues();
            RefreshLinks();
            return;
        }

        if (usePlantSheet && !diagramOpen && (element.Name.LocalName is "periodicOperatingExpenditureBudget" or "cashFlowPolicy") &&
            element.Parent is XElement financeChain && GuidedSupplyNetwork.Id(financeChain, "planningHorizon") is int financeHorizon &&
            financeHorizon is > 0 and <= 10_000)
        {
            RenderFinanceSheet(document, element, financeHorizon);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }
        if (usePlantSheet && !diagramOpen && element.Name == "executionCriteria" && element.Parent?.Name == "objectivePolicy")
        {
            RenderObjectiveExecution(element);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }

        if (usePlantSheet && !diagramOpen && element.Name == "objectivePolicy")
        {
            RenderObjectivePolicy(element);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }

        if (usePlantSheet && !diagramOpen && element.Name == "supplierDeliveries")
        {
            RenderPurchasingDeliveries(element);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }
        if (usePlantSheet && element.Name == "suppliers")
        {
            RenderSuppliers(element);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }
        if (usePlantSheet && element.Name == "supplier" && element.Parent is { Name.LocalName: "suppliers" } suppliers)
        {
            RenderSupplier(element, suppliers);
            PresentFieldIssues();
            RefreshLinks();
            return;
        }

        var declarations = document.Members(element)
            .Where(member => element.Name != "supplyChain" || !IsCenterCollection(member.Name))
            .Where(member => element.Name != "demands" || member.Name != "demand")
            .Where(member => element.Name != "demand" || !member.IsAttribute ||
                (member.Name != "itemId" && member.Name != "distributionCenterId")).ToArray();
        var propertiesPage = !diagramOpen && element == document.Root;
        var horizonPage = !diagramOpen && element.Name == "supplyChain";
        if (!diagramOpen && document.Root.Element("supplyChain") is { } creationChain)
            AddCreationSettingLink(element, creationChain);
        if (propertiesPage || horizonPage)
            FitWorkbookContent(true);

        var attributes = declarations.Where(member => member.IsAttribute).ToDictionary(member => member.Name);
        foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            if (propertiesPage && attribute.Name == "createdBy" ||
                horizonPage && attribute.Name == "transportFormatVersion")
                continue;
            if ((WarehouseReference(element) && attribute.Name == "kind") ||
                (element.Attribute("workCenterId") is not null && attribute.Name == "plantId"))
                continue;
            if (element.Name == "demand" && (attribute.Name == "itemId" || attribute.Name == "distributionCenterId"))
            {
                Fields.Children.Add(new TextBlock { Text = $"{Label(attribute.Name)} · {attribute.Value}" });
                continue;
            }

            if (attribute.Name == "planningHorizon" && element.Name == "supplyChain")
            {
                if (!horizonPage)
                    Fields.Children.Add(RenderPlanningHorizon(attribute));
                continue;
            }

            if (element.Name == "componentRequirement" &&
                (attribute.Name == "parentItemId" || attribute.Name == "componentItemId") &&
                document.Root.Element("supplyChain") is XElement bomChain)
            {
                var chooseParent = attribute.Name == "parentItemId";
                var other = GuidedSupplyNetwork.Id(element, chooseParent ? "componentItemId" : "parentItemId");
                var articles = GuidedNetworkEdits.BillOfMaterialsChoices(bomChain, other, chooseParent, element)
                    .OrderBy(ProductName, StringComparer.CurrentCultureIgnoreCase).ToArray();
                var label = chooseParent ? "Article parent" : "Composant";
                var names = articles.ToLookup(ProductName, StringComparer.CurrentCultureIgnoreCase);
                var choices = new ComboBox
                {
                    Header = label, PlaceholderText = articles.Length == 0 ? "Aucun article autorisé" : "Choisir un article",
                    MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch
                };
                foreach (var article in articles)
                {
                    var name = ProductName(article);
                    if (names[name].Skip(1).Any())
                        name = $"{name} · Réf. {GuidedSupplyNetwork.Id(article)}";
                    var item = new ComboBoxItem
                    {
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal, Spacing = 8,
                            Children = { BomIllustration(article, 20), new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } }
                        }
                    };
                    AutomationProperties.SetName(item, name);
                    choices.Items.Add(item);
                }
                choices.SelectedIndex = Array.FindIndex(articles, article => GuidedSupplyNetwork.Id(article) ==
                    GuidedSupplyNetwork.Id(element, attribute.Name.LocalName));
                AutomationProperties.SetName(choices, label);
                var error = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed,
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
                };
                Fields.Children.Add(new StackPanel { Spacing = 3, Children = { choices, error } });
                fields.Add((choices, error, attribute));
                choices.SelectionChanged += (_, _) =>
                {
                    if (busy || current != element || choices.SelectedIndex < 0)
                        return;
                    var chosen = articles[choices.SelectedIndex];
                    if (!GuidedNetworkEdits.BillOfMaterialsChoices(bomChain,
                        GuidedSupplyNetwork.Id(element, chooseParent ? "componentItemId" : "parentItemId"), chooseParent, element).Contains(chosen))
                        return;
                    var chosenId = GuidedSupplyNetwork.Id(chosen)!.Value;
                    if (GuidedSupplyNetwork.Id(element, attribute.Name.LocalName) == chosenId)
                        return;
                    element.SetAttributeValue(attribute.Name, chosenId);
                    Changed($"Modification · {label}");
                    Render(usePlantSheet);
                };
                continue;
            }

            if (element.Name == "transportAssignment" &&
                (attribute.Name == "laneId" || attribute.Name == "transportResourceId") &&
                document.Root.Element("supplyChain") is XElement assignmentChain)
            {
                var isLane = attribute.Name == "laneId";
                var collection = isLane ? "transportLanes" : "transportResources";
                var id = GuidedSupplyNetwork.Id(element, attribute.Name.LocalName);
                var record = id is > 0 ? GuidedSupplyNetwork.Records(assignmentChain, collection)
                    .Where(candidate => GuidedSupplyNetwork.Id(candidate) == id).Take(2).ToArray() : [];
                var label = isLane ? "Liaison" : "Moyen de transport";
                var otherName = isLane ? "transportResourceId" : "laneId";
                var duplicate = GuidedSupplyNetwork.Records(assignmentChain, "transportAssignments").Any(candidate =>
                    candidate != element &&
                    GuidedSupplyNetwork.Id(candidate, attribute.Name) == id &&
                    GuidedSupplyNetwork.Id(candidate, otherName) == GuidedSupplyNetwork.Id(element, otherName));
                if (!diagramOpen && (record.Length != 1 || duplicate))
                    AddInput(label, attribute.Value, value => attribute.Value = value, attribute, null, showHeader: true, englishLabel: "Transport lead time (periods)");
                else if (record.Length == 1 && !diagramOpen)
                    AddRecordLink($"{label} · {SiteName(record[0])}", record[0]);
                else if (record.Length != 1)
                    Fields.Children.Add(NotationText("Référence de transport introuvable ou ambiguë.", "The transport reference is missing or ambiguous."));
                continue;
            }

            if (element.Name == "transportAssignment" && attribute.Name == "leadTime")
            {
                AddInput("Délai de transport (périodes)", attribute.Value, value => attribute.Value = value,
                    attribute, null, showHeader: true, englishLabel: "Transport lead time (periods)");
                continue;
            }

            AddInput(Label(attribute.Name), attribute.Value, value => attribute.Value = value,
                attribute, attributes.GetValueOrDefault(attribute.Name)?.Options, attribute.Remove, labelName: attribute.Name);
        }

        var children = declarations.Where(member => !member.IsAttribute).GroupBy(member => member.Name)
            .ToDictionary(group => group.Key, group => group.First());
        if (element.Parent is not null && attributes.Count == 0 && children.Count == 0 && !element.HasElements)
        {
            AddInput(Label(element.Name), element.Value, value => element.Value = value, element,
                document.Members(element.Parent).FirstOrDefault(member => member.Name == element.Name)?.Options);
        }

        var identityFields = propertiesPage || horizonPage ? TakeMetadataFields().ToList() : [];
        var provenanceFields = new List<UIElement>();
        foreach (var group in element.Elements().Where(child => element.Name != "supplyChain" || !IsCenterCollection(child.Name)).GroupBy(child => child.Name))
        {
            var records = group.ToArray();
            var declaration = children.GetValueOrDefault(group.Key);
            if (records is [var referenced] && declaration?.IsRepeated != true &&
                (WarehouseReference(referenced) ? referenced.Attribute("id") : referenced.Attribute("workCenterId")) is { } referenceKey)
            {
                AddInput(Label(group.Key), referenceKey.Value, value => referenceKey.Value = value, referenceKey, null);
                continue;
            }
            if (records.Length > 1 || records.Any(RequiresNavigation) || declaration?.IsRecord == true)
            {
                if (records.Length == 1 && declaration?.IsRepeated != true)
                    AddRecordLink(NodeTitle(records[0]), records[0], localizeRecordTitle: true);
                else
                    AddCollection(Label(group.Key), records, declaration?.Options);
                continue;
            }

            var field = records[0];
            AddInput(Label(field.Name), field.Value, value => field.Value = value, field, declaration?.Options, field.Remove, labelName: field.Name);
            if (propertiesPage)
            {
                var destination = field.Name.LocalName is "sourceInformation" or "description" ? provenanceFields : identityFields;
                destination.Add(Fields.Children[^1]);
                Fields.Children.RemoveAt(Fields.Children.Count - 1);
            }
        }

        if (element.Name == "distributionCenter")
            AddCenterRecords(element);


        if (diagramOpen && ReferenceEquals(diagramSelection, element))
        {
            var network = GuidedSupplyNetwork.From(document.Root);
            if (network.Sites.FirstOrDefault(site => ReferenceEquals(site.Record, element)) is SupplySite site)
                AddSiteFlows(network, site, document.Root.Element("supplyChain"));
        }

        if (propertiesPage || horizonPage)
        {
            var linkedFields = TakeMetadataFields();
            UiCaptions.Attach(Location, TextBlock.TextProperty, propertiesPage ? "Propriétés de l’instance" : "Horizon et paramètres");
            if (propertiesPage)
            {
                Fields.Children.Add(PlanningBanner(Symbol.Document, (string?)element.Attribute("name") ?? "Instance LotSizing",
                    (string?)element.Attribute("instanceId") ?? ""));
                var credits = new StackPanel { Spacing = 8, Children = { InstanceAuthorsCard(element) } };
                if (provenanceFields.Count > 0)
                    credits.Children.Add(MetadataCard("Provenance des données", Symbol.World, provenanceFields.ToArray(), "Data provenance"));
                Fields.Children.Add(PlanningColumns(MetadataCard("Identité", Symbol.Document, identityFields.ToArray(), "Identity"), credits));
                Fields.Children.Add(InstanceNotationCard(document, jumpToInstanceNotation));
            }
            else
            {
                var periods = (string?)element.Attribute("planningHorizon");
                var banner = BilingualBanner(Symbol.Calendar, "Horizon à renseigner", "Set the planning horizon",
                    "Horizon de planification", "Planning horizon");
                if (periods is not null)
                {
                    var horizonHeading = (StackPanel)((StackPanel)banner.Child).Children[0];
                    UiLanguage.AttachDynamic(horizonHeading.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty,
                        () => UiLanguage.Format("{0} périodes", "{0} periods", periods));
                }
                Fields.Children.Add(banner);
                if (element.Attribute("planningHorizon") is { } horizon)
                    Fields.Children.Add(RenderPlanningHorizon(horizon));
                if (identityFields.Count > 0)
                    Fields.Children.Add(MetadataCard("Paramètres du modèle", Symbol.Setting, identityFields.ToArray()));
            }
            if (linkedFields.Length > 0)
                Fields.Children.Add(MetadataLinks(linkedFields, horizonPage));
            if (horizonPage)
                Fields.Children.Add(TransportFormatDetails((string?)element.Attribute("transportFormatVersion") ?? ""));
        }

        var additions = declarations.Where(member => !propertiesPage || member.Name != "createdBy")
            .Where(member => !horizonPage || member.Name != "transportFormatVersion").Where(member => member.IsAttribute
            ? element.Attribute(member.Name) is null
            : member.IsRepeated || element.Element(member.Name) is null).DistinctBy(member => (member.Name, member.IsAttribute)).ToArray();
        AddMemberMenu("Ajouter un champ", additions.Where(member => !member.IsRecord).ToArray());
        AddMemberMenu("Ajouter un enregistrement", additions.Where(member => member.IsRecord).ToArray());

        void AddMemberMenu(string title, GuidedMember[] members)
        {
            if (members.Length == 0)
                return;
            if (element.Name == "supplierDeliveries" && members.Any(member => member.Name == "supplierDelivery"))
            {
                var addDelivery = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Déclarer une livraison fournisseur", "Declare a supplier delivery");
                addDelivery.Click += async (_, _) => await CreateSupplierDelivery(element);
                Fields.Children.Add(addDelivery);
                return;
            }

            var menu = new MenuFlyout();
            foreach (var member in members)
            {
                var item = new MenuFlyoutItem { Text = Label(member.Name) };
                item.Click += (_, _) =>
                {
                    if (busy || !ReferenceEquals(current, element))
                        return;

                    XObject target;
                    if (member.IsAttribute)
                    {
                        element.SetAttributeValue(member.Name, member.DefaultValue);
                        target = element.Attribute(member.Name)!;
                    }
                    else
                        target = document.AddChild(element, member);

                    Changed();
                    if (member.IsRecord && target is XElement record)
                        Open(record);
                    else
                    {
                        Render(usePlantSheet);
                        var input = fields.FirstOrDefault(field => ReferenceEquals(field.Target, target)).Input;
                        input?.Focus(FocusState.Programmatic);
                        input?.StartBringIntoView();
                    }
                };
                menu.Items.Add(item);
            }

            var add = new Button
            {
                Flyout = menu,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7,
                    Children = { new SymbolIcon(Symbol.Add), new TextBlock { Text = title } }
                }
            };
            AutomationProperties.SetName(add, title);
            Fields.Children.Add(add);
        }


        if (element.Parent is not null)
        {
            var assignmentLane = diagramOpen && element.Name == "transportAssignment" &&
                element.Parent == document.Root.Element("supplyChain")?.Element("transportAssignments") &&
                diagramSelection is { Name.LocalName: "transportLane" } lane &&
                lane.Parent == document.Root.Element("supplyChain")?.Element("transportLanes") &&
                GuidedSupplyNetwork.Id(lane) is int laneId && laneId == GuidedSupplyNetwork.Id(element, "laneId") ? lane : null;
            var assignmentTitle = assignmentLane is null ? null : InspectorTitle.Text;
            var remove = UiLanguage.Attach(new Button(), ContentControl.ContentProperty,
                assignmentLane is null ? "Retirer cet élément de la copie" : "Retirer l’affectation",
                assignmentLane is null ? "Remove this record from the copy" : "Remove assignment");
            remove.Click += async (_, _) =>
            {
                if (busy || element.Parent is not XElement parent)
                    return;
                var instance = document;
                var chain = instance.Root.Element("supplyChain");
                (string? Problem, XElement[] Dependents) Plan() =>
                    element.Name == "item" && parent == chain?.Element("items")
                        ? GuidedNetworkEdits.PlanArticleRemoval(instance.Root, element)
                        : element.Name == "workCenter" && parent.Name == "workCenters" && parent.Parent is { } plant
                            ? GuidedNetworkEdits.PlanWorkCenterRemoval(instance.Root, plant, element)
                            : (null, []);

                var plan = Plan();
                var scope = plan.Dependents.Length == 0 ? "" : element.Name == "item"
                    ? $" Déclarations de fabrication retirées : {plan.Dependents.Length}."
                    : $" Affectations et fiches de production retirées : {plan.Dependents.Length}.";
                var confirm = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = assignmentLane is null ? UiLanguage.Text("Retirer cet élément ?", "Remove this record?") : UiLanguage.Text("Retirer cette affectation ?", "Remove this assignment?"),
                    Content = CapacityText(plan.Problem ?? (assignmentLane is null
                        ? NodeTitle(element) + "." + scope
                        : $"{assignmentTitle}\n{diagramCaption}\nLe moyen et les autres affectations sont conservés.")),
                    PrimaryButtonText = plan.Problem is null ? "Retirer" : "",
                    CloseButtonText = plan.Problem is null ? "Annuler" : "Fermer",
                    DefaultButton = ContentDialogButton.Close
                };
                if (await confirm.ShowAsync() != ContentDialogResult.Primary || busy || document != instance || element.Parent != parent ||
                    (assignmentLane is not null && assignmentLane.Document != instance.Root.Document))
                    return;
                var updated = Plan();
                if (updated.Problem is not null || !updated.Dependents.SequenceEqual(plan.Dependents))
                    return;
                var demandCenterId = element.Name == "demand" ? GuidedSupplyNetwork.Id(element, "distributionCenterId") : null;
                var demandCenter = demandCenterId is > 0 && document.Root.Element("supplyChain") is XElement demandChain
                    ? GuidedSupplyNetwork.Records(demandChain, "distributionCenters").Where(center => GuidedSupplyNetwork.Id(center) == demandCenterId).Take(2).ToArray()
                    : [];
                foreach (var dependent in plan.Dependents)
                    dependent.Remove();
                if (element.Name == "workCenter")
                    capacityPlan = null;
                element.Remove();
                if (assignmentLane is not null)
                {
                    Changed($"Retrait · {assignmentTitle}", anchor: assignmentLane);
                    RenderDiagram();
                    Open(assignmentLane);
                    return;
                }
                Changed();
                Open(demandCenter.Length == 1 ? demandCenter[0] : parent);
            };
            Fields.Children.Add(remove);
        }

        PresentFieldIssues();
        RefreshLinks();
    }

    private static bool RequiresNavigation(XElement element) =>
        element.HasElements || element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration);

    private void AddCollection(string label, XElement[] records, IReadOnlyList<string>? scalarOptions)
    {
        if (records.Length > 0 && records.All(record => record.Name == "inventory") &&
            document?.Root.Element("supplyChain") is XElement stockChain)
        {
            AddStockTable(stockChain, records);
            return;
        }

        const int pageSize = 20;
        var columns = records.SelectMany(record => record.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            .Select(attribute => attribute.Name).Distinct().Take(6).ToArray();
        var scalar = columns.Length == 0 && records.All(record => !RequiresNavigation(record));
        var table = new StackPanel { Spacing = 5 };
        var rows = new StackPanel { Spacing = 3 };
        var search = new TextBox { PlaceholderText = "Rechercher dans ce tableau", MaxWidth = 330, HorizontalAlignment = HorizontalAlignment.Left };
        var previous = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Précédent", "Previous");
        var following = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Suivant", "Next");
        var pageLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        navigation.Children.Add(previous);
        navigation.Children.Add(pageLabel);
        navigation.Children.Add(following);
        table.Children.Add(new TextBlock { Text = $"{label} · {records.Length} ligne(s)", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        if (records.Length > pageSize)
            table.Children.Add(search);
        table.Children.Add(rows);
        if (records.Length > pageSize)
            table.Children.Add(navigation);
        Fields.Children.Add(table);
        var page = 0;

        void Draw()
        {
            // Rows are bounded per page to keep the WinUI visual tree small.
            fields.RemoveAll(field => rows.Children.Any(row => IsWithin(field.Input, row)));
            rows.Children.Clear();
            var found = records.Where(record => search.Text.Length == 0 ||
                NodeTitle(record).Contains(search.Text, StringComparison.CurrentCultureIgnoreCase) ||
                record.Attributes().Any(attribute => attribute.Value.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)) ||
                (!record.HasElements && record.Value.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)))
                .ToArray();
            var visibleColumns = scalar ? 1 : columns.Length;
            var header = MakeTableRow(visibleColumns, true);
            var periodTable = scalar && label == "Quantités";
            Put(header, 0, new TextBlock { Text = periodTable ? "Période" : "Ligne" });
            if (scalar)
                Put(header, 1, new TextBlock { Text = periodTable ? "Quantité" : "Valeur" });
            for (var column = 0; column < columns.Length; column++)
                Put(header, column + 1, new TextBlock { Text = Label(columns[column]), TextWrapping = TextWrapping.Wrap });
            rows.Children.Add(header);
            foreach (var record in found.Skip(page * pageSize).Take(pageSize))
            {
                var grid = MakeTableRow(visibleColumns, false);
                var number = Array.IndexOf(records, record) + 1;
                var detail = new Button { Content = number.ToString() };
                AutomationProperties.SetName(detail, $"Ouvrir la ligne {number}");
                detail.Click += (_, _) => Open(record);
                detail.ContextFlyout = CreateSheetContextMenu(NodeTitle(record), ("Ouvrir la ligne", Symbol.OpenFile, () => Open(record)));
                Put(grid, 0, detail);
                if (scalar)
                    AddCell(grid, 1, $"Valeur · Ligne {number}", record.Value, value => record.Value = value, record, scalarOptions);
                for (var column = 0; column < columns.Length; column++)
                {
                    if (record.Attribute(columns[column]) is not XAttribute attribute)
                        continue;
                    if (record.Name == "componentRequirement" &&
                        (attribute.Name == "parentItemId" || attribute.Name == "componentItemId"))
                    {
                        var linked = document?.Root.Element("supplyChain") is { } bom
                            ? GuidedSupplyNetwork.Records(bom, "items")
                                .Where(item => GuidedSupplyNetwork.Id(item) == GuidedSupplyNetwork.Id(record, attribute.Name))
                                .Take(2).ToArray() : [];
                        var openLink = new Button { Content = linked.Length == 1 ? ProductName(linked[0]) : "Article à corriger" };
                        openLink.Click += (_, _) => Open(record);
                        Put(grid, column + 1, openLink);
                        continue;
                    }
                    if (record.Name == "demand" && (attribute.Name == "itemId" || attribute.Name == "distributionCenterId"))
                        Put(grid, column + 1, new TextBlock { Text = attribute.Value, VerticalAlignment = VerticalAlignment.Center });
                    else
                        AddCell(grid, column + 1, $"{Label(attribute.Name)} · Ligne {number}", attribute.Value,
                            value => attribute.Value = value, attribute,
                            document?.Members(record).FirstOrDefault(member => member.IsAttribute && member.Name == attribute.Name)?.Options);
                }
                rows.Children.Add(grid);
            }
            if (found.Length == 0)
                rows.Children.Add(new TextBlock { Text = "Aucune ligne ne correspond à la recherche." });
            previous.IsEnabled = page > 0;
            following.IsEnabled = (page + 1) * pageSize < found.Length;
            pageLabel.Text = found.Length == 0 ? "0 résultat" : $"{page + 1} / {(found.Length + pageSize - 1) / pageSize}";
            PresentFieldIssues();
        }

        search.TextChanged += (_, _) => { page = 0; Draw(); };
        previous.Click += (_, _) => { page--; Draw(); };
        following.Click += (_, _) => { page++; Draw(); };
        Draw();
    }

    private void AddCell(Grid row, int column, string label, string value, Action<string> change, XObject target, IReadOnlyList<string>? options)
    {
        var host = new StackPanel();
        AddInput(label, value, change, target, options, host: host);
        Put(row, column, host);
    }

    private static Grid MakeTableRow(int columns, bool header)
    {
        var row = TableAppearance.Row(header, spacing: 8, horizontalInset: 6);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        for (var i = 0; i < columns; i++)
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(125) });
        return row;
    }

    private static void Put(Grid grid, int column, FrameworkElement element)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static bool IsWithin(DependencyObject child, DependencyObject ancestor)
    {
        for (var current = child; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            if (current == ancestor)
                return true;
        }
        return false;
    }
    private void AddRecordLink(string label, XElement record, bool localizeRecordTitle = false)
    {
        var metadataLink = current?.Name.LocalName is "lotSizingInstance" or "supplyChain";
        var icon = !metadataLink ? Symbol.Forward : record.Name.LocalName switch
        {
            "items" or "componentRequirements" => Symbol.List,
            "plants" or "standaloneWarehouses" or "distributionCenters" => Symbol.MapPin,
            "suppliers" or "supplierDeliveries" => Symbol.Shop,
            "transportResources" or "transportLanes" or "transportAssignments" => Symbol.World,
            "inventories" => Symbol.Folder,
            "closedLoopReturnStreams" => Symbol.Back,
            "supplyChain" => Symbol.Map,
            _ => Symbol.Setting
        };
        var button = new Button
        {
            Tag = metadataLink ? record.Name.LocalName : localizeRecordTitle ? record : null,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = metadataLink ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new SymbolIcon(icon) { Foreground = Brush(39, 105, 163) },
                    new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } }
            }
        };
        AutomationProperties.SetName(button, label);
        var fromHorizon = !diagramOpen && current?.Name == "supplyChain";
        if (fromHorizon || localizeRecordTitle)
        {
            string Caption() => NodeTitle(record);
            var content = ((StackPanel)button.Content).Children.OfType<TextBlock>().Single();
            UiLanguage.AttachDynamic(content, TextBlock.TextProperty, Caption);
            UiLanguage.AttachDynamic(button, AutomationProperties.NameProperty, Caption);
        }
        void OpenDestination()
        {
            if (!busy && (!fromHorizon || !OpenHorizonDestination(record)))
                Open(record);
        }

        button.Click += (_, _) => OpenDestination();
        button.ContextFlyout = CreateSheetContextMenu(label, ("Ouvrir la fiche", Symbol.OpenFile, OpenDestination));
        Fields.Children.Add(button);
    }

    private void AddInput(string label, string value, Action<string> change, XObject target, IReadOnlyList<string>? options, Action? remove = null, Panel? host = null, bool showHeader = false, XName? labelName = null, string? englishLabel = null)
    {
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        Control input;
        if (ReferencePicker(target) is { } referenceChoice)
        {
            label = (string)referenceChoice.Header;
            input = referenceChoice;
            remove = null;
        }
        else if (target is XAttribute reference && reference.Parent is { Name.LocalName: "supplierDelivery" } delivery &&
            reference.Name.LocalName is "itemId" or "supplierId" &&
            document?.Root.Element("supplyChain") is { } supply)
        {
            var isArticle = reference.Name == "itemId";
            var warehouse = delivery.Element("warehouse");
            var stocked = GuidedSupplyNetwork.Records(supply, "inventories").Where(stock => SameWarehouse(stock.Element("warehouse")))
                .Select(stock => GuidedSupplyNetwork.Id(stock, "itemId")).ToHashSet();
            var other = GuidedSupplyNetwork.Id(delivery, isArticle ? "supplierId" : "itemId");
            var duplicates = GuidedSupplyNetwork.Records(supply, "supplierDeliveries")
                .Where(row => row != delivery && SameWarehouse(row.Element("warehouse")) &&
                    GuidedSupplyNetwork.Id(row, isArticle ? "supplierId" : "itemId") == other)
                .Select(row => GuidedSupplyNetwork.Id(row, reference.Name)).ToHashSet();
            var candidates = GuidedSupplyNetwork.Records(supply, isArticle ? "items" : "suppliers")
                .GroupBy(record => GuidedSupplyNetwork.Id(record))
                .Where(group => group.Key is > 0 && group.Count() == 1 && !duplicates.Contains(group.Key) &&
                    (!isArticle || warehouse is null || stocked.Contains(group.Key)))
                .Select(group => group.Single()).OrderBy(SiteName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            var picker = new ComboBox
            {
                Header = label, PlaceholderText = "Choisir", HorizontalAlignment = HorizontalAlignment.Stretch
            };
            foreach (var candidate in candidates)
            {
                var name = SiteName(candidate);
                var option = new ComboBoxItem { Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Children =
                    {
                        isArticle ? BomIllustration(candidate, 20) : SupplierIcon(candidate),
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }
                    }
                } };
                AutomationProperties.SetName(option, name);
                picker.Items.Add(option);
            }
            picker.SelectedIndex = Array.FindIndex(candidates,
                candidate => GuidedSupplyNetwork.Id(candidate) == GuidedSupplyNetwork.Id(delivery, reference.Name));
            picker.SelectionChanged += (_, _) =>
            {
                if (busy || picker.SelectedIndex < 0 || delivery.Document != document?.Root.Document)
                    return;
                reference.SetValue(GuidedSupplyNetwork.Id(candidates[picker.SelectedIndex])!.Value);
                Changed($"Modification · {label}");
                Render();
            };
            input = picker;

            bool SameWarehouse(XElement? candidate) => warehouse is not null && candidate is not null &&
                (string?)warehouse.Attribute("kind") == (string?)candidate.Attribute("kind") &&
                GuidedSupplyNetwork.Id(warehouse) == GuidedSupplyNetwork.Id(candidate);
        }
        else if (options is { Count: > 0 })
        {
            var display = target is XAttribute objective && objective.Parent?.AncestorsAndSelf()
                .Any(element => element.Name == "objectivePolicy") == true
                ? options.Select(option => option switch
                {
                    "Single" => "Objectif unique",
                    "WeightedSum" => "Somme pondérée",
                    "Lexicographic" => "Ordre de priorité",
                    "Economic" => "Économique",
                    "Financial" => "Financier",
                    "Sustainability" => "Développement durable",
                    "ServiceLevel" => "Niveau de service",
                    "Unknown" => "Non défini",
                    _ => option
                }).ToArray() : options.ToArray();
            var choices = new ComboBox
            {
                Header = label, ItemsSource = display, SelectedIndex = Array.IndexOf(options.ToArray(), value),
                PlaceholderText = $"Valeur importée : {value}", MinWidth = 180
            };
            choices.SelectionChanged += (_, _) =>
            {
                if (choices.SelectedIndex >= 0 && options[choices.SelectedIndex] is string selected && selected != value && !busy)
                {
                    value = selected;
                    change(selected);
                    Changed($"Modification · {label}");
                }
            };
            input = choices;
        }
        else
        {
            var text = new TextBox { Header = label, Text = value, AcceptsReturn = value.Contains('\n'), TextWrapping = TextWrapping.Wrap };
            var datatype = document?.ScalarDatatype(target);
            var numeric = NumericInput.Kind(datatype);
            var name = target is XAttribute attribute ? attribute.Name.LocalName : ((XElement)target).Name.LocalName;
            var signed = name == "initialCashBalance" ||
                target is XElement scalar && scalar.Ancestors().Any(owner => owner.Name == "fixedNetCashFlow" || owner.Name == "minimumCashBalance") ||
                datatype?.TypeCode is System.Xml.Schema.XmlTypeCode.NegativeInteger or System.Xml.Schema.XmlTypeCode.NonPositiveInteger;
            if (numeric != NumericInput.NumberKind.None)
            {
                NumericInput.Filter(text, numeric, signed,
                    scientific: datatype?.TypeCode is System.Xml.Schema.XmlTypeCode.Double or System.Xml.Schema.XmlTypeCode.Float);
                text.LostFocus += (_, _) =>
                {
                    if (!NumericInput.TryXmlValue(text.Text, datatype!, signed, out var candidate) ||
                        (name == "planningHorizon" && candidate.TrimStart('0').Length == 0))
                        text.Text = value;
                };
            }

            object editGroup = new();
            text.LostFocus += (_, _) => editGroup = new();
            text.TextChanged += (_, _) =>
            {
                if (!busy && text.Text != value)
                {
                    var candidate = text.Text;
                    if (numeric != NumericInput.NumberKind.None &&
                        (!NumericInput.TryXmlValue(candidate, datatype!, signed, out candidate) ||
                         (name == "planningHorizon" && candidate.TrimStart('0').Length == 0)))
                        return;

                    if (candidate == value)
                        return;
                    PlantRecordReferenceChange? referenceChange = null;
                    if (target is XAttribute { Name.LocalName: "id", Parent: XElement record } && PlantOwner(record) is XElement owner)
                    {
                        if (record == owner)
                            referenceChange = new PlantRecordReferenceChange(null, value, candidate, ElementPath(owner));
                        else if (record.Name == "workCenter" && record.Parent == owner.Element("workCenters") &&
                            owner.Attribute("id") is XAttribute plantReference)
                            referenceChange = new PlantRecordReferenceChange(plantReference.Value, value, candidate);
                    }
                    value = candidate;
                    change(value);
                    Changed($"Modification · {label}", editGroup, recordReferenceChange: referenceChange);
                }
            };
            input = text;
        }
        if (remove is not null)
        {
            var menu = new MenuFlyout();
            var clear = UiCaptions.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Remove) }, MenuFlyoutItem.TextProperty, "Retirer ce champ de la copie");
            clear.Click += (_, _) =>
            {
                if (busy)
                    return;
                remove();
                Changed();
                Render();
            };
            menu.Items.Add(clear);
            input.ContextFlyout = menu;
        }
        if (host is not null && !showHeader)
        {
            if (input is TextBox cell) cell.Header = null;
            if (input is ComboBox choice) choice.Header = null;
        }
        if (labelName is { } memberName)
        {
            var fr = Label(memberName, false);
            var en = Label(memberName, true);
            UiLanguage.Attach(input, AutomationProperties.NameProperty, fr, en);
            if (host is null || showHeader)
                UiLanguage.Attach(input, input is TextBox ? TextBox.HeaderProperty : ComboBox.HeaderProperty, fr, en);
        }
        else if (englishLabel is not null)
        {
            UiLanguage.Attach(input, AutomationProperties.NameProperty, label, englishLabel);
            UiLanguage.Attach(input, TextBox.HeaderProperty, label, englishLabel);
        }
        else
            UiCaptions.Attach(input, AutomationProperties.NameProperty, label);
        (host ?? Fields).Children.Add(new StackPanel { Spacing = 3, Children = { input, error } });
        fields.Add((input, error, target));
    }

    private EditView CaptureEditView() =>
        new(ElementPath(diagramSelection), ElementPath(current), ElementPath(flowReturnSite));

    private void CaptureBeforeMutation(object? sender, XObjectChangeEventArgs args)
    {
        if (!replayingEdit)
            beforeMutation ??= CaptureEditView();
    }


    private void Changed(string label = "Modification des données", object? group = null, XElement? anchor = null, XElement? createdFlow = null,
        WorkCenterBookmark? removedWorkCenter = null, WorkCenterBookmark? duplicatedWorkCenter = null, PlantRecordReferenceChange? recordReferenceChange = null, Func<string>? localizedLabel = null)
    {
        if (document is null)
            return;
        var previousView = beforeMutation ?? CaptureEditView();
        beforeMutation = null;
        var snapshot = document.Snapshot();
        if (snapshot == modelSnapshot)
            return;

        var view = createdFlow is not null
            ? new EditView(ElementPath(createdFlow), ElementPath(createdFlow), ElementPath(anchor))
            : anchor is not null
                ? new EditView(ElementPath(anchor), ElementPath(anchor), null)
                : CaptureEditView();
        if (group is not null && undoEdits.TryPeek(out var previous) && ReferenceEquals(previous.Group, group))
        {
            undoEdits.Pop();
            if (snapshot != previous.Before)
            {
                if (previous.RecordReferenceChange is { } initial && recordReferenceChange is { } latest)
                    recordReferenceChange = initial with { After = latest.After };
                undoEdits.Push(previous with
                {
                    After = snapshot, AfterView = view,
                    RecordReferenceChange = recordReferenceChange ?? previous.RecordReferenceChange
                });
            }
        }
        else
            undoEdits.Push(new DiagramEdit(modelSnapshot, snapshot, previousView, view, label, group, removedWorkCenter, duplicatedWorkCenter, recordReferenceChange, localizedLabel));

        redoEdits.Clear();
        modelSnapshot = snapshot;
        InvalidateValidation();
        SetResult("Instance modifiée. Relancez les contrôles.", InfoBarSeverity.Informational);
    }

    private void InvalidateValidation()
    {
        HasChanges = modelSnapshot != savedSnapshot;
        if (refreshDiagram is not null)
            refreshDiagram.Visibility = Visibility.Visible;
        validatedSnapshot = null;
        Issues.ItemsSource = null;
        IssueHint.Text = UiLanguage.Text("Sélectionnez Vérifier pour contrôler l’instance.", "Select Validate to check the instance.");
        PresentFieldIssues();
        RefreshLinks();
    }


    internal void RefreshWorkbookLanguage()
    {
        for (var index = 0; index < Workbook.Length; index++)
        {
            var title = UiCaptions.Get(Workbook[index].Title);
            if (Sheets.Items[index] is ListViewItem { Content: StackPanel row } item)
            {
                if (row.Children.OfType<TextBlock>().FirstOrDefault() is { } text)
                    text.Text = title;
                AutomationProperties.SetName(item, title);
            }
            if (CompactSheets.Flyout is MenuFlyout menu && menu.Items[index] is MenuFlyoutItem command)
                command.Text = title;
        }
        CompactSheets.Content = SupplierCommand(Workbook[selectedSheet].Icon, UiCaptions.Get(Workbook[selectedSheet].Title));
        var sheetsName = UiLanguage.Text("Rubriques métier", "Planning sheets");
        AutomationProperties.SetName(CompactSheets, sheetsName);
        AutomationProperties.SetName(Sheets, sheetsName);
        var save = CreationNavigation.Visibility == Visibility.Visible
            ? UiLanguage.Text("Enregistrer l’instance", "Save the instance")
            : UiLanguage.Text("Enregistrer une copie", "Save a copy");
        SaveLabel.Text = save;
        AutomationProperties.SetName(SaveButton, save);
        foreach (var link in Fields.Children.OfType<Button>())
        {
            if (link.Tag is XElement record && link.Content is StackPanel content &&
                content.Children.OfType<TextBlock>().FirstOrDefault() is { } caption)
            {
                caption.Text = NodeTitle(record);
                AutomationProperties.SetName(link, caption.Text);
            }
        }
        refreshDemandChartMode?.Invoke();
        RefreshDiagnosticLanguage();
    }

    private void RefreshDiagnosticLanguage()
    {
        if (Issues.ItemsSource is not IEnumerable<WorkbookIssue> existing)
        {
            IssueHint.Text = UiLanguage.Text("Sélectionnez Vérifier pour contrôler l’instance.", "Select Validate to check the instance.");
            return;
        }
        var rows = existing.ToArray();
        Issues.ItemsSource = null;
        Issues.ItemsSource = rows;
        PresentFieldIssues();
        var errors = rows.Count(row => row.Message.IsBlocking);
        IssueHint.Text = rows.Length == 0 ? UiLanguage.Text("Aucun diagnostic.", "No diagnostics.")
            : string.Format(UiLanguage.Text("{0} erreur(s) bloquante(s) · {1} remarque(s)", "{0} blocking error(s) · {1} warning(s)"), errors, rows.Length - errors);
    }

    internal void ShowDiagnostics(FrameworkElement anchor)
    {
        if (document is not null && !busy && IsLoaded)
            diagnosticsFlyout.ShowAt(anchor);
    }

    private async void Validate(object sender, RoutedEventArgs args)
    {
        if (document is null || busy)
            return;
        if (creationWorkflow && document.Root.Element("supplyChain") is { } chain &&
            !GuidedSupplyNetwork.Records(chain, "items").Any())
        {
            GoToCreationStep(1);
            SetResult("Ajoutez au moins un article au catalogue avant de vérifier l’instance.", InfoBarSeverity.Warning);
            return;
        }
        diagnosticsFlyout.Hide();
        var snapshot = document.Snapshot();
        validatedSnapshot = null;
        SetBusy(true);
        IsEnabled = false;
        SetResult("Contrôles en cours…", InfoBarSeverity.Informational);
        try
        {
            var report = await Task.Run(() => InstanceXmlValidation.Validate(snapshot));
            var messages = report.InputError is null ? report.Messages
                : new[] { new ValidationMessage(true, "Erreur de saisie", "", "", report.InputError) };
            var duplicateOccurrences = new Dictionary<(string Code, string Path), int>();
            var listed = messages.OrderByDescending(message => message.IsBlocking).Select(message =>
            {
                var occurrence = 0;
                if (message.Code is "TRN007" or "FLEET002" or "FLEET004")
                {
                    var key = (message.Code, message.Path);
                    occurrence = duplicateOccurrences.GetValueOrDefault(key);
                    duplicateOccurrences[key] = occurrence + 1;
                }
                return new WorkbookIssue(message, GuidedDiagnosticTarget.Resolve(document.Root, message, occurrence));
            }).ToArray();
            Issues.ItemsSource = listed;
            var errors = listed.Count(issue => issue.Message.IsBlocking);
            IssueHint.Text = listed.Length == 0 ? UiLanguage.Text("Aucun diagnostic.", "No diagnostics.") :
                string.Format(UiLanguage.Text("{0} erreur(s) bloquante(s) · {1} remarque(s)", "{0} blocking error(s) · {1} warning(s)"), errors, listed.Length - errors);
            if (report.IsValid)
                validatedSnapshot = snapshot;
            PresentFieldIssues();
            SetResult(report.IsValid ? "Aucune erreur bloquante. Enregistrement disponible."
                : "Corrigez les erreurs avant d’enregistrer.",
                report.IsValid ? (report.Messages.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success) : InfoBarSeverity.Error);
        }
        catch (Exception error)
        {
            SetResult($"Contrôles interrompus. {error.GetBaseException().Message}", InfoBarSeverity.Error);
        }
        finally
        {
            IsEnabled = true;
            SetBusy(false);
            if (Issues.Items.Count > 0)
                ShowDiagnostics(ValidateButton);
        }
    }

    private void Save(object sender, RoutedEventArgs args)
    {
        if (!busy && validatedSnapshot is not null)
            SaveRequested?.Invoke(this, (validatedSnapshot, sourceName));
    }

    private void PresentFieldIssues()
    {
        var diagnostics = (Issues.ItemsSource as IEnumerable<WorkbookIssue>)?.Where(issue => issue.Target is not null).ToArray() ?? [];
        foreach (var (input, message, target) in fields)
        {
            message.Text = string.Join("\n", diagnostics
                .Where(issue => issue.Message.IsBlocking && ReferenceEquals(issue.Target, target))
                .Select(issue => issue.Description));
            message.Visibility = message.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetHelpText(input, message.Text);
        }
    }

    private void OnIssueClicked(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is WorkbookIssue issue)
            OpenWorkbookIssue(issue);
    }

    internal void OpenWorkbookIssue(WorkbookIssue issue)
    {
        if (busy)
            return;

        diagnosticsFlyout.Hide();
        if (OpenFinanceIssue(issue.Message) || issue.Target is not XObject target)
            return;
        if (target is XElement referenceRecord)
        {
            if (WarehouseReference(referenceRecord))
                target = referenceRecord.Attribute("id")!;
            else if (referenceRecord.Attribute("workCenterId") is { } workCenter)
                target = workCenter;
        }
        if (target is XAttribute { Parent: XElement reference } referenceAttribute)
        {
            if (referenceAttribute.Name == "kind" && WarehouseReference(reference))
                target = reference.Attribute("id")!;
            else if (referenceAttribute.Name == "plantId" && reference.Attribute("workCenterId") is { } center)
                target = center;
        }
        if (OpenPreparationIssue(target))
            return;
        var section = target switch
        {
            XAttribute attribute => attribute.Parent,
            XElement element when !RequiresNavigation(element) && element.Parent is not null => element.Parent,
            XElement element => element,
            _ => null
        };
        if (section is null)
            return;

        if (section.Parent?.Name == "supplyChain" && IsCenterCollection(section.Name))
        {
            OpenNetwork();
            return;
        }
        SetDiagramMode(false);
        SelectSheetFor(section);
        var plant = selectedSheet == 3 ? section.Ancestors().FirstOrDefault(node => node.Name == "plant") : null;
        Open(plant ?? section);
        var input = fields.FirstOrDefault(field => ReferenceEquals(field.Target, target)).Input;
        if (input is null && plant is not null)
        {
            Open(section);
            input = fields.FirstOrDefault(field => ReferenceEquals(field.Target, target)).Input;
        }
        if (input is null && ((section.Name == "plant" && section.Parent?.Name == "plants") || WarehouseSiteKind(section) is not null))
        {
            Render(usePlantSheet: false);
            input = fields.FirstOrDefault(field => ReferenceEquals(field.Target, target)).Input;
        }
        if (input is null && target is XElement leaf && !RequiresNavigation(leaf))
        {
            Open(leaf);
            input = fields.FirstOrDefault(field => ReferenceEquals(field.Target, target)).Input;
        }

        if (input is not null)
        {
            Fields.UpdateLayout();
            input.Focus(FocusState.Programmatic);
            if (input is TextBox text)
                text.SelectAll();
            input.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0.2 });
        }
    }


    private sealed record Sheet(string Title, Symbol Icon, string[] Sections);

    public sealed record WorkbookIssue(ValidationMessage Message, XObject? Target)
    {
        public string Title => $"{UiDiagnostics.Severity(Message)} · {Message.Code}".TrimEnd(' ', '·');
        public string Description => UiDiagnostics.Describe(Message);
        public string HelpLabel => UiLanguage.Text("Comprendre cette anomalie", "Understand this issue");
        public override string ToString() => $"{Title}. {Description} {Action}";
        public string Action => Target is XAttribute || Target is XElement element && !RequiresNavigation(element)
            ? UiLanguage.Text("Aller au champ →", "Go to field →") : Target is not null ? UiLanguage.Text("Ouvrir la rubrique →", "Open section →") : "";
    }
    private static string NodeTitle(XElement element)
    {
        var description = (string?)element.Attribute("name") ?? (string?)element.Attribute("id");
        var label = Label(element.Name);
        return string.IsNullOrWhiteSpace(description) ? label : $"{label} · {description}";
    }

    private static string Label(XName name) => UiLanguage.Text(Label(name, false), Label(name, true));

    private static string Label(XName name, bool english)
    {
        if (english)
        {
            var key = name.LocalName;
            return key switch
            {
                "lotSizingInstance" => "Instance",
                "billOfMaterialsLevel" => "BOM level",
                "componentRequirements" => "Bill of materials",
                "workCenter" => "Work centre",
                "workCenters" => "Work centres",
                "distributionCenters" => "Distribution centres",
                "distributionCenterSourcings" => "Distribution supply links",
                "unitUsageCost" => "Unit usage cost",
                "physicalFleet" => "Physical fleet",
                "initialAllocation" => "Initial allocation",
                "emptyMovements" => "Empty movements",
                "movement" => "Empty movement",
                "allocation" => "Initial fleet allocation",
                "duration" => "Duration (periods)",
                "costPerVehicle" => "Cost per vehicle",
                "vehicleCount" => "Vehicle count",
                "capacityPerVehicle" => "Capacity per vehicle",
                "cashFlowPolicy" => "Cash flow settings",
                "periodicOperatingExpenditureBudget" => "Operating expenditure budget",
                _ => char.ToUpperInvariant(key[0]) + System.Text.RegularExpressions.Regex.Replace(key[1..], "([a-z0-9])([A-Z])", "$1 $2").ToLowerInvariant()
            };
        }
        return Labels.TryGetValue(name.LocalName, out var label) ? label
        : $"Paramètre « {name.LocalName} »";
    }
}
