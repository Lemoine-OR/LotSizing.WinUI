using System.Globalization;
using LotSizing.Validation;
using LotSizingDataModel.Core;
using LotSizingDataModel.Core.LogicalModel;
using LotSizingDataModel.Core.PhysicalModel;
using LotSizingDataModel.Core.Relationships;
using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Validation;
using LotSizingDataModel.Instance.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotSizing.Desktop;

public sealed partial class GuidedEntry : UserControl
{
    private readonly List<Row> items = [];
    private readonly List<Row> centers = [];
    private readonly List<Row> demands = [];
    private readonly Field horizon;
    private readonly Dictionary<string, Field> diagnosticFields = new(StringComparer.Ordinal);
    private readonly string draftId = Guid.NewGuid().ToString("D");
    private readonly DateTime draftCreatedAt = DateTime.UtcNow;
    private bool hasResult;
    private LotSizingInstance? validatedDraft;

    internal event EventHandler<LotSizingInstance>? SaveRequested;

    public GuidedEntry()
    {
        InitializeComponent();
        horizon = CreateField("Horizon (nombre de périodes)", "3");
        horizon.Panel.MaxWidth = 260;
        horizon.Panel.HorizontalAlignment = HorizontalAlignment.Left;
        Planning.Children.Add(horizon.Panel);
        DraftName.TextChanged += (_, _) => InvalidateResult();
        DraftAuthor.TextChanged += (_, _) => InvalidateResult();
        ShowStep();
        if (Environment.GetCommandLineArgs().Contains("--guided-demo"))
        {
            AddRow(ItemsRows, items, ("Identifiant", "100"), ("Nom", "Article fini"), ("Niveau de nomenclature", "0"));
            AddRow(CenterRows, centers, ("Identifiant", "20"), ("Nom", "Dépôt Nord"));
            AddRow(DemandRows, demands, ("Article", "100"), ("Centre", "20"), ("Période", "1"), ("Quantité", "120"));
            AddRow(DemandRows, demands, ("Article", "999"), ("Centre", "20"), ("Période", "2"), ("Quantité", "90"));
            DraftName.Text = "Planification usine Nord";
            Steps.SelectedIndex = 3;
            ValidateEntry(this, new RoutedEventArgs());
            return;
        }

        AddItem(this, new RoutedEventArgs());
        AddCenter(this, new RoutedEventArgs());
    }

    private void OnStepChanged(object sender, SelectionChangedEventArgs args) => ShowStep();

    private void ShowStep()
    {
        if (DemandsCard is null || SaveDraft is null)
            return;

        var step = Steps.SelectedIndex;
        HorizonCard.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        ItemsCard.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        CentersCard.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        DemandsCard.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        PreviousStep.IsEnabled = step > 0;
        NextStep.Visibility = step < 3 ? Visibility.Visible : Visibility.Collapsed;
        ValidateDraft.Visibility = SaveDraft.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        StepCaption.Text = step switch
        {
            0 => UiLanguage.Text("Étape 1 sur 4 · Donnez un nom à votre instance et définissez le nombre de périodes.", "Step 1 of 4 · Name your instance and set the number of periods."),
            1 => UiLanguage.Text("Étape 2 sur 4 · Renseignez les articles finis ou intermédiaires du modèle.", "Step 2 of 4 · Enter the finished or intermediate items."),
            2 => UiLanguage.Text("Étape 3 sur 4 · Ajoutez les destinations qui émettent des demandes.", "Step 3 of 4 · Add the destinations that have demand."),
            _ => UiLanguage.Text("Étape 4 sur 4 · Sélectionnez un centre de distribution, puis renseignez ses demandes.", "Step 4 of 4 · Select a distribution centre and enter its demands.")
        };
        if (step == 3)
            RefreshDemandCenters();
    }

    private void MovePrevious(object sender, RoutedEventArgs args) => Steps.SelectedIndex--;
    private void MoveNext(object sender, RoutedEventArgs args) => Steps.SelectedIndex++;

    private void SaveEntry(object sender, RoutedEventArgs args)
    {
        if (validatedDraft is not null)
            SaveRequested?.Invoke(this, validatedDraft);
    }

    internal void ShowSaveResult(string message, InfoBarSeverity severity)
    {
        Summary.Message = message;
        Summary.Severity = severity;
    }

    private void AddItem(object sender, RoutedEventArgs args) =>
        AddRow(ItemsRows, items, ("Identifiant", ""), ("Nom", ""), ("Niveau de nomenclature", "0"));

    private void AddCenter(object sender, RoutedEventArgs args) =>
        AddRow(CenterRows, centers, ("Identifiant", ""), ("Nom", ""));

    private void AddDemand(object sender, RoutedEventArgs args)
    {
        if (DemandCenter.SelectedItem is DemandScope { Id: int centerId })
            AddRow(DemandRows, demands, ("Article", ""), ("Centre", centerId.ToString(CultureInfo.InvariantCulture)), ("Période", ""), ("Quantité", ""));
        ApplyDemandScope();
    }

    private void RefreshDemandCenters()
    {
        var previous = (DemandCenter.SelectedItem as DemandScope)?.Id;
        var choices = centers.Select(row => (Id: CenterId(row.Fields[0].Input.Text), Name: row.Fields[1].Input.Text))
            .Where(row => row.Id.HasValue).GroupBy(row => row.Id)
            .Where(group => group.Count() == 1)
            .Select(group => new DemandScope(group.Key, UiTransportPurchasingObjectiveCatalog.Format("{0} · Centre {1}", "{0} · Centre {1}", group.First().Name, group.Key))).ToList();
        if (demands.Any(row => !choices.Any(choice => choice.Id == CenterId(row.Fields[1].Input.Text))))
            choices.Add(new(null, UiLanguage.Text("Références de centre à corriger", "Centre references to fix")));
        DemandCenter.ItemsSource = choices;
        DemandCenter.SelectedItem = choices.FirstOrDefault(choice => choice.Id == previous) ?? choices.FirstOrDefault();
        ApplyDemandScope();
    }

    private void OnDemandCenterChanged(object sender, SelectionChangedEventArgs args)
    {
        if (AddScopedDemand is not null)
            ApplyDemandScope();
    }

    private void ApplyDemandScope()
    {
        var selection = DemandCenter.SelectedItem as DemandScope;
        var known = DemandCenter.Items.OfType<DemandScope>().Where(choice => choice.Id.HasValue).Select(choice => choice.Id).ToHashSet();
        foreach (var row in demands)
        {
            var owner = CenterId(row.Fields[1].Input.Text);
            row.Panel.Visibility = selection is not null &&
                (selection.Id.HasValue ? owner == selection.Id : !known.Contains(owner))
                ? Visibility.Visible : Visibility.Collapsed;
        }
        AddScopedDemand.IsEnabled = selection?.Id is not null;
        DemandScopeHint.Text = selection is null ? UiLanguage.Text("Ajoutez d’abord un centre de distribution à l’étape Centres.", "Add a distribution centre in the Centres step first.")
            : selection.Id is null ? UiLanguage.Text("Rattachez ces demandes à un centre existant.", "Link these demands to an existing centre.")
            : UiLanguage.Text("Les demandes affichées appartiennent au centre sélectionné.", "Showing the demands for the selected centre.");
    }

    private static int? CenterId(string value) => int.TryParse(value, out var id) && id > 0 ? id : null;

    private sealed record DemandScope(int? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private void AddRow(StackPanel section, List<Row> rows, params (string Label, string Value)[] columns)
    {
        var panel = TableAppearance.Row(heading: false);
        var fields = columns.Select(column => CreateField(column.Label, column.Value,
            section == DemandRows && column.Label == "Article" ? items :
            section == DemandRows && column.Label == "Centre" ? centers : null)).ToArray();
        for (var index = 0; index < fields.Length; index++)
        {
            var weight = columns[index].Label == "Nom" ? 2.5 : 1;
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            Grid.SetColumn(fields[index].Panel, index);
            panel.Children.Add(fields[index].Panel);
        }

        var remove = new Button { Content = UiLanguage.Text("Retirer", "Remove"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 0, 0) };
        AutomationProperties.SetName(remove, UiLanguage.Text("Retirer cette ligne", "Remove this row"));
        var row = new Row(fields, panel);
        remove.Click += (_, _) =>
        {
            rows.Remove(row);
            section.Children.Remove(panel);
            InvalidateResult();
        };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(remove, fields.Length);
        panel.Children.Add(remove);
        rows.Add(row);
        section.Children.Add(panel);
        InvalidateResult();
    }

    private Field CreateField(string label, string value, List<Row>? references = null)
    {
        var input = new TextBox { Header = Caption(label), Text = value };
        if (references is null && label != "Nom")
            NumericInput.Filter(input, label == "Quantité" ? NumericInput.NumberKind.Decimal : NumericInput.NumberKind.Integer);
        var suggestion = references is null ? null : new AutoSuggestBox
        {
            Header = Caption(label),
            Text = value,
            PlaceholderText = UiLanguage.Text("Nom ou identifiant", "Name or identifier"),
            UpdateTextOnSelect = false
        };
        var message = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
        };
        var panel = new StackPanel { Spacing = 3 };
        panel.Children.Add((Control?)suggestion ?? input);
        panel.Children.Add(message);
        input.TextChanged += (_, _) => InvalidateResult();
        if (suggestion is not null && references is not null)
        {
            suggestion.TextChanged += (_, args) =>
            {
                input.Text = suggestion.Text;
                if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
                    return;

                suggestion.ItemsSource = references
                    .Where(row => int.TryParse(row.Fields[0].Input.Text, out var id) && id > 0)
                    .Select(row => new EntityChoice(row.Fields[0].Input.Text.Trim(), row.Fields[1].Input.Text.Trim()))
                    .Where(choice => choice.ToString().Contains(suggestion.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                    .Distinct()
                    .ToArray();
            };
            suggestion.SuggestionChosen += (_, args) =>
            {
                if (args.SelectedItem is EntityChoice choice)
                    suggestion.Text = choice.Id;
            };
        }

        return new Field(panel, input, message, (Control?)suggestion ?? input);
    }

    internal long Revision { get; private set; }

    private void InvalidateResult()
    {
        Revision++;
        if (!hasResult)
        {
            return;
        }

        hasResult = false;
        validatedDraft = null;
        SaveDraft.IsEnabled = false;
        ClearMessages();
        Summary.Severity = InfoBarSeverity.Informational;
        Summary.Message = UiLanguage.Text("Saisie modifiée. Relancez la validation.", "Data changed. Run validation again.");
    }

    private void ClearMessages()
    {
        horizon.Error("");
        foreach (var field in items.Concat(centers).Concat(demands).SelectMany(row => row.Fields))
        {
            field.Error("");
        }
    }

    private void ValidateEntry(object sender, RoutedEventArgs args)
    {
        ClearMessages();
        validatedDraft = null;
        SaveDraft.IsEnabled = false;
        diagnosticFields.Clear();
        hasResult = true;
        var instance = BuildDraft(reportErrors: true, out _);
        if (instance is null)
        {
            Summary.Severity = InfoBarSeverity.Error;
            Summary.Message = UiLanguage.Text("La limite de validation de la saisie guidée est dépassée.", "The guided entry validation limit was exceeded.");
            Steps.SelectedIndex = 0;
            return;
        }

        var chain = instance.SupplyChain;
        var allFields = items.Concat(centers).Concat(demands).SelectMany(row => row.Fields).Append(horizon);
        var diagnostics = new InstanceModelChecker().Check(instance);
        var metadataErrors = LotSizingInstanceValidator.Validate(instance);
        var general = new List<InstanceDiagnostic>();
        foreach (var diagnostic in diagnostics.Diagnostics)
        {
            if (diagnosticFields.TryGetValue(diagnostic.Path, out var field))
            {
                if (field.Message.Text.Length == 0)
                    field.Error($"{diagnostic.Code} · {UiDiagnostics.Describe(new ValidationMessage(diagnostic.IsBlocking, "", diagnostic.Code, diagnostic.Path, diagnostic.Message) { FromModel = true })}");
            }
            else if (diagnostic.Code == "SC001")
            {
                if (horizon.Message.Text.Length == 0)
                    horizon.Error($"{diagnostic.Code} · {UiDiagnostics.Describe(new ValidationMessage(diagnostic.IsBlocking, "", diagnostic.Code, diagnostic.Path, diagnostic.Message) { FromModel = true })}");
            }
            else
            {
                general.Add(diagnostic);
            }
        }

        var fieldErrors = allFields.Count(field => field.Message.Text.Length > 0);
        var hasErrors = fieldErrors > 0 || metadataErrors.Count > 0 || general.Any(diagnostic => diagnostic.IsBlocking);
        Summary.Severity = hasErrors ? InfoBarSeverity.Error
            : general.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
        var title = fieldErrors > 0 ? UiTransportPurchasingObjectiveCatalog.Format("{0} champ(s) à corriger.", "{0} field(s) to correct.", fieldErrors)
            : hasErrors ? UiLanguage.Text("La saisie présente des erreurs bloquantes.", "The entered data has blocking errors.") : UiLanguage.Text("Aucune erreur bloquante.", "No blocking errors.");
        Summary.Message = string.Join(" ", general.Select(diagnostic => $"{diagnostic.Code} · {UiDiagnostics.Describe(new ValidationMessage(diagnostic.IsBlocking, "", diagnostic.Code, diagnostic.Path, diagnostic.Message) { FromModel = true })}").Concat(metadataErrors.Select(UiDiagnostics.Metadata)).Prepend(title));
        if (!hasErrors)
        {
            validatedDraft = instance;
            SaveDraft.IsEnabled = true;
            return;
        }

        if (horizon.Message.Text.Length > 0) Steps.SelectedIndex = 0;
        else if (HasErrors(items) || chain.Items.Count == 0) Steps.SelectedIndex = 1;
        else if (HasErrors(centers)) Steps.SelectedIndex = 2;
        else if (HasErrors(demands))
        {
            Steps.SelectedIndex = 3;
            RefreshDemandCenters();
            var owner = CenterId(demands.First(row => row.Fields.Any(field => field.Message.Text.Length > 0)).Fields[1].Input.Text);
            DemandCenter.SelectedItem = DemandCenter.Items.OfType<DemandScope>().FirstOrDefault(choice => choice.Id == owner)
                ?? DemandCenter.Items.OfType<DemandScope>().FirstOrDefault(choice => choice.Id is null);
        }
    }

    internal (string Xml, bool Incomplete) GetXmlPreview()
    {
        var instance = BuildDraft(reportErrors: false, out var incomplete);
        return (instance is null ? "" : LotSizingInstanceXmlSerializer.SerializeToString(instance,
            validateBeforeSerialization: false, validateCurrentFingerprint: false), incomplete);
    }

    private LotSizingInstance? BuildDraft(bool reportErrors, out bool incomplete)
    {
        var hasFieldErrors = false;
        void Report(Field field, string message)
        {
            hasFieldErrors = true;
            if (reportErrors)
                field.Error(message);
        }

        int? ReadInteger(Field field, int minimum, string message) =>
            ParseInteger(field, minimum, message, Report);

        var periods = ReadInteger(horizon, 1, UiLanguage.Text("Saisissez un horizon supérieur à zéro.", "Enter a horizon greater than zero."));
        // Bound the number of cells before creating native, dense demand series.
        const long maximumValues = 1_000_000;
        var demandRows = demands.Where(row => row.Fields.Any(field => field.HasText)).ToArray();
        if ((long)(periods ?? 0) * Math.Max(1, demandRows.Length) > maximumValues)
        {
            Report(horizon, UiLanguage.Text("Saisie trop volumineuse pour cet écran. Réduisez le nombre de périodes ou de lignes.", "Too much data for this screen. Reduce the number of periods or rows."));
            incomplete = true;
            return null;
        }
        var chain = new SupplyChain(periods ?? 0);
        var itemsWithIds = new HashSet<int>();
        var centersWithIds = new HashSet<int>();
        var quantities = new Dictionary<(int Item, int Center, int Period), Field>();
        var series = new Dictionary<(int Item, int Center), Demand>();

        foreach (var row in items.Where(row => row.Fields.Any(field => field != row.Fields[2] && field.HasText) || row.Fields[2].Input.Text != "0"))
        {
            var (id, name) = ReadEntity(row, itemsWithIds, Report);
            var level = ReadInteger(row.Fields[2], 0, UiLanguage.Text("Saisissez un niveau entier positif ou nul.", "Enter a nonnegative whole level."));
            if (id is int itemId && level is int materialLevel)
            {
                var path = $"instance.supplyChain.items[{chain.Items.Count}]";
                if (reportErrors) diagnosticFields.Add(path + ".id", row.Fields[0]);
                if (reportErrors) diagnosticFields.Add(path + ".name", row.Fields[1]);
                chain.Items.Add(new Item(itemId, name, materialLevel));
            }
        }

        foreach (var row in centers.Where(row => row.Fields.Any(field => field.HasText)))
        {
            var (id, name) = ReadEntity(row, centersWithIds, Report);
            if (id is int centerId)
            {
                var path = $"instance.supplyChain.distributionCenters[{chain.DistributionCenters.Count}]";
                if (reportErrors) diagnosticFields.Add(path + ".id", row.Fields[0]);
                if (reportErrors) diagnosticFields.Add(path + ".name", row.Fields[1]);
                chain.DistributionCenters.Add(new DistributionCenter(centerId, name));
            }
        }

        foreach (var row in demandRows)
        {
            var fields = row.Fields;
            var item = ReadInteger(fields[0], 1, UiLanguage.Text("Saisissez un entier supérieur à zéro.", "Enter a whole number greater than zero."));
            var center = ReadInteger(fields[1], 1, UiLanguage.Text("Saisissez un entier supérieur à zéro.", "Enter a whole number greater than zero."));
            var period = ReadInteger(fields[2], 1, UiLanguage.Text("Saisissez une période à partir de 1.", "Enter a period starting at 1."));
            if (item is int article && !itemsWithIds.Contains(article))
                Report(fields[0], UiTransportPurchasingObjectiveCatalog.Format("Article {0} introuvable dans la saisie.", "Item {0} was not found in the entered data.", article));
            if (center is int depot && !centersWithIds.Contains(depot))
                Report(fields[1], UiTransportPurchasingObjectiveCatalog.Format("Centre {0} introuvable dans la saisie.", "Centre {0} was not found in the entered data.", depot));
            if (period > periods)
                Report(fields[2], UiTransportPurchasingObjectiveCatalog.Format("La période dépasse l’horizon ({0}).", "The period exceeds the horizon ({0}).", periods));

            var hasQuantity = NumericEntry.TryNonNegativeDouble(fields[3].Input.Text, out var quantity);
            if (!hasQuantity)
                Report(fields[3], UiLanguage.Text("Saisissez une quantité finie positive ou nulle.", "Enter a finite, nonnegative quantity."));

            if (item is not int itemId || center is not int centerId || period is not int periodNumber)
                continue;

            var key = (itemId, centerId, periodNumber);
            if (!quantities.TryAdd(key, fields[2]))
            {
                Report(fields[2], UiLanguage.Text("Cette période est déjà saisie pour cet article et ce centre.", "This period already exists for this item and centre."));
                Report(quantities[key], UiLanguage.Text("Cette période est saisie plusieurs fois.", "This period is entered more than once."));
                continue;
            }
            if (!hasQuantity || periods is not int planningHorizon || periodNumber > planningHorizon ||
                !itemsWithIds.Contains(itemId) || !centersWithIds.Contains(centerId))
                continue;

            if (!series.TryGetValue((itemId, centerId), out var demand))
            {
                demand = new Demand(itemId, centerId, planningHorizon);
                chain.Demands.Add(demand);
                series.Add((itemId, centerId), demand);
            }
            demand.SetQuantity(periodNumber, quantity);
        }

        incomplete = hasFieldErrors;
        return new LotSizingInstance(draftId, chain, DraftName.Text.Trim()) { CreatedAtUtc = draftCreatedAt, CreatedBy = DraftAuthor.Text };
    }

    private static bool HasErrors(List<Row> rows) =>
        rows.Any(row => row.Fields.Any(field => field.Message.Text.Length > 0));

    private static (int? Id, string Name) ReadEntity(Row row, HashSet<int> ids, Action<Field, string> report)
    {
        var id = ParseInteger(row.Fields[0], 1, UiLanguage.Text("Saisissez un entier supérieur à zéro.", "Enter a whole number greater than zero."), report);
        var name = row.Fields[1].Input.Text.Trim();
        if (id is int value && !ids.Add(value))
            report(row.Fields[0], UiLanguage.Text("Cet identifiant est déjà utilisé dans cette section.", "This identifier is already in use in this section."));
        if (name.Length == 0)
            report(row.Fields[1], UiLanguage.Text("Saisissez un nom.", "Enter a name."));
        return (id, name);
    }

    private static int? ParseInteger(Field field, int minimum, string message, Action<Field, string> report)
    {
        if (int.TryParse(field.Input.Text, out var value) && value >= minimum)
            return value;
        report(field, message);
        return null;
    }

    private static string Caption(string label) => UiLanguage.Text(label, label switch
    {
        "Horizon (nombre de périodes)" => "Horizon (number of periods)",
        "Identifiant" => "Identifier",
        "Nom" => "Name",
        "Niveau de nomenclature" => "BOM level",
        "Article" => "Item",
        "Centre" => "Centre",
        "Période" => "Period",
        "Quantité" => "Quantity",
        _ => label
    });

    private sealed record Row(Field[] Fields, Grid Panel);

    private sealed record EntityChoice(string Id, string Name)
    {
        public override string ToString() => $"{Name} · {Id}";
    }

    private sealed record Field(StackPanel Panel, TextBox Input, TextBlock Message, Control VisibleInput)
    {
        public bool HasText => !string.IsNullOrWhiteSpace(Input.Text);
        public void Error(string value)
        {
            Message.Text = value;
            Message.Visibility = value.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetHelpText(VisibleInput, value);
        }
    }
}






