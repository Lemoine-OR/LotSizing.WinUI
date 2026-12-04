namespace LotSizing.Desktop;

internal static class UiNotationXmlCatalog
{
    private static readonly IReadOnlyDictionary<string, (string German, string Italian)> Translations =
        new Dictionary<string, (string German, string Italian)>(StringComparer.Ordinal)
    {
        ["Analysing instance…"] = ("Instanz wird analysiert…", "Analisi dell’istanza in corso…"),
        ["Notation unavailable. Check the instance for data issues."] = ("Notation nicht verfügbar. Prüfen Sie die Instanz auf Datenfehler.", "Notazione non disponibile. Controlla se l’istanza contiene errori nei dati."),
        ["Official notation code. Explanation unavailable."] = ("Offizieller Notationscode. Keine Erläuterung verfügbar.", "Codice ufficiale di notazione. Spiegazione non disponibile."),
        ["Macro–micro scheduling"] = ("Makro-Mikro-Terminplanung", "Schedulazione macro-micro"),
        ["Collection and recovery"] = ("Sammlung und Rückgewinnung", "Raccolta e recupero"),
        ["Item returns are defined with a recovery warehouse, a yield and optional costs."] = ("Artikelrückläufe sind mit einem Rückgewinnungslager, einem Ertrag und optionalen Kosten definiert.", "I resi degli articoli sono definiti con un magazzino di recupero, una resa e costi facoltativi."),
        ["Mixed capacity limits by period"] = ("Gemischte Kapazitätsgrenzen je Periode", "Limiti di capacità misti per periodo"),
        ["At least one series combines capped and uncapped periods. Zero means closed."] = ("Mindestens eine Reihe enthält Perioden mit und ohne Obergrenze. Null bedeutet geschlossen.", "Almeno una serie contiene periodi con e senza limite. Zero significa chiuso."),
        ["Vehicle count, capacity per vehicle and initial allocation by site. Vehicles are tracked by site and period."] = ("Anzahl und Kapazität der Fahrzeuge sowie Anfangsverteilung nach Standort. Die Fahrzeuge werden nach Standort und Periode verfolgt.", "Numero di veicoli, capacità unitaria e assegnazione iniziale per sito. I veicoli sono monitorati per sito e periodo."),
        ["Empty movements"] = ("Leerfahrten", "Viaggi a vuoto"),
        ["Empty repositioning has a direction-specific duration and optional cost."] = ("Leerfahrten haben je Richtung eine eigene Dauer und optionale Kosten.", "Il riposizionamento a vuoto ha una durata e un costo facoltativo specifici per direzione."),
        ["Cash flow policy with an initial balance, payment delays, fixed flows and an optional minimum balance constraint."] = ("Liquiditätsregelung mit Anfangssaldo, Zahlungsfristen, festen Zahlungsströmen und optionalem Mindestsaldo.", "Politica di tesoreria con saldo iniziale, ritardi di pagamento, flussi fissi e vincolo facoltativo sul saldo minimo."),
        ["Confirmed operation order on a routing. Planning uses the routing’s overall lead time."] = ("Bestätigte Reihenfolge der Arbeitsgänge. Die Planung verwendet die Gesamtdurchlaufzeit des Arbeitsplans.", "Sequenza confermata delle operazioni del ciclo. La pianificazione usa il tempo complessivo del ciclo."),
        ["Save the current working copy before editing this other instance."] = ("Speichern Sie die aktuelle Arbeitskopie, bevor Sie diese andere Instanz bearbeiten.", "Salva la copia di lavoro corrente prima di modificare quest’altra istanza."),
        ["Edit the XML, then select Validate and apply. Guided entry will update if validation succeeds."] = ("Bearbeiten Sie das XML und wählen Sie danach Prüfen und anwenden. Nach erfolgreicher Prüfung wird die geführte Eingabe aktualisiert.", "Modifica l’XML, quindi seleziona Verifica e applica. Se la verifica riesce, l’inserimento guidato viene aggiornato."),
        ["Checking the XML before applying changes…"] = ("XML wird vor dem Anwenden der Änderungen geprüft…", "Verifica dell’XML prima di applicare le modifiche…"),
        ["The XML or instance changed while you were editing. Check the displayed version and try again."] = ("Das XML oder die Instanz wurde während der Bearbeitung geändert. Prüfen Sie die angezeigte Version und versuchen Sie es erneut.", "L’XML o l’istanza è cambiata durante la modifica. Controlla la versione visualizzata e riprova."),
        ["Fix the blocking errors before applying the XML."] = ("Beheben Sie die blockierenden Fehler, bevor Sie das XML anwenden.", "Correggi gli errori bloccanti prima di applicare l’XML."),
        ["XML applied to the working copy."] = ("XML auf die Arbeitskopie angewendet.", "XML applicato alla copia di lavoro."),
        ["XML applied. Select Validate to see {0} warning(s)."] = ("XML angewendet. Wählen Sie Prüfen, um die Hinweise anzuzeigen ({0}).", "XML applicato. Seleziona Verifica per visualizzare gli avvisi ({0})."),
        ["Unable to apply the XML. {0}"] = ("XML konnte nicht angewendet werden. {0}", "Impossibile applicare l’XML. {0}"),
        ["Invalid XML at line {0}, column {1}. {2}"] = ("Ungültiges XML in Zeile {0}, Spalte {1}. {2}", "XML non valido alla riga {0}, colonna {1}. {2}"),
        ["Invalid instance format. {0}"] = ("Ungültiges Instanzformat. {0}", "Formato dell’istanza non valido. {0}"),
        ["Instance notation"] = ("Instanznotation", "Notazione dell’istanza"),
        ["Network"] = ("Netzwerk", "Rete"),
        ["Closed loop"] = ("Geschlossener Kreislauf", "Ciclo chiuso"),
        ["Forward flows"] = ("Vorwärtsflüsse", "Flussi diretti"),
        ["Reverse flows"] = ("Rückflüsse", "Flussi inversi"),
        ["Serial network"] = ("Serielles Netzwerk", "Rete in serie"),
        ["Converging network"] = ("Konvergierendes Netzwerk", "Rete convergente"),
        ["Diverging network"] = ("Divergierendes Netzwerk", "Rete divergente"),
        ["Tree network"] = ("Baumförmiges Netzwerk", "Rete ad albero"),
        ["General network"] = ("Allgemeines Netzwerk", "Rete generale"),
        ["Independent sites"] = ("Unabhängige Standorte", "Siti indipendenti"),
        ["Undetermined topology"] = ("Unbestimmte Topologie", "Topologia indeterminata"),
        ["Cycles"] = ("Zyklen", "Cicli"),
        ["Multiple sources"] = ("Mehrere Bezugsquellen", "Fonti multiple"),
        ["Transshipment"] = ("Umschlag", "Trasbordo"),
        ["Setup cost"] = ("Rüstkosten", "Costo di attrezzaggio"),
        ["Holding cost"] = ("Lagerhaltungskosten", "Costo di giacenza"),
        ["Production cost"] = ("Produktionskosten", "Costo di produzione"),
        ["Production capacity"] = ("Produktionskapazität", "Capacità di produzione"),
        ["Minimum lot size"] = ("Mindestlosgröße", "Dimensione minima del lotto"),
        ["Maximum lot size"] = ("Höchstlosgröße", "Dimensione massima del lotto"),
        ["zero throughout the horizon"] = ("im gesamten Horizont null", "nullo lungo tutto l’orizzonte"),
        ["constant throughout the horizon"] = ("im gesamten Horizont konstant", "costante lungo tutto l’orizzonte"),
        ["non-increasing"] = ("nicht zunehmend", "non crescente"),
        ["non-decreasing"] = ("nicht abnehmend", "non decrescente"),
        ["general time pattern"] = ("allgemeiner Zeitverlauf", "andamento temporale generico"),
        ["Single item"] = ("Ein einzelner Artikel", "Un solo articolo"),
        ["Multiple items"] = ("Mehrere Artikel", "Più articoli"),
        ["Undetermined item count"] = ("Unbestimmte Artikelanzahl", "Numero di articoli indeterminato"),
        ["Single-level item structure"] = ("Einstufige Artikelstruktur", "Struttura a un livello"),
        ["Independent items"] = ("Unabhängige Artikel", "Articoli indipendenti"),
        ["Serial item structure"] = ("Serielle Artikelstruktur", "Struttura in serie"),
        ["Assembly item structure"] = ("Montagestruktur", "Struttura di assemblaggio"),
        ["Arborescent item structure"] = ("Baumförmige Artikelstruktur", "Struttura ad albero"),
        ["General item structure"] = ("Allgemeine Artikelstruktur", "Struttura generica"),
        ["Undetermined multilevel item structure"] = ("Unbestimmte mehrstufige Artikelstruktur", "Struttura multilivello indeterminata"),
        ["Undetermined number of levels"] = ("Unbestimmte Ebenenzahl", "Numero di livelli indeterminato"),
        ["No features detected"] = ("Keine Merkmale erkannt", "Nessuna caratteristica rilevata"),
        ["Deterministic demand"] = ("Deterministische Nachfrage", "Domanda deterministica"),
        ["Time-varying demand"] = ("Zeitabhängige Nachfrage", "Domanda variabile nel tempo"),
        ["Uncapacitated production"] = ("Produktion ohne Kapazitätsgrenze", "Produzione senza limite di capacità"),
        ["Shared production capacity"] = ("Gemeinsame Produktionskapazität", "Capacità di produzione condivisa"),
        ["Time-varying production capacity"] = ("Zeitabhängige Produktionskapazität", "Capacità di produzione variabile nel tempo"),
        ["Transport capacity"] = ("Transportkapazität", "Capacità di trasporto"),
        ["Warehouse capacity"] = ("Lagerkapazität", "Capacità di magazzino"),
        ["Production lead time"] = ("Produktionsdurchlaufzeit", "Tempo di produzione"),
        ["Lot size multiple"] = ("Losgrößenvielfaches", "Multiplo della dimensione del lotto"),
        ["Additional production capacity"] = ("Zusätzliche Produktionskapazität", "Capacità di produzione aggiuntiva"),
        ["Additional warehouse capacity"] = ("Zusätzliche Lagerkapazität", "Capacità di magazzino aggiuntiva"),
        ["Additional transport capacity"] = ("Zusätzliche Transportkapazität", "Capacità di trasporto aggiuntiva"),
        ["Initial inventory"] = ("Anfangsbestand", "Scorta iniziale"),
        ["Safety stock"] = ("Sicherheitsbestand", "Scorta di sicurezza"),
        ["Backlogging"] = ("Nachfragerückstand", "Domanda arretrata"),
        ["Lost sales"] = ("Entgangene Verkäufe", "Vendite perse"),
        ["Supplier lead time"] = ("Lieferzeit des Lieferanten", "Tempo di consegna del fornitore"),
        ["Transportation"] = ("Transport", "Trasporto"),
        ["Transport lead time"] = ("Transportdauer", "Tempo di trasporto"),
        ["Physical fleet shared by assigned lanes"] = ("Gemeinsame Fahrzeugflotte für die zugewiesenen Verbindungen", "Flotta fisica condivisa tra i collegamenti assegnati"),
        ["Directional empty trips with their own travel time"] = ("Richtungsgebundene Leerfahrten mit eigener Fahrtdauer", "Viaggi a vuoto orientati con durata propria"),
        ["Per-vehicle cost specified for an empty trip"] = ("Angegebene Kosten je Fahrzeug für eine Leerfahrt", "Costo per veicolo indicato per un viaggio a vuoto"),
        ["Cash flow policy including payment delays"] = ("Liquiditätsregelung mit Zahlungsfristen", "Politica di tesoreria con ritardi di pagamento"),
        ["Minimum cash balance enforcement enabled"] = ("Mindestliquidität wird erzwungen", "Saldo minimo di cassa vincolante"),
        ["Return collection and recovery"] = ("Sammlung und Rückgewinnung von Rückläufen", "Raccolta e recupero dei resi"),
        ["Capacity series with capped and uncapped periods"] = ("Kapazitätsreihe mit Perioden mit und ohne Obergrenze", "Serie di capacità con periodi con e senza limite"),
        ["Confirmed order on at least one multi-operation routing"] = ("Bestätigte Reihenfolge bei mindestens einem Arbeitsplan mit mehreren Arbeitsgängen", "Sequenza confermata in almeno un ciclo con più operazioni"),
        ["Periodic operating expenditure budget"] = ("Periodenbudget für Betriebsausgaben", "Budget periodico delle spese operative"),
        ["Integrated scheduling"] = ("Integrierte Terminplanung", "Schedulazione integrata"),
        ["Big-bucket scheduling"] = ("Terminplanung in großen Perioden", "Schedulazione a periodi grandi"),
        ["Small-bucket scheduling"] = ("Terminplanung in kleinen Perioden", "Schedulazione a periodi piccoli"),
        ["Initial setup state"] = ("Anfänglicher Rüstzustand", "Stato iniziale di attrezzaggio"),
        ["Setup carryover"] = ("Übernahme des Rüstzustands", "Mantenimento dell’attrezzaggio"),
        ["Sequence-dependent changeover time"] = ("Reihenfolgeabhängige Umrüstzeit", "Tempo di cambio dipendente dalla sequenza"),
        ["Sequence-dependent changeover cost"] = ("Reihenfolgeabhängige Umrüstkosten", "Costo di cambio dipendente dalla sequenza"),
        ["Maximum setup count"] = ("Maximale Anzahl von Rüstvorgängen", "Numero massimo di attrezzaggi"),
        ["Single scheduling resource"] = ("Einzelne Planungsressource", "Unica risorsa di schedulazione"),
        ["Small-bucket all-or-nothing production"] = ("Produktion in kleinen Perioden nur mit voller Kapazität", "Produzione a periodi piccoli nulla o a piena capacità"),
        ["Small-bucket continuous production"] = ("Kontinuierliche Produktion in kleinen Perioden", "Produzione continua a periodi piccoli"),
        ["At most one produced item per bucket"] = ("Höchstens ein hergestellter Artikel je Periode", "Al massimo un articolo prodotto per periodo"),
        ["At most two produced items per bucket"] = ("Höchstens zwei hergestellte Artikel je Periode", "Al massimo due articoli prodotti per periodo"),
        ["At most one setup transition per bucket"] = ("Höchstens ein Rüstwechsel je Periode", "Al massimo un cambio di attrezzaggio per periodo"),
        ["Explicit microperiod grid"] = ("Explizites Mikroraster", "Griglia esplicita di microperiodi"),
        ["Variable-length microperiods"] = ("Mikroperioden mit variabler Dauer", "Microperiodi di durata variabile"),
        ["Fixed-length microperiods"] = ("Mikroperioden mit fester Dauer", "Microperiodi di durata fissa"),
        ["One item per microperiod"] = ("Ein Artikel je Mikroperiode", "Un articolo per microperiodo"),
        ["Multiple items per microperiod"] = ("Mehrere Artikel je Mikroperiode", "Più articoli per microperiodo"),
        ["Variable microperiod count"] = ("Variable Anzahl von Mikroperioden", "Numero variabile di microperiodi"),
        ["Setup carryover forbidden"] = ("Übernahme des Rüstzustands nicht erlaubt", "Mantenimento dell’attrezzaggio vietato"),
        ["Grouping constraint"] = ("Gruppierungsbedingung", "Vincolo di raggruppamento"),
        ["Production setup families"] = ("Rüstfamilien der Produktion", "Famiglie di attrezzaggio"),
        ["Production setup family times"] = ("Rüstzeiten je Produktionsfamilie", "Tempi di attrezzaggio per famiglia di produzione"),
        ["Non-speculative production and holding costs"] = ("Nicht spekulative Produktions- und Lagerhaltungskosten", "Costi di produzione e giacenza non speculativi"),
        ["Zero-or-full-capacity production"] = ("Produktion null oder mit voller Kapazität", "Produzione nulla o a piena capacità"),
        ["Economic objective"] = ("Wirtschaftliche Zielsetzung", "Obiettivo economico"),
        ["Multiple objectives"] = ("Mehrere Ziele", "Obiettivi multipli"),
        ["Financial objective"] = ("Finanzielles Ziel", "Obiettivo finanziario"),
        ["Sustainability objective"] = ("Nachhaltigkeitsziel", "Obiettivo di sostenibilità"),
        ["Service-level objective"] = ("Servicegradziel", "Obiettivo del livello di servizio"),
        ["Undetermined objective"] = ("Unbestimmtes Ziel", "Obiettivo indeterminato"),
    };

    internal static string? Translate(string code, string english)
    {
        if (Translations.TryGetValue(english, out var translation))
            return code == "de" ? translation.German : translation.Italian;

        const string profileSeparator = " · Profile ";
        var profile = english.IndexOf(profileSeparator, StringComparison.Ordinal);
        if (profile >= 0)
        {
            var family = UiLanguageCatalog.Translate(code, english[..profile]);
            var pattern = UiLanguageCatalog.Translate(code, english[(profile + profileSeparator.Length)..]);
            return code == "de" ? $"{family} · Verlauf {pattern}" : $"{family} · Profilo {pattern}";
        }

        const string echelonSuffix = " echelon(s)";
        if (english.EndsWith(echelonSuffix, StringComparison.Ordinal) &&
            int.TryParse(english.AsSpan(0, english.Length - echelonSuffix.Length), out var echelons))
            return code == "de" ? $"{echelons} Ebene(n)" : $"{echelons} livello/i";

        var networkParts = english.Split(" · ", StringSplitOptions.None);
        if (networkParts.Length > 1 && Translations.ContainsKey(networkParts[0]))
            return string.Join(" · ", networkParts.Select(part => UiLanguageCatalog.Translate(code, part)));

        return null;
    }
}
