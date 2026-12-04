using System.Text;
using System.Text.Json;
using LotSizingDataModel.Solver.Modeling;

namespace LotSizing.Desktop;

internal static partial class MathematicalPreview
{
    internal sealed record OplFiles(string Model, string Data);

    internal static OplFiles Opl(MathematicalModel model)
    {
        foreach (var variable in model.Variables)
        {
            _ = Domain(variable.VariableType);
            if (double.IsPositiveInfinity(variable.LowerBound) || double.IsNegativeInfinity(variable.UpperBound))
                throw new NotSupportedException(UiLanguage.Text($"Bornes infinies incompatibles avec OPL pour {variable.Name}.", $"Infinite bounds are not supported in OPL for {variable.Name}."));
        }
        var groups = model.Constraints.Where(row => row.IsEnabled)
            .GroupBy(row => (Family: Family(row), Relation: Operator(row))).ToArray();
        var rows = groups.SelectMany((group, index) => group.Select(row => (Row: row, Group: index + 1))).ToArray();
        var sense = model.Objective.Sense.ToString() switch
        {
            "Minimize" => "minimize",
            "Maximize" => "maximize",
            _ => throw new NotSupportedException(UiLanguage.Text($"Objectif non pris en charge ({model.Objective.Sense}).", $"Unsupported objective sense ({model.Objective.Sense})."))
        };

        var code = new StringBuilder("""
            // 1. Schéma des données, alimenté par le fichier .dat
            tuple Variable {
              key int id;
              string nom;
              int domaine; // 0 = réel, 1 = entier, 2 = binaire
              int aMinimum;
              float minimum;
              int aMaximum;
              float maximum;
            }
            tuple Ligne {
              key int id;
              string nom;
              int famille;
              float constante;
              float secondMembre;
            }
            tuple Terme {
              key int id;
              int ligne;
              int variable;
              float coefficient;
            }

            {Variable} Variables = ...;
            {Ligne} Lignes = ...;
            {Terme} Termes = ...; // La ligne 0 représente l'objectif.
            float ConstanteObjectif = ...;

            // 2. Ensembles d'indices et variables de décision
            {int} Reelles = {v.id | v in Variables : v.domaine == 0};
            {int} Entieres = {v.id | v in Variables : v.domaine == 1};
            {int} Binaires = {v.id | v in Variables : v.domaine == 2};

            dvar float x[Reelles] in -infinity..infinity;
            dvar int y[Entieres] in -maxint..maxint;
            dvar boolean z[Binaires];

            // 3. Expressions linéaires indexées
            {int} IndicesLignes = {0} union {r.id | r in Lignes};
            {Terme} TermesLigne[r in IndicesLignes] = {a | a in Termes : a.ligne == r};
            dexpr float expression[r in IndicesLignes] =
                sum(a in TermesLigne[r] : a.variable in Reelles) a.coefficient * x[a.variable]
              + sum(a in TermesLigne[r] : a.variable in Entieres) a.coefficient * y[a.variable]
              + sum(a in TermesLigne[r] : a.variable in Binaires) a.coefficient * z[a.variable];

            // 4. Objectif et contraintes

            """);
        code.AppendLine($"{sense} ConstanteObjectif + expression[0];")
            .AppendLine("subject to {");
        foreach (var (indices, variable) in new[] { ("Reelles", "x"), ("Entieres", "y"), ("Binaires", "z") })
        {
            code.AppendLine($"  forall(v in Variables : v.id in {indices} && v.aMinimum == 1)")
                .AppendLine($"    {variable}[v.id] >= v.minimum;")
                .AppendLine($"  forall(v in Variables : v.id in {indices} && v.aMaximum == 1)")
                .AppendLine($"    {variable}[v.id] <= v.maximum;");
        }
        for (var index = 0; index < groups.Length; index++)
        {
            var key = groups[index].Key;
            code.AppendLine().AppendLine($"  // {Label(key.Family)}")
                .AppendLine($"  forall(r in Lignes : r.famille == {index + 1})")
                .AppendLine($"    expression[r.id] + r.constante {key.Relation} r.secondMembre;");
        }
        code.AppendLine("}");

        var data = new StringBuilder("// Variables et bornes de l'instance\nVariables = {\n");
        WriteTuples(data, model.Variables.Select(v =>
            $"<{v.Id}, {Quoted(v.Name)}, {Domain(v.VariableType)}, " +
            $"{(v.HasFiniteLowerBound ? 1 : 0)}, {Number(v.HasFiniteLowerBound ? v.LowerBound : 0)}, " +
            $"{(v.HasFiniteUpperBound ? 1 : 0)}, {Number(v.HasFiniteUpperBound ? v.UpperBound : 0)}>"));
        data.AppendLine().AppendLine("// Familles, constantes et seconds membres").AppendLine("Lignes = {");
        WriteTuples(data, rows.Select(entry =>
            $"<{entry.Row.Id}, {Quoted(entry.Row.Name)}, {entry.Group}, " +
            $"{Number(entry.Row.LeftHandSide.Constant)}, {Number(entry.Row.RightHandSide)}>"));
        data.AppendLine().AppendLine("// Coefficients non nuls de l'objectif et des contraintes").AppendLine("Termes = {");
        var expressions = rows.Select(entry => (entry.Row.Id, entry.Row.LeftHandSide))
            .Prepend((0, model.Objective.Expression));
        WriteTuples(data, expressions.SelectMany(entry => entry.Item2.Terms
            .Where(term => term.Coefficient != 0)
            .Select(term => (Row: entry.Item1, Term: term)))
            .Select((entry, index) => $"<{index + 1}, {entry.Row}, {entry.Term.VariableId}, {Number(entry.Term.Coefficient)}>"));
        data.AppendLine().AppendLine($"ConstanteObjectif = {Number(model.Objective.Expression.Constant)};");
        return new OplFiles(code.ToString(), data.ToString());
    }

    private static void WriteTuples(StringBuilder target, IEnumerable<string> values) =>
        target.AppendJoin(",\n", values.Select(line => "  " + line)).AppendLine().AppendLine("};");

    private static string Quoted(string value) =>
        JsonSerializer.Serialize(RegexText(value), new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

    private static string RegexText(string value) =>
        string.Concat(value.Select(character => char.IsControl(character) ? ' ' : character));

    private static int Domain(MathematicalVariableType type) => type switch
    {
        MathematicalVariableType.Continuous => 0,
        MathematicalVariableType.Integer => 1,
        MathematicalVariableType.Binary => 2,
        _ => throw new NotSupportedException(UiLanguage.Text($"Type de variable non pris en charge ({type}).", $"Unsupported variable type ({type})."))
    };
}

