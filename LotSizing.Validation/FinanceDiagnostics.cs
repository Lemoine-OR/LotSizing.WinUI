using System.Globalization;
using System.Xml.Linq;

namespace LotSizing.Validation;

public static class FinanceDiagnostics
{
    public static IEnumerable<ValidationMessage> Check(XElement root)
    {
        if (root.Element("supplyChain") is not { } chain ||
            GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon || horizon < 1)
            yield break;

        if (chain.Element("periodicOperatingExpenditureBudget") is { } budget)
            foreach (var issue in Series(budget, "values", "Budget d’exploitation", signed: false))
                yield return issue;

        if (chain.Element("cashFlowPolicy") is not { } cash)
            yield break;
        foreach (var issue in Series(cash, "fixedNetCashFlow", "Flux net fixe", signed: true)
            .Concat(Series(cash, "minimumCashBalance", "Solde minimal", signed: true)))
            yield return issue;

        if (cash.Attribute("initialCashBalance") is { } balance && !Amount(balance.Value, true))
            yield return Error("FINANCE.FIELD", cash, "initialCashBalance", "Saisissez un solde initial numérique et fini.");
        foreach (var (attribute, label) in new[] { ("receiptDelayPeriods", "Délai d’encaissement"), ("disbursementDelayPeriods", "Délai de décaissement") })
            if (cash.Attribute(attribute) is { } delay &&
                (!int.TryParse(delay.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var periods) || periods < 0 || periods > int.MaxValue - horizon))
                yield return Error("FINANCE.FIELD", cash, attribute, $"{label} : saisissez un nombre entier de périodes positif ou nul, compatible avec l’horizon.");

        IEnumerable<ValidationMessage> Series(XElement owner, string member, string label, bool signed)
        {
            var cells = owner.Elements(member).ToArray();
            for (var index = 0; index < Math.Min(cells.Length, horizon); index++)
                if (cells[index].HasElements || !Amount(cells[index].Value, signed))
                    yield return Error("FINANCE.PERIOD", owner, $"{member}[{index}]",
                        $"{label} · période {index + 1} : saisissez un montant {(signed ? "numérique et fini" : "fini, positif ou nul")}.");
            if (cells.Length != horizon)
                yield return Error("FINANCE.LENGTH", owner, $"{member}[{Math.Min(cells.Length, horizon - 1)}]",
                    $"{label} : {cells.Length} valeur(s) pour {horizon} périodes. Corrigez la série puis appliquez les valeurs.");
        }
    }

    private static bool Amount(string value, bool signed) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
        double.IsFinite(number) && (signed || number >= 0);

    private static ValidationMessage Error(string code, XElement owner, string field, string message) =>
        new(true, "Erreur", code, $"instance.supplyChain.{owner.Name.LocalName}.{field}", message);
}
