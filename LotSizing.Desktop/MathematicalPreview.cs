using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using LotSizingDataModel.Solver.Modeling;

namespace LotSizing.Desktop;

internal static partial class MathematicalPreview
{
    internal static string Family(LinearConstraint row) =>
        Regex.Match(row.Name, @"^fleet_r\d+_(load|balance|available)_") is { Success: true } fleet
            ? $"fleet_{fleet.Groups[1].Value}"
            : row.Name.StartsWith("alpha33PeriodicOpexBudget_", StringComparison.Ordinal)
                ? "periodicOperatingExpenditureBudget"
                : row.Name.Split('_', 2)[0];

    internal static string Label(string family) => family switch
    {
        "inventoryBalance" => UiLanguage.Text("Bilans de stock", "Inventory balances"),
        "inventoryCapacity" => UiLanguage.Text("Capacité par article stocké", "Capacity by stocked item"),
        "warehouseCapacity" => UiLanguage.Text("Capacité globale des entrepôts", "Overall warehouse capacity"),
        "productionSetupLink" => UiLanguage.Text("Activation des gammes de fabrication", "Manufacturing routing activation"),
        "productionFamilySetupLink" => UiLanguage.Text("Préparation des familles de production", "Production family setups"),
        "workCenterActivationLink" => UiLanguage.Text("Activation des postes de charge", "Work centre activation"),
        "workCenterActivationQuantity" => UiLanguage.Text("Quantités liées à l’activation des postes", "Quantities linked to work centre activation"),
        "transportSpecificCapacity" => UiLanguage.Text("Capacité des transports par article", "Item-specific transport capacity"),
        "cashBalance" => UiLanguage.Text("Bilan de trésorerie", "Cash balance"),
        "periodicOperatingExpenditureBudget" => UiLanguage.Text("Budget d’exploitation par période", "Operating budget by period"),
        "fleet_load" => UiLanguage.Text("Flotte physique · chargement", "Physical fleet · loading"),
        "fleet_balance" => UiLanguage.Text("Flotte physique · bilan par site", "Physical fleet · balance by site"),
        "fleet_available" => UiLanguage.Text("Flotte physique · véhicules disponibles", "Physical fleet · available vehicles"),
        "demand" or "demandSatisfaction" => UiLanguage.Text("Satisfaction de la demande", "Demand satisfaction"),
        "workCenterCapacity" => UiLanguage.Text("Capacité des postes de charge", "Work centre capacity"),
        "transportResourceCapacity" => UiLanguage.Text("Capacité des moyens de transport", "Transport resource capacity"),
        "supplierCapacity" => UiLanguage.Text("Capacité des fournisseurs", "Supplier capacity"),
        _ => Regex.Replace(family, "([a-z])([A-Z])", "$1 $2")
    };

    internal static string Variable(int id) => $"x_{id}";

    private static string Number(double value) => (value == 0 ? 0 : value).ToString("R", CultureInfo.InvariantCulture);

    private static IEnumerable<(double Coefficient, int? VariableId)> Parts(LinearExpression expression)
    {
        foreach (var term in expression.Terms)
            if (term.Coefficient != 0)
                yield return (term.Coefficient, term.VariableId);

        if (expression.Constant != 0)
            yield return (expression.Constant, null);
    }

    private static string Expression(LinearExpression expression, bool latex)
    {
        var result = new StringBuilder();
        foreach (var (coefficient, variable) in Parts(expression))
        {
            if (result.Length > 0) result.Append(coefficient < 0 ? " - " : " + ");
            else if (coefficient < 0) result.Append('-');
            var magnitude = Math.Abs(coefficient);
            if (magnitude != 1 || variable is null)
                result.Append(latex ? LatexNumber(magnitude) : Number(magnitude));
            if (variable is int id)
            {
                if (magnitude != 1) result.Append(latex ? @"\," : " * ");
                result.Append(latex ? $"x_{{{id}}}" : Variable(id));
            }
        }
        return result.Length == 0 ? "0" : result.ToString();
    }

    private static string LatexNumber(double number) =>
        Regex.Replace(Number(number), @"[Ee]\+?(-?\d+)$", @"\times 10^{$1}");

    private static string Operator(LinearConstraint constraint) => constraint.Sense.ToString() switch
    {
        "LessOrEqual" or "LessThanOrEqual" => "<=",
        "GreaterOrEqual" or "GreaterThanOrEqual" => ">=",
        "Equal" => "==",
        _ => throw new NotSupportedException(UiLanguage.Text($"Sens de contrainte non pris en charge ({constraint.Sense}).", $"Unsupported constraint sense ({constraint.Sense})."))
    };

    internal static string Latex(LinearConstraint row) =>
        Expression(row.LeftHandSide, true) + (Operator(row) switch
        {
            "<=" => @" \le ",
            ">=" => @" \ge ",
            _ => " = "
        }) + LatexNumber(row.RightHandSide);

    internal static string Equation(LinearConstraint row)
    {
        var result = new StringBuilder("<math display='block'><mrow>");
        var first = true;
        foreach (var (coefficient, variable) in Parts(row.LeftHandSide))
        {
            if (!first || coefficient < 0)
                result.Append(coefficient < 0 ? "<mo>−</mo>" : "<mo>+</mo>");
            first = false;
            if (Math.Abs(coefficient) != 1 || variable is null)
                result.Append($"<mn>{Number(Math.Abs(coefficient))}</mn>");
            if (variable is int id)
                result.Append($"<msub><mi>x</mi><mn>{id}</mn></msub>");
        }
        if (first) result.Append("<mn>0</mn>");
        var sign = Operator(row) switch { "<=" => "≤", ">=" => "≥", _ => "=" };
        return result.Append($"<mo>{sign}</mo><mn>{Number(row.RightHandSide)}</mn></mrow></math>").ToString();
    }

    internal static string Highlight(string source) => Regex.Replace(source,
        @"//[^\r\n]*|\b(?:tuple|key|string|dexpr|dvar|forall|sum|union|boolean|int|float|in|maxint|infinity|minimize|maximize|subject|to)\b|\b\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?\b|[+*=:<>-]|[^\s]",
        token =>
        {
            var value = token.Value;
            var css = value.StartsWith("//", StringComparison.Ordinal) ? "comment"
                : char.IsLetter(value[0]) && value.Length > 1 ? "keyword"
                : char.IsDigit(value[0]) ? "number" : "";
            var encoded = WebUtility.HtmlEncode(value);
            return css.Length == 0 ? encoded : $"<span class='{css}'>{encoded}</span>";
        });
}

