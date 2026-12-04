using System.Text.RegularExpressions;
using LotSizing.Validation;

namespace LotSizing.Desktop;

internal static class UiDiagnostics
{
    private static readonly IReadOnlyDictionary<string, (string English, string German, string Italian)> ModelDiagnostics =
        new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
        {
            ["INV001"] = ("The item referenced by this inventory record was not found.", "Der Artikel dieses Bestandsdatensatzes wurde nicht gefunden.", "L’articolo di questa giacenza non è stato trovato."),
            ["INV002"] = ("An inventory record already exists for this item and warehouse.", "Für diesen Artikel und dieses Lager gibt es bereits einen Bestand.", "Esiste già una giacenza per questo articolo e magazzino."),
            ["INV003"] = ("Opening inventory must be a finite, nonnegative number.", "Der Anfangsbestand muss endlich und nichtnegativ sein.", "La scorta iniziale deve essere finita e non negativa."),
            ["INV004"] = ("Specify an inventory balance rule.", "Geben Sie eine Bestandsbilanzregel an.", "Specifica una regola di bilancio delle scorte."),
            ["INV005"] = ("The constraints and costs for this inventory record are incompatible.", "Die Nebenbedingungen und Kosten dieses Bestandsdatensatzes sind nicht miteinander vereinbar.", "I vincoli e i costi di questa giacenza sono incompatibili."),
            ["INV006"] = ("Set a capacity for this inventory record or warehouse before entering usage or setup time.", "Legen Sie eine Kapazität für den Bestand oder das Lager fest, bevor Sie Verbrauch oder Rüstzeit eingeben.", "Definisci una capacità per la giacenza o il magazzino prima di inserire il consumo o il tempo di attrezzaggio."),
            ["REF001"] = ("Specify a warehouse.", "Geben Sie ein Lager an.", "Specifica un magazzino."),
            ["REF002"] = ("The warehouse identifier must be positive.", "Die Lagerkennung muss positiv sein.", "L’identificativo del magazzino deve essere positivo."),
            ["REF003"] = ("The referenced warehouse was not found.", "Das referenzierte Lager wurde nicht gefunden.", "Il magazzino indicato non è stato trovato."),
            ["DEM001"] = ("The item is missing from the item list.", "Der Artikel fehlt in der Artikelliste.", "L’articolo non è presente nell’elenco."),
            ["DEM002"] = ("The specified distribution centre does not exist.", "Das angegebene Verteilzentrum existiert nicht.", "Il centro di distribuzione indicato non esiste."),
            ["DEM003"] = ("Demand already exists for this item and distribution centre.", "Für diesen Artikel und dieses Verteilzentrum ist bereits Bedarf erfasst.", "Esiste già una domanda per questo articolo e centro di distribuzione."),
            ["DEM004"] = ("Quantities must be finite and nonnegative.", "Mengen müssen endlich und nichtnegativ sein.", "Le quantità devono essere finite e non negative."),
            ["DEM005"] = ("Enter one demand value per period in the horizon.", "Geben Sie für jede Periode des Planungshorizonts einen Bedarfswert ein.", "Inserisci un valore di domanda per ogni periodo dell’orizzonte."),
            ["SC001"] = ("The planning horizon must be greater than zero.", "Der Planungshorizont muss größer als null sein.", "L’orizzonte di pianificazione deve essere maggiore di zero."),
            ["SC002"] = ("The instance must contain at least one item.", "Die Instanz muss mindestens einen Artikel enthalten.", "L’istanza deve contenere almeno un articolo."),
            ["PRD001"] = ("The item for this production setting was not found.", "Der Artikel dieser Fertigungseinstellung wurde nicht gefunden.", "L’articolo di questa impostazione di produzione non è stato trovato."),
            ["PRD002"] = ("Select the work centre for this production setting.", "Wählen Sie die Arbeitsstation für diese Fertigungseinstellung.", "Seleziona il centro di lavoro per questa impostazione di produzione."),
            ["PRD003"] = ("Production settings already exist for this item and work centre.", "Für diesen Artikel und diese Arbeitsstation sind bereits Fertigungseinstellungen vorhanden.", "Esistono già impostazioni di produzione per questo articolo e centro di lavoro."),
            ["PRD004"] = ("The referenced work centre was not found. Select an existing work centre.", "Die referenzierte Arbeitsstation wurde nicht gefunden. Wählen Sie eine vorhandene Arbeitsstation.", "Il centro di lavoro indicato non è stato trovato. Selezionane uno esistente."),
            ["SRC001"] = ("The item for this supply link was not found.", "Der Artikel dieser Versorgungsverbindung wurde nicht gefunden.", "L’articolo di questo collegamento di approvvigionamento non è stato trovato."),
            ["SRC002"] = ("The referenced distribution centre was not found.", "Das referenzierte Verteilzentrum wurde nicht gefunden.", "Il centro di distribuzione indicato non è stato trovato."),
            ["SRC003"] = ("This supply link already exists.", "Diese Versorgungsverbindung existiert bereits.", "Questo collegamento di approvvigionamento esiste già."),
            ["SRC004"] = ("The item must be stocked in the warehouse selected for this supply link.", "Der Artikel muss im ausgewählten Lager geführt werden.", "L’articolo deve essere stoccato nel magazzino selezionato per questo collegamento."),
            ["SUP001"] = ("The referenced supplier was not found.", "Der referenzierte Lieferant wurde nicht gefunden.", "Il fornitore indicato non è stato trovato."),
            ["SUP002"] = ("The item for this supplier delivery was not found.", "Der Artikel dieser Lieferantenlieferung wurde nicht gefunden.", "L’articolo di questa consegna non è stato trovato."),
            ["SUP003"] = ("This supplier delivery already exists.", "Diese Lieferantenlieferung existiert bereits.", "Questa consegna del fornitore esiste già."),
            ["SUP004"] = ("Delivery lead time must be nonnegative.", "Die Lieferzeit darf nicht negativ sein.", "Il tempo di consegna deve essere non negativo."),
            ["SUP005"] = ("The item must be stocked in the destination warehouse.", "Der Artikel muss im Ziellager geführt werden.", "L’articolo deve essere stoccato nel magazzino di destinazione."),
            ["SUP006"] = ("Enter one purchase price per period in the horizon.", "Geben Sie für jede Periode des Planungshorizonts einen Einkaufspreis ein.", "Inserisci un prezzo di acquisto per ogni periodo dell’orizzonte."),
            ["TRN002"] = ("Select two different warehouses for origin and destination.", "Wählen Sie unterschiedliche Lager als Ausgangs- und Zielort.", "Seleziona due magazzini diversi come origine e destinazione."),
            ["TRN003"] = ("Transport lead time must be nonnegative.", "Die Transportdauer darf nicht negativ sein.", "Il tempo di trasporto deve essere non negativo."),
            ["TRN004"] = ("A lane already connects these warehouses in this direction.", "Zwischen diesen Lagern gibt es bereits eine Verbindung in dieser Richtung.", "Esiste già un collegamento tra questi magazzini in questa direzione."),
            ["TRN005"] = ("The lane reference is invalid or already in use.", "Die Verbindungskennung ist ungültig oder wird bereits verwendet.", "Il riferimento del collegamento non è valido o è già in uso."),
            ["TRN006"] = ("The lane or transport resource for this assignment was not found.", "Die Verbindung oder das Transportmittel dieser Zuordnung wurde nicht gefunden.", "Il collegamento o il mezzo di trasporto dell’assegnazione non è stato trovato."),
            ["TRN007"] = ("This transport resource is already assigned to this lane.", "Dieses Transportmittel ist dieser Verbindung bereits zugeordnet.", "Questo mezzo è già assegnato al collegamento."),
            ["TRN008"] = ("The transport format version is unsupported.", "Die Version des Transportformats wird nicht unterstützt.", "La versione del formato di trasporto non è supportata."),
            ["PRODUCTION_SETUP_FAMILY.WORK_CENTER_NOT_FOUND"] = ("The work centre for this setup family was not found.", "Die Arbeitsstation dieser Rüstfamilie wurde nicht gefunden.", "Il centro di lavoro di questa famiglia di attrezzaggio non è stato trovato."),
            ["PRODUCTION_SETUP_FAMILY.NO_MEMBER_ROUTING"] = ("An item in the family has no routing that uses this work centre.", "Für einen Artikel der Familie gibt es keinen Arbeitsplan, der diese Arbeitsstation verwendet.", "Un articolo della famiglia non ha un ciclo che utilizza questo centro di lavoro."),
            ["PRODUCTION_SETUP_FAMILY.EMPTY"] = ("Add at least one item to this setup family.", "Fügen Sie dieser Rüstfamilie mindestens einen Artikel hinzu.", "Aggiungi almeno un articolo a questa famiglia di attrezzaggio."),
        };

    private static string Localize(string english) => UiLanguageCatalog.Translate(UiLanguage.Code, english);

    internal static string Severity(ValidationMessage message) =>
        message.IsBlocking ? UiLanguage.Text("Erreur", "Error") : UiLanguage.Text("Avertissement", "Warning");

    internal static string Describe(ValidationMessage message)
    {
        if (!UiLanguage.English)
            return message.Description;
        if (ModelDiagnostics.TryGetValue(message.Code, out var translation))
            return UiLanguage.Code switch { "de" => translation.German, "it" => translation.Italian, _ => translation.English };
        if (message.FromModel)
            return message.Code switch
            {
                "FLEET001" => Localize("The vehicle count and capacity per vehicle must be positive."),
                "FLEET002" => Localize("Use distinct existing warehouses for the initial allocation."),
                "FLEET003" => Localize("The total initial allocation must equal the fleet size."),
                "FLEET004" => Localize("Each empty movement must connect two different warehouses, have a positive duration and a nonnegative cost when specified, and appear only once."),
                _ => message.Message
            };

        var field = message.Path.Split('.').LastOrDefault() ?? "";
        var period = Regex.Match(field, @"\[(\d+)\]$");
        var label = field.Split('[')[0] switch
        {
            "fixedNetCashFlow" => Localize("Fixed net cash flow"),
            "minimumCashBalance" => Localize("Minimum cash balance"),
            "values" => Localize("Operating expenditure budget"),
            _ => ""
        };
        return message.Code switch
        {
            "RET-RENDEMENT" => UiLanguage.Text("Le rendement de récupération doit être strictement supérieur à 0 et inférieur ou égal à 1.", "Recovery yield must be greater than zero and at most one."),
            "FINANCE.FIELD" => field switch
            {
                "initialCashBalance" => Localize("Enter a finite opening cash balance."),
                "receiptDelayPeriods" => Localize("Enter a nonnegative whole number of periods for the receipt delay, compatible with the horizon."),
                _ => Localize("Enter a nonnegative whole number of periods for the disbursement delay, compatible with the horizon.")
            },
            "FINANCE.PERIOD" when period.Success =>
                string.Format(Localize(field.StartsWith("values[", StringComparison.Ordinal)
                    ? "{0} · period {1}: enter a finite, nonnegative amount."
                    : "{0} · period {1}: enter a finite amount."), label, int.Parse(period.Groups[1].Value) + 1),
            "FINANCE.LENGTH" => DescribeFinanceLength(label, message.Message),
            "GEN-PROD-HORIZON" => Localize("The manufacturing lead time does not allow production started within the planning horizon to finish within it."),
            "FLOTTE" => UiTransportPurchasingObjectiveCatalog.FleetProblem(message.Message),
            _ => Input(message.Description) ?? message.Description
        };
    }

    internal static string Metadata(string message) => message switch
    {
        "No source information has been recorded for the instance." =>
            UiLanguage.Text("La source des données n’est pas renseignée.", "The instance data source is missing."),
        "The instance modification date precedes its creation date." =>
            UiLanguage.Text("La date de dernière modification précède la date de création.", "The last modification date is earlier than the creation date."),
        "The instance does not have a human-readable name." =>
            UiLanguage.Text("L’instance ne possède pas de nom.", "The instance has no name."),
        _ => message
    };

    private static string DescribeFinanceLength(string label, string message)
    {
        var counts = Regex.Match(message, @"(?<entered>\d+)\s+valeur\(s\)\s+pour\s+(?<expected>\d+)\s+périodes");
        return counts.Success
            ? string.Format(Localize("{0}: {1} value(s) entered for {2} periods. Correct the series and apply the values."), label, counts.Groups["entered"].Value, counts.Groups["expected"].Value)
            : string.Format(Localize("{0}: enter one value for each period in the planning horizon, then apply the values."), label);
    }

    internal static string Display(ValidationMessage message) => string.Join(" · ",
        new[] { Severity(message), message.Code, message.Path, Describe(message) }.Where(value => value.Length > 0));

    internal static string? Input(string? error) => !UiLanguage.English ? error : error switch
    {
        "Saisissez ou ouvrez une instance XML." => Localize("Enter or open an XML instance."),
        "Instance illisible. Vérifiez le format du fichier et les valeurs renseignées." =>
            Localize("The instance could not be read. Check the file format and the values entered."),
        _ => error
    };
}

