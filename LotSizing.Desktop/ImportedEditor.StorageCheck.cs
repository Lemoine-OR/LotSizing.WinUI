using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task CheckStorageLoad(XElement article, XElement warehouse, string subject, string site, int horizon)
    {
        var period = NumericInput.IntegerBox("Période", 1);
        var itemLoad = new TextBox { Header = $"Charge de stockage · {subject}", Text = "0" };
        var others = new TextBox { Header = "Charge cumulée des autres articles", Text = "0" };
        NumericInput.Filter(itemLoad, NumericInput.NumberKind.Decimal);
        NumericInput.Filter(others, NumericInput.NumberKind.Decimal);
        var result = new StackPanel { Spacing = 8 };
        var title = SiteSectionTitle($"{subject} · {site}", Symbol.Home);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Contrôle des plafonds de stockage", CloseButtonText = UiLanguage.Text("Fermer", "Close"),
            Content = new StackPanel { MinWidth = 300, Spacing = 8, Children =
            {
                title, CapacityText("Situation simulée. Saisissez des charges en unités de capacité, y compris les consommations unitaires et les réglages éventuels."),
                period, itemLoad, others, result
            } }
        };
        period.TextChanged += (_, _) => Refresh();
        itemLoad.TextChanged += (_, _) => Refresh();
        others.TextChanged += (_, _) => Refresh();
        Refresh();
        await dialog.ShowAsync();

        void Refresh()
        {
            result.Children.Clear();
            if (!TryFinanceInteger(period.Text, out var p) || p < 1 || p > horizon ||
                !TryDemandQuantity(itemLoad.Text, out var load) || !TryDemandQuantity(others.Text, out var otherLoad) ||
                !double.IsFinite(load + otherLoad))
            {
                result.Children.Add(CapacityText($"Renseignez une période entre 1 et {horizon} et deux charges positives ou nulles."));
                return;
            }
            var item = AddLimit(article, "Plafond de l’article", load, p);
            var global = AddLimit(warehouse, "Plafond global de l’entrepôt", load + otherLoad, p);
            var verdict = (item, global) switch
            {
                (null, _) or (_, null) => "Contrôle incomplet : corrigez les capacités de cette période.",
                (> 0, > 0) => "Bloqué par les deux plafonds.",
                (> 0, _) => "Bloqué par le plafond de l’article.",
                (_, > 0) => "Bloqué par le plafond global de l’entrepôt.",
                _ => "Compatible avec les deux plafonds."
            };
            result.Children.Insert(0, SiteSectionTitle(verdict, item is null || global is null || item > 0 || global > 0 ? Symbol.Important : Symbol.Accept));
        }

        double? AddLimit(XElement owner, string label, double load, int p)
        {
            var regular = Value(owner, "capacityConstraint", p, double.PositiveInfinity);
            var extra = Value(owner, "additionalCapacity", p, 0);
            if (regular is null || extra is null || !double.IsFinite(extra.Value))
            {
                result.Children.Add(CapacityText($"{label} · Valeur manquante ou invalide en période {p}."));
                return null;
            }
            var check = StorageCapacityCheck.Evaluate(load, regular.Value, extra.Value);
            var text = double.IsPositiveInfinity(regular.Value)
                ? $"Charge {Format(load)} · Sans plafond"
                : $"Charge {Format(load)} · {Format(regular.Value)} + {Format(extra.Value)} = {Format(regular.Value + extra.Value)}\n" +
                  $"Supplément nécessaire : {Format(check.RequiredAdditional)} · Dépassement : {Format(check.Excess)}";
            result.Children.Add(InspectorCard(new StackPanel { Spacing = 4, Children = { SiteSectionTitle(label, Symbol.Calculator), CapacityText(text) } }));
            return check.Excess;
        }

        static double? Value(XElement owner, string field, int period, double defaultValue)
        {
            if (owner.Element(field) is not { } series)
                return defaultValue;
            var value = series.Elements("values").ElementAtOrDefault(period - 1)?.Value;
            return value == "INF" ? double.PositiveInfinity :
                value is not null && NumericEntry.TryNonNegativeDouble(value, out var amount) ? amount : null;
        }

        static string Format(double value) => value.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"));
    }
}
