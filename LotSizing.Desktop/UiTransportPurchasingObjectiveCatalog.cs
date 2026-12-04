using System.Globalization;
using System.Text.RegularExpressions;

namespace LotSizing.Desktop;

internal static class UiTransportPurchasingObjectiveCatalog
{
    private static readonly IReadOnlyDictionary<string, (string German, string Italian)> Translations =
        new Dictionary<string, (string German, string Italian)>(StringComparer.Ordinal)
    {
        ["Objective policy"] = ("Optimierungsrichtlinie", "Politica di ottimizzazione"),
        ["Optimisation policy"] = ("Optimierungsrichtlinie", "Politica di ottimizzazione"),
        ["Set the optimisation criteria and financial constraints for the plan."] = ("Legen Sie die Optimierungskriterien und finanziellen Grenzen des Plans fest.", "Definisci i criteri di ottimizzazione e i vincoli finanziari del piano."),
        ["Set an expenditure limit for each period."] = ("Legen Sie für jede Periode eine Ausgabengrenze fest.", "Imposta un limite di spesa per ogni periodo."),
        ["Set payment delays, fixed cash flows and the minimum balance."] = ("Legen Sie Zahlungsfristen, feste Zahlungsströme und den Mindestbestand fest.", "Imposta i ritardi di pagamento, i flussi di cassa fissi e il saldo minimo."),
        ["{0} vehicles · {1} per vehicle"] = ("{0} Fahrzeuge · {1} je Fahrzeug", "{0} veicoli · {1} per veicolo"),
        ["{0} → {1}: {2} periods"] = ("{0} → {1}: {2} Perioden", "{0} → {1}: {2} periodi"),
        ["{0} · Existing lanes and aggregate capacity are preserved."] = ("{0} · Verbindungen und Gesamtkapazität bleiben erhalten.", "{0} · I collegamenti e la capacità complessiva restano invariati."),
        ["Fleet removed · {0}"] = ("Fuhrpark entfernt · {0}", "Flotta rimossa · {0}"),
        ["{0} → {1}, travel time in periods"] = ("{0} → {1}, Fahrtdauer in Perioden", "{0} → {1}, durata del viaggio in periodi"),
        ["{0} → {1}, cost per vehicle"] = ("{0} → {1}, Kosten pro Fahrzeug", "{0} → {1}, costo per veicolo"),
        ["Fleet · {0}"] = ("Fuhrpark · {0}", "Flotta · {0}"),
        ["Enter a travel time for {0} → {1} or clear its cost."] = ("Geben Sie die Fahrtdauer für {0} → {1} an oder löschen Sie die Kosten.", "Indica la durata per {0} → {1} o cancella il costo."),
        ["Travel time for {0} → {1} must be greater than zero."] = ("Die Fahrtdauer für {0} → {1} muss größer als null sein.", "La durata per {0} → {1} deve essere maggiore di zero."),
        ["Cost for {0} → {1} must be zero or greater."] = ("Die Kosten für {0} → {1} müssen mindestens null betragen.", "Il costo per {0} → {1} deve essere maggiore o uguale a zero."),
        ["Assignment · {0}"] = ("Zuordnung · {0}", "Assegnazione · {0}"),
        ["Added · {0}"] = ("Hinzugefügt · {0}", "Aggiunto · {0}"),
        ["Resource added · {0}"] = ("Transportmittel hinzugefügt · {0}", "Mezzo aggiunto · {0}"),
        ["Resource settings · {0}"] = ("Einstellungen des Transportmittels · {0}", "Impostazioni del mezzo · {0}"),
        ["Check lane {0}"] = ("Verbindung {0} prüfen", "Verifica il collegamento {0}"),
        ["Item linked · {0}"] = ("Artikel verknüpft · {0}", "Articolo associato · {0}"),
        ["The name suggests the mode “{0}”. Change the name or select the matching mode."] = ("Der Name deutet auf die Transportart „{0}“ hin. Ändern Sie den Namen oder wählen Sie die passende Art.", "Il nome suggerisce la modalità «{0}». Cambia il nome o seleziona la modalità corrispondente."),
        ["Supplier delivery · {0}"] = ("Lieferantenlieferung · {0}", "Consegna del fornitore · {0}"),
        ["Add supplier {0}"] = ("Lieferanten {0} hinzufügen", "Aggiungi il fornitore {0}"),
        ["Configure supplier {0}"] = ("Lieferanten {0} konfigurieren", "Configura il fornitore {0}"),
        ["Remove supplier {0}"] = ("Lieferanten {0} entfernen", "Rimuovi il fornitore {0}"),
        ["This supplier is used by {0} reference(s). Remove or reassign deliveries and other references before removing it."] = ("Dieser Lieferant wird von {0} Referenz(en) verwendet. Entfernen Sie die Lieferungen und sonstigen Verweise oder ordnen Sie sie neu zu, bevor Sie den Lieferanten entfernen.", "Il fornitore è utilizzato da {0} riferimenti. Rimuovi o riassegna le consegne e gli altri riferimenti prima di rimuoverlo."),
        ["No delivery is available. Check the suppliers and stocked items."] = ("Keine Lieferung verfügbar. Prüfen Sie die Lieferanten und Lagerartikel.", "Nessuna consegna disponibile. Verifica i fornitori e gli articoli a magazzino."),
        ["1 reference"] = ("1 Referenz", "1 riferimento"),
        ["The lowest priority number comes first. The tolerance limits how far a completed objective can worsen."] = ("Die niedrigste Prioritätszahl kommt zuerst. Die Toleranz begrenzt die zulässige Verschlechterung eines bereits optimierten Ziels.", "Il numero di priorità più basso ha la precedenza. La tolleranza limita il peggioramento ammesso per un obiettivo già ottimizzato."),
        ["Assign a strictly positive weight to each execution criterion."] = ("Weisen Sie jedem Ausführungskriterium ein strikt positives Gewicht zu.", "Assegna un peso strettamente positivo a ogni criterio di esecuzione."),
        ["Advanced settings apply to Weighted sum and Priority order."] = ("Erweiterte Einstellungen gelten für die gewichtete Summe und die Prioritätsreihenfolge.", "Le impostazioni avanzate valgono per la somma ponderata e l’ordine di priorità."),
        ["The financial criterion is available after cash flow is configured."] = ("Das Finanzkriterium ist nach Einrichtung des Cashflows verfügbar.", "Il criterio finanziario è disponibile dopo aver configurato il flusso di cassa."),
        ["Unrecognized criterion"] = ("Unbekanntes Kriterium", "Criterio non riconosciuto"),
        ["No execution criteria defined."] = ("Keine Ausführungskriterien definiert.", "Nessun criterio di esecuzione definito."),
        ["Remove criteria that the current execution does not support."] = ("Entfernen Sie Kriterien, die für diese Ausführung nicht unterstützt werden.", "Rimuovi i criteri non supportati dall’esecuzione corrente."),
        ["Each execution criterion must be different."] = ("Jedes Ausführungskriterium muss eindeutig sein.", "Ogni criterio di esecuzione deve essere diverso."),
        ["Weights must be strictly positive. Priorities and tolerances must be zero or greater."] = ("Gewichte müssen strikt positiv sein. Prioritäten und Toleranzen müssen mindestens null betragen.", "I pesi devono essere strettamente positivi. Priorità e tolleranze devono essere maggiori o uguali a zero."),
        ["Assign a different execution priority to each criterion."] = ("Weisen Sie jedem Kriterium eine andere Ausführungspriorität zu.", "Assegna a ogni criterio una diversa priorità di esecuzione."),
        ["Add at least one criterion to prepare this mode for execution."] = ("Fügen Sie mindestens ein Kriterium hinzu, um diesen Modus für die Ausführung vorzubereiten.", "Aggiungi almeno un criterio per predisporre l’esecuzione in questa modalità."),
        ["Add execution settings"] = ("Ausführungseinstellungen hinzufügen", "Aggiungi le impostazioni di esecuzione"),
        ["Remove the optimization policy"] = ("Optimierungsrichtlinie entfernen", "Rimuovi la politica di ottimizzazione"),
        ["Enable at least two criteria. The weight determines each contribution. At least one weight must be positive."] = ("Aktivieren Sie mindestens zwei Kriterien. Das Gewicht bestimmt den jeweiligen Beitrag. Mindestens ein Gewicht muss positiv sein.", "Attiva almeno due criteri. Il peso determina il contributo di ciascuno. Almeno un peso deve essere positivo."),
        ["Enable at least two criteria with different priorities. The lowest priority number is handled first."] = ("Aktivieren Sie mindestens zwei Kriterien mit verschiedenen Prioritäten. Die niedrigste Prioritätszahl wird zuerst behandelt.", "Attiva almeno due criteri con priorità diverse. Il numero di priorità più basso viene elaborato per primo."),
        ["Enable one criterion."] = ("Aktivieren Sie ein Kriterium.", "Attiva un criterio."),
        ["Undefined criterion"] = ("Nicht definiertes Kriterium", "Criterio non definito"),
        ["Add a criterion to get started."] = ("Fügen Sie zunächst ein Kriterium hinzu.", "Aggiungi un criterio per iniziare."),
        ["Enable at least one criterion."] = ("Aktivieren Sie mindestens ein Kriterium.", "Attiva almeno un criterio."),
        ["Remove or replace the undefined criterion."] = ("Entfernen oder ersetzen Sie das nicht definierte Kriterium.", "Rimuovi o sostituisci il criterio non definito."),
        ["Each enabled criterion must be different."] = ("Jedes aktivierte Kriterium muss eindeutig sein.", "Ogni criterio attivo deve essere diverso."),
        ["Enter valid weights and priorities."] = ("Geben Sie gültige Gewichte und Prioritäten ein.", "Inserisci pesi e priorità validi."),
        ["A single objective requires exactly one enabled criterion."] = ("Ein Einzelziel erfordert genau ein aktives Kriterium.", "Un obiettivo singolo richiede esattamente un criterio attivo."),
        ["Enable at least two criteria for this mode."] = ("Aktivieren Sie mindestens zwei Kriterien für diesen Modus.", "Attiva almeno due criteri per questa modalità."),
        ["At least one weight must be positive."] = ("Mindestens ein Gewicht muss positiv sein.", "Almeno un peso deve essere positivo."),
        ["Assign a different priority to each enabled criterion."] = ("Weisen Sie jedem aktiven Kriterium eine andere Priorität zu.", "Assegna una priorità diversa a ogni criterio attivo."),
        ["The initial allocation contains {0} vehicles out of {1}."] = ("Die Anfangsverteilung enthält {0} von {1} Fahrzeugen.", "L’assegnazione iniziale contiene {0} veicoli su {1}."),
        ["The instance data source is missing."] = ("Die Datenquelle der Instanz fehlt.", "Manca la fonte dei dati dell’istanza."),
        ["The last modification date is earlier than the creation date."] = ("Das Datum der letzten Änderung liegt vor dem Erstellungsdatum.", "La data dell’ultima modifica precede la data di creazione."),
        ["The instance has no name."] = ("Die Instanz hat keinen Namen.", "L’istanza non ha un nome."),
        ["Check the data in the indicated section."] = ("Prüfen Sie die Daten im angegebenen Abschnitt.", "Verifica i dati nella sezione indicata."),
        ["A value does not meet the model rules. Check the indicated field or section."] = ("Ein Wert entspricht nicht den Modellregeln. Prüfen Sie das angegebene Feld oder den Abschnitt.", "Un valore non rispetta le regole del modello. Verifica il campo o la sezione indicata."),
        ["The optimization policy is invalid. Check its criteria, weights and priorities."] = ("Die Optimierungsrichtlinie ist ungültig. Prüfen Sie ihre Kriterien, Gewichte und Prioritäten.", "La politica di ottimizzazione non è valida. Controlla criteri, pesi e priorità."),
        ["Horizon (number of periods)"] = ("Horizont (Anzahl der Perioden)", "Orizzonte (numero di periodi)"),
        ["Step 1 of 4 · Name your instance and set the number of periods."] = ("Schritt 1 von 4 · Benennen Sie die Instanz und legen Sie die Periodenzahl fest.", "Passaggio 1 di 4 · Dai un nome all’istanza e imposta il numero di periodi."),
        ["Step 2 of 4 · Enter the finished or intermediate items."] = ("Schritt 2 von 4 · Erfassen Sie die End- und Zwischenprodukte.", "Passaggio 2 di 4 · Inserisci gli articoli finiti o intermedi."),
        ["Step 3 of 4 · Add the destinations that have demand."] = ("Schritt 3 von 4 · Fügen Sie die Bedarfsstandorte hinzu.", "Passaggio 3 di 4 · Aggiungi le destinazioni con domanda."),
        ["Step 4 of 4 · Select a distribution centre and enter its demands."] = ("Schritt 4 von 4 · Wählen Sie ein Verteilzentrum aus und erfassen Sie dessen Bedarf.", "Passaggio 4 di 4 · Seleziona un centro di distribuzione e inserisci la sua domanda."),
        ["{0} · Centre {1}"] = ("{0} · Zentrum {1}", "{0} · Centro {1}"),
        ["Centre references to fix"] = ("Zu korrigierende Zentrumsverweise", "Riferimenti al centro da correggere"),
        ["Add a distribution centre in the Centres step first."] = ("Fügen Sie zuerst im Schritt Zentren ein Verteilzentrum hinzu.", "Aggiungi prima un centro di distribuzione nel passaggio Centri."),
        ["Link these demands to an existing centre."] = ("Ordnen Sie diesen Bedarf einem bestehenden Zentrum zu.", "Associa queste domande a un centro esistente."),
        ["Showing the demands for the selected centre."] = ("Angezeigt wird der Bedarf des ausgewählten Zentrums.", "Sono visualizzate le domande del centro selezionato."),
        ["Remove this row"] = ("Diese Zeile entfernen", "Rimuovi questa riga"),
        ["Name or identifier"] = ("Name oder Kennung", "Nome o identificativo"),
        ["Data changed. Run validation again."] = ("Daten geändert. Führen Sie die Prüfung erneut aus.", "Dati modificati. Ripeti la convalida."),
        ["The guided entry validation limit was exceeded."] = ("Die Prüfgrenze für die geführte Eingabe wurde überschritten.", "È stato superato il limite di convalida dell’immissione guidata."),
        ["{0} field(s) to correct."] = ("{0} Feld(er) zu korrigieren.", "{0} campi da correggere."),
        ["The entered data has blocking errors."] = ("Die eingegebenen Daten enthalten blockierende Fehler.", "I dati inseriti contengono errori bloccanti."),
        ["Enter a horizon greater than zero."] = ("Geben Sie einen Horizont größer als null ein.", "Inserisci un orizzonte maggiore di zero."),
        ["Too much data for this screen. Reduce the number of periods or rows."] = ("Zu viele Daten für diese Ansicht. Reduzieren Sie die Anzahl der Perioden oder Zeilen.", "Troppi dati per questa schermata. Riduci il numero di periodi o righe."),
        ["Enter a nonnegative whole level."] = ("Geben Sie eine nichtnegative ganzzahlige Stufe ein.", "Inserisci un livello intero non negativo."),
        ["Enter a whole number greater than zero."] = ("Geben Sie eine ganze Zahl größer als null ein.", "Inserisci un numero intero maggiore di zero."),
        ["Enter a period starting at 1."] = ("Geben Sie eine Periode ab 1 ein.", "Inserisci un periodo a partire da 1."),
        ["Item {0} was not found in the entered data."] = ("Artikel {0} wurde in den eingegebenen Daten nicht gefunden.", "L’articolo {0} non è presente nei dati inseriti."),
        ["Centre {0} was not found in the entered data."] = ("Zentrum {0} wurde in den eingegebenen Daten nicht gefunden.", "Il centro {0} non è presente nei dati inseriti."),
        ["The period exceeds the horizon ({0})."] = ("Die Periode überschreitet den Horizont ({0}).", "Il periodo supera l’orizzonte ({0})."),
        ["Enter a finite, nonnegative quantity."] = ("Geben Sie eine endliche, nichtnegative Menge ein.", "Inserisci una quantità finita e non negativa."),
        ["This period already exists for this item and centre."] = ("Diese Periode ist für diesen Artikel und dieses Zentrum bereits erfasst.", "Questo periodo è già presente per questo articolo e centro."),
        ["This period is entered more than once."] = ("Diese Periode wurde mehrfach erfasst.", "Questo periodo è stato inserito più volte."),
        ["This identifier is already in use in this section."] = ("Diese Kennung wird in diesem Abschnitt bereits verwendet.", "Questo identificativo è già utilizzato in questa sezione."),
        ["Enter a name."] = ("Geben Sie einen Namen ein.", "Inserisci un nome."),
        ["The instance has no source information."] = ("Für die Instanz sind keine Quelldaten angegeben.", "L’istanza non contiene informazioni sulla fonte."),
        ["Change optimization policy"] = ("Optimierungsrichtlinie ändern", "Modifica la politica di ottimizzazione"),
        ["No blocking errors."] = ("Keine blockierenden Fehler.", "Nessun errore bloccante."),
        ["Identifier"] = ("Kennung", "Identificativo"),
        ["Name"] = ("Name", "Nome"),
        ["Identity and horizon"] = ("Identität und Planungshorizont", "Identità e orizzonte"),
        ["BOM level"] = ("Stücklistenstufe", "Livello di distinta base"),
        ["Centre"] = ("Zentrum", "Centro"),
    };

    internal static bool TryTranslate(string code, string english, out string translation)
    {
        translation = english;
        if (code is not ("de" or "it") || !Translations.TryGetValue(english, out var pair))
            return false;
        translation = code == "de" ? pair.German : pair.Italian;
        return true;
    }

    internal static string Format(string french, string english, params object?[] values) =>
        string.Format(CultureInfo.CurrentUICulture, UiLanguage.Text(french, english), values);

    internal static string FleetProblem(string message)
    {
        if (UiLanguage.Code == "fr")
            return message;
        var allocation = Regex.Match(message, @"^La répartition initiale totalise (\d+) véhicule\(s\) sur (\d+)\.$");
        if (allocation.Success)
            return Format("La répartition initiale totalise {0} véhicule(s) sur {1}.",
                "The initial allocation contains {0} vehicles out of {1}.", allocation.Groups[1].Value, allocation.Groups[2].Value);
        return message switch
        {
            "Renseignez un nombre de véhicules et une capacité unitaire strictement positifs." =>
                UiLanguage.Text(message, "Enter a positive number of vehicles and a positive capacity per vehicle."),
            "La répartition initiale doit utiliser des entrepôts existants, une seule fois par entrepôt." =>
                UiLanguage.Text(message, "The initial allocation must use existing warehouses, each listed once."),
            "Chaque déplacement à vide doit relier deux entrepôts distincts, avec une durée positive et sans doublon." =>
                UiLanguage.Text(message, "Each empty trip must connect two different warehouses, with a positive travel time and no duplicates."),
            "Le coût par véhicule d’un trajet à vide doit être positif ou nul." =>
                UiLanguage.Text(message, "The cost per vehicle of an empty trip must be nonnegative."),
            "Les données de flotte sont illisibles." => UiLanguage.Text(message, "Fleet data cannot be read."),
            _ => message
        };
    }
}

