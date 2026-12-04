using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private readonly Dictionary<string, Action<int, ValidationMessage>> financeSeriesFocus = [];
    private readonly Dictionary<string, TextBox> financeFields = [];

    private bool OpenFinanceIssue(ValidationMessage message)
    {
        if (!message.Code.StartsWith("FINANCE.", StringComparison.Ordinal) ||
            document?.Root.Element("supplyChain") is not { } chain)
            return false;

        var parts = message.Path.Split('.');
        if (parts.Length != 4 || chain.Element(parts[2]) is not { } record)
            return false;

        SetDiagramMode(false);
        SelectSheetFor(record);
        Open(record);
        var field = parts[3].Split('[', 2);
        if (field.Length == 2 && int.TryParse(field[1].TrimEnd(']'), out var index) &&
            financeSeriesFocus.TryGetValue(field[0], out var focus))
            focus(index, message);
        else if (financeFields.TryGetValue(field[0], out var input))
        {
            AttachFinanceDiagnostic(input, message);
            Fields.UpdateLayout();
            input.Focus(FocusState.Programmatic);
            input.SelectAll();
            input.StartBringIntoView();
        }
        SetResult(UiDiagnostics.Describe(message), InfoBarSeverity.Error);
        UiLanguage.AttachDynamic(Result, InfoBar.MessageProperty, () => UiDiagnostics.Describe(message));
        return true;
    }

    private static void AttachFinanceDiagnostic(TextBox input, ValidationMessage message)
    {
        string Describe() => UiDiagnostics.Describe(message);
        var tip = new ToolTip();
        UiLanguage.AttachDynamic(tip, ContentControl.ContentProperty, Describe);
        ToolTipService.SetToolTip(input, tip);
        UiLanguage.AttachDynamic(input, AutomationProperties.HelpTextProperty, Describe);
        input.TextChanged -= ClearFinanceDiagnostic;
        input.TextChanged += ClearFinanceDiagnostic;
    }

    private static void ClearFinanceDiagnostic(object sender, TextChangedEventArgs args)
    {
        if (sender is not TextBox input)
            return;
        input.TextChanged -= ClearFinanceDiagnostic;
        ToolTipService.SetToolTip(input, null);
        UiLanguage.Detach(input, AutomationProperties.HelpTextProperty);
        AutomationProperties.SetHelpText(input, "");
    }

    private void RenderFinanceSheet(GuidedInstanceDocument instance, XElement record, int horizon)
    {
        financeSeriesFocus.Clear();
        financeFields.Clear();
        var cash = record.Name == "cashFlowPolicy";
        Fields.Children.Add(PlanningBanner(cash ? Symbol.Calendar : Symbol.Calculator,
            cash ? "Trésorerie" : "Budget d’exploitation", "",
            titleEn: cash ? "Cash flow" : "Operating expenditure budget",
            localizedSubtitle: () => UiBusinessLanguageCatalog.Format("{0} périodes · ", "{0} periods · ", horizon) + (cash
                ? UiLanguage.Text("Solde initial, délais de paiement et flux indépendants des décisions du plan.", "Opening balance, payment delays and cash flows independent of planning decisions.")
                : UiLanguage.Text("Plafond des dépenses par période. Les recettes ne reconstituent pas ce budget.", "Spending limit per period. Receipts do not replenish this budget."))));
        if (cash)
            RenderCashSettings(record, horizon);
        var entries = cash
            ? new[] { ("fixedNetCashFlow", "Flux net fixe par période", "Fixed net cash flow per period"), ("minimumCashBalance", "Solde minimal par période", "Minimum cash balance per period") }
            : new[] { ("values", "Plafond des dépenses par période", "Spending limit per period") };
        if (cash)
            Fields.Children.Add(CapacityText(UiLanguage.Text("Un flux net fixe positif est un encaissement. Un montant négatif est un décaissement. Le solde minimal s’applique si le contrôle du seuil est activé.", "A positive fixed net cash flow is a receipt. A negative amount is a payment. The minimum cash balance applies when the balance check is enabled.")));

        foreach (var (member, french, english) in entries)
            Fields.Children.Add(CreatePeriodSeries(instance, horizon, () => current == record && !busy, record, member, french,
                expand: !cash || member == "fixedNetCashFlow", direct: true, signed: cash, amountAxis: "Montant (monnaie du modèle)", labelEnglish: english, amountAxisEnglish: "Amount (model currency)"));

        var removeCaption = SupplierCommand(Symbol.Delete, "");
        UiLanguage.Attach(removeCaption.Children.OfType<TextBlock>().Single(), TextBlock.TextProperty,
            cash ? "Retirer la politique de trésorerie…" : "Retirer le budget…",
            cash ? "Remove cash flow policy…" : "Remove the budget…");
        var remove = new Button { Content = removeCaption };
        remove.Click += async (_, _) =>
        {
            if (busy || current != record || record.Parent is not { } parent)
                return;
            var confirm = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = cash ? UiLanguage.Text("Retirer la politique de trésorerie ?", "Remove the cash flow policy?") : UiLanguage.Text("Retirer le budget d’exploitation ?", "Remove the operating expenditure budget?"),
                Content = UiLanguage.Text("Les réglages de cette rubrique seront retirés de la copie. L’historique permet d’annuler ce retrait.", "These settings will be removed from the copy. You can undo the removal in the history."),
                PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel")
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary || busy || current != record || record.Parent != parent)
                return;
            record.Remove();
            var heading = cash ? UiLanguage.Text("Trésorerie", "Cash flow") : UiLanguage.Text("Budget d’exploitation", "Operating expenditure budget");
            Changed(UiLanguage.Text($"Retirer · {heading}", $"Remove · {heading}"), anchor: parent);
            Open(parent);
        };
        Fields.Children.Add(remove);
    }

    private void RenderCashSettings(XElement record, int horizon)
    {
        var initial = UiLanguage.Attach(new TextBox { Text = FrenchNumber((string?)record.Attribute("initialCashBalance") ?? "0"), Width = 165 }, TextBox.HeaderProperty, "Solde initial", "Opening balance");
        NumericInput.Filter(initial, NumericInput.NumberKind.Decimal, signed: true, scientific: true);
        financeFields["initialCashBalance"] = initial;
        var receipt = CashDelay("Délai d’encaissement (périodes)", "Receipt delay (periods)", "receiptDelayPeriods");
        var payment = CashDelay("Délai de décaissement (périodes)", "Disbursement delay (periods)", "disbursementDelayPeriods");
        var threshold = new ToggleSwitch
        {
            Header = UiLanguage.Text("Contrôle du solde minimal", "Minimum balance check"), OnContent = UiLanguage.Text("Activé", "Enabled"), OffContent = UiLanguage.Text("Désactivé", "Disabled"),
            IsOn = (bool?)record.Attribute("enforceMinimumCashBalance") ?? true
        };
        var apply = new Button { Content = SupplierCommand(Symbol.Save, UiLanguage.Text("Appliquer les paramètres de trésorerie", "Apply cash flow settings")) };
        var status = CapacityText("");
        initial.HorizontalAlignment = receipt.HorizontalAlignment = payment.HorizontalAlignment = HorizontalAlignment.Left;
        var timing = PlanningColumns(initial, receipt, payment);
        Fields.Children.Add(InspectorCard(new StackPanel
        {
            Spacing = 8, Children = { SupplierCommand(Symbol.Calendar, UiLanguage.Text("Solde et délais de paiement", "Balance and payment delays")), timing, threshold, apply, status }
        }));
        initial.TextChanged += (_, _) => Check();
        receipt.TextChanged += (_, _) => Check();
        payment.TextChanged += (_, _) => Check();
        Check();
        apply.Click += (_, _) =>
        {
            if (busy || current != record || !TryFinanceAmount(initial.Text, true, out var amount) ||
                !TryDelay(receipt.Text, out var receiptDelay) || !TryDelay(payment.Text, out var paymentDelay))
                return;
            record.SetAttributeValue("initialCashBalance", amount);
            record.SetAttributeValue("receiptDelayPeriods", receiptDelay);
            record.SetAttributeValue("disbursementDelayPeriods", paymentDelay);
            record.SetAttributeValue("enforceMinimumCashBalance", threshold.IsOn);
            Changed(UiLanguage.Text("Paramètres de trésorerie", "Cash flow settings"), anchor: record);
            status.Text = UiLanguage.Text("Paramètres appliqués.", "Settings applied.");
        };

        TextBox CashDelay(string french, string english, string attribute)
        {
            var input = UiLanguage.Attach(new TextBox { Text = (string?)record.Attribute(attribute) ?? "0", Width = 228 },
                TextBox.HeaderProperty, french, english);
            NumericInput.Filter(input, NumericInput.NumberKind.Integer);
            financeFields[attribute] = input;
            return input;
        }

        bool TryDelay(string text, out int delay) => TryFinanceInteger(text, out delay) && delay <= int.MaxValue - horizon;

        void Check()
        {
            var valid = TryFinanceAmount(initial.Text, true, out _) &&
                TryDelay(receipt.Text, out _) && TryDelay(payment.Text, out _);
            apply.IsEnabled = valid;
            var maximum = (int.MaxValue - horizon).ToString("N0", CultureInfo.CurrentUICulture);
            status.Text = valid ? "" : UiBusinessLanguageCatalog.Format(
                "Saisissez un solde valide et des délais entiers compris entre 0 et {0} périodes.",
                "Enter a valid balance and whole-number delays between 0 and {0} periods.", maximum);
        }
    }

    private static bool TryFinanceAmount(string input, bool signed, out double value)
    {
        value = 0;
        return NumericEntry.IsEditable(input, decimalAllowed: true, signed: signed, scientific: true) &&
            double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value);
    }

    private static bool TryFinanceInteger(string input, out int value) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static string FrenchNumber(string text) => UiLanguage.English ? text.Replace(',', '.') : text.Replace('.', ',');
}
