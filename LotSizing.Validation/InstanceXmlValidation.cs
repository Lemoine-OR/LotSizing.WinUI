using LotSizingDataModel.Instance;
using System.Xml;
using LotSizingDataModel.Instance.Serialization;
using LotSizingDataModel.Instance.Validation;

namespace LotSizing.Validation;

/// <summary>Runs the upstream model and metadata checks on canonical instance XML.</summary>
public static class InstanceXmlValidation
{
    public static ValidationReport Validate(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return new("Saisissez ou ouvrez une instance XML.", []);
        }

        ValidationMessage[] finance = [];
        try
        {
            var root = System.Xml.Linq.XDocument.Parse(xml).Root!;
            finance = FinanceDiagnostics.Check(root).ToArray();
            var yields = CheckRecoveryYields(root).ToArray();
            if (yields.Length > 0)
                return new(null, finance.Concat(yields).ToArray());
            // Run validations explicitly so all diagnostics can be presented together.
            var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(
                xml, validateAfterDeserialization: false);

            return ValidateInstance(instance, root);
        }
        catch (Exception error) when (error is XmlException or InvalidOperationException
            or ArgumentException or FormatException or OverflowException)
        {
            return finance.Length > 0 ? new(null, finance) :
                new("Instance illisible. Vérifiez le format du fichier et les valeurs renseignées.", []);
        }
    }
    private static IEnumerable<ValidationMessage> CheckRecoveryYields(System.Xml.Linq.XElement root)
    {
        var streams = root.Element("closedLoopReturnStreams")?.Elements("closedLoopReturnStream") ?? [];
        var position = 0;
        foreach (var stream in streams)
        {
            if (stream.Attribute("recoveryYield") is { } attribute && !IsRecoveryYieldValid(attribute.Value))
                yield return new(true, "Erreur", "RET-RENDEMENT",
                    $"instance.closedLoopReturnStreams[{position}].recoveryYield",
                    "Le rendement de récupération doit être strictement supérieur à 0 et inférieur ou égal à 1.");
            position++;
        }
    }

    private static bool IsRecoveryYieldValid(string value)
    {
        try
        {
            _ = new LotSizingDataModel.Instance.ClosedLoop.ClosedLoopReturnStream { RecoveryYield = XmlConvert.ToDouble(value) };
            return true;
        }
        catch (Exception error) when (error is FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static ValidationReport ValidateInstance(LotSizingInstance instance, System.Xml.Linq.XElement? root = null)
    {
        var model = new InstanceModelChecker().Check(instance);
        var messages = model.Diagnostics.Select(d => new ValidationMessage(
            d.IsBlocking, d.IsBlocking ? "Erreur" : "Avertissement", d.Code, d.Path, d.Message) { FromModel = true }).ToList();

        messages.AddRange(LotSizingInstanceValidator.Validate(instance).Select(
            message => new ValidationMessage(true, "Erreur", "",
                message == "The instance modification date precedes its creation date." ? "instance.modifiedAtUtc" : "",
                message) { FromModel = true }));
        messages.AddRange(LotSizingInstanceValidator.GetWarnings(instance).Select(
            message => new ValidationMessage(false, "Avertissement", "", "", message) { FromModel = true }));
        if (instance.HasClosedLoopReturnStreams)
        {
            try
            {
                instance.EnsureClosedLoopValid();
            }
            catch (InvalidOperationException error)
            {
                messages.Add(new ValidationMessage(true, "Erreur", "RET", "instance.closedLoopReturnStreams", error.Message) { FromModel = true });
            }
        }
        if (root is not null)
        {
            messages.AddRange(FinanceDiagnostics.Check(root));
            messages.AddRange(TransportFleet.Validate(root));
            if (root.Element("supplyChain") is { } chain)
                messages.AddRange(CheckProductionHorizon(chain));
        }
        return new(null, messages.AsReadOnly());
    }

    private static IEnumerable<ValidationMessage> CheckProductionHorizon(System.Xml.Linq.XElement chain)
    {
        if (GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon || horizon < 1)
            yield break;

        var routes = GuidedSupplyNetwork.Records(chain, "productionRoutings").ToArray();
        for (var index = 0; index < routes.Length; index++)
        {
            if (GuidedSupplyNetwork.Id(routes[index], "leadTime") is not int delay || delay < horizon)
                continue;

            yield return new(false, "Avertissement", "GEN-PROD-HORIZON",
                $"instance.supplyChain.productionRoutings[{index}].leadTime",
                $"Avec un délai de fabrication de {delay} période(s) et un horizon de {horizon}, une fabrication lancée dans l’horizon ne peut pas s’y terminer.");
        }
    }
}

public sealed record ValidationMessage(bool IsBlocking, string Severity, string Code, string Path, string Message)
{
    public bool FromModel { get; init; }

        public string Description => Code switch
        {
            "INV001" => "L’article référencé par ce stock est introuvable.",
            "INV002" => "Un stock existe déjà pour cet article dans cet entrepôt.",
            "INV003" => "Le stock initial doit être un nombre fini, positif ou nul.",
            "INV004" => "Une règle de bilan de stock est requise.",
            "INV005" => "Les contraintes et les coûts de ce stock sont incompatibles.",
            "INV006" => "Renseignez une capacité pour ce stock ou son entrepôt avant de définir une consommation ou un temps de réglage.",
            "REF001" => "Renseignez un entrepôt.",
            "REF002" => "L’identifiant de l’entrepôt doit être strictement positif.",
            "REF003" => "L’entrepôt référencé est introuvable.",
            "DEM001" => "L’article indiqué n’existe pas dans la liste des articles.",
            "DEM002" => "Le centre de distribution indiqué n’existe pas.",
            "DEM003" => "Une demande existe déjà pour cet article et ce centre.",
            "DEM004" => "Les quantités doivent être finies et positives ou nulles.",
            "DEM005" => "Le nombre de valeurs de demande doit correspondre à l’horizon.",
            "SC001" => "L’horizon de planification doit être supérieur à zéro.",
            "SC002" => "L’instance doit contenir au moins un article.",
            "PRD001" => "L’article de ce paramètre de production est introuvable.",
            "PRD002" => "Choisissez le poste de charge de ce paramètre de production.",
            "PRD003" => "Un paramètre de production existe déjà pour cet article et ce poste.",
            "PRD004" => "Le poste de charge référencé est introuvable. Choisissez un poste existant.",
            "SRC001" => "L’article de cet approvisionnement est introuvable.",
            "SRC002" => "Le centre de distribution référencé est introuvable.",
            "SRC003" => "Cet approvisionnement existe déjà.",
            "SRC004" => "L’article doit être stocké dans l’entrepôt sélectionné pour cet approvisionnement.",
            "SUP001" => "Le fournisseur référencé est introuvable.",
            "SUP002" => "L’article de cette livraison est introuvable.",
            "SUP003" => "Cette livraison fournisseur existe déjà.",
            "SUP004" => "Le délai de livraison doit être positif ou nul.",
            "SUP005" => "L’article doit être stocké dans l’entrepôt destinataire de la livraison.",
            "SUP006" => "Le nombre de prix d’achat doit correspondre à l’horizon.",
            "TRN002" => "Choisissez deux entrepôts différents pour l’origine et la destination.",
            "TRN003" => "Le délai de transport doit être positif ou nul.",
            "TRN004" => "Une liaison existe déjà entre ces entrepôts dans ce sens.",
            "TRN005" => "La référence de cette liaison est invalide ou déjà utilisée.",
            "TRN006" => "La liaison ou le moyen de transport de cette affectation est introuvable.",
            "TRN007" => "Ce moyen est déjà affecté à cette liaison.",
            "FLEET001" => "Le nombre de véhicules et la capacité par véhicule doivent être strictement positifs.",
            "FLEET002" => "Utilisez des entrepôts existants et distincts pour la répartition initiale.",
            "FLEET003" => "Le total de la répartition initiale doit être égal au nombre de véhicules de la flotte.",
            "FLEET004" => "Chaque trajet à vide doit relier deux entrepôts distincts et existants, avoir une durée positive et un coût positif ou nul s’il est renseigné. Chaque sens doit être unique.",
            "TRN008" => "La version du format de transport n’est pas prise en charge.",
            "PRODUCTION_SETUP_FAMILY.WORK_CENTER_NOT_FOUND" => "Le poste de charge de cette famille de préparation est introuvable.",
            "PRODUCTION_SETUP_FAMILY.NO_MEMBER_ROUTING" => "Un article de la famille n’a pas de gamme utilisant ce poste de charge.",
            "PRODUCTION_SETUP_FAMILY.EMPTY" => "Ajoutez au moins un article à cette famille de préparation.",
            _ => Message switch
            {
                "No source information has been recorded for the instance." => "La source des données n’est pas renseignée.",
                "The instance modification date precedes its creation date." => "La date de dernière modification précède la date de création.",
                "The instance does not have a human-readable name." => "L’instance ne possède pas de nom.",
                _ => !FromModel ? Message : IsBlocking
                    ? "Une donnée ne respecte pas les règles du modèle. Vérifiez le champ ou la rubrique indiquée."
                    : "Vérifiez les données de la rubrique indiquée."
            }
        };

    public string Display => string.Join(" · ",
        new[] { Severity, Code, Path, Description }.Where(value => value.Length > 0));
}

public sealed record ValidationReport(string? InputError, IReadOnlyList<ValidationMessage> Messages)
{
    public bool IsValid => InputError is null && Messages.All(message => !message.IsBlocking);
}


