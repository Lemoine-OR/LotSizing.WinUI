using System.Globalization;
using System.Text.RegularExpressions;

namespace LotSizing.Desktop;

internal static class UiDataEntryFeedbackCatalog
{
    private static readonly IReadOnlyDictionary<string, (string German, string Italian)> Translations =
        new Dictionary<string, (string German, string Italian)>(StringComparer.Ordinal)
        {
            ["Excel errors · cells ignored"] = ("Excel-Fehler · Zellen ignoriert", "Errori Excel · celle ignorate"),
            ["Valid changes"] = ("Gültige Änderungen", "Modifiche valide"),
            ["Open the centre and horizon matching the workbook."] = ("Öffnen Sie das zum Arbeitsbuch passende Zentrum und den passenden Horizont.", "Apri il centro e l’orizzonte corrispondenti alla cartella di lavoro."),
            ["A series is incomplete. Also select the missing periods before the selected ones."] = ("Eine Reihe ist unvollständig. Wählen Sie auch die fehlenden Perioden vor den ausgewählten aus.", "Una serie è incompleta. Seleziona anche i periodi mancanti precedenti a quelli selezionati."),
            ["No valid changes to apply."] = ("Keine gültigen Änderungen zum Übernehmen.", "Nessuna modifica valida da applicare."),
            ["Only selected quantities will be applied. Invalid cells keep their current values."] = ("Nur ausgewählte Mengen werden übernommen. Ungültige Zellen behalten ihren aktuellen Wert.", "Saranno applicate solo le quantità selezionate. Le celle non valide mantengono il valore attuale."),
            ["Demand quantities (units). Select a period and paste an Excel column with Ctrl+V."] = ("Bedarfsmengen (Einheiten). Wählen Sie eine Periode und fügen Sie mit Strg+V eine Excel-Spalte ein.", "Quantità richieste (unità). Seleziona un periodo e incolla una colonna Excel con Ctrl+V."),
            ["Edit quantities by period"] = ("Mengen je Periode bearbeiten", "Modifica le quantità per periodo"),
            ["No edited or invalid period."] = ("Keine geänderte oder ungültige Periode.", "Nessun periodo modificato o non valido."),
            ["Missing"] = ("Fehlt", "Mancante"),
            ["Enter a nonnegative number."] = ("Geben Sie eine nichtnegative Zahl ein.", "Inserisci un numero non negativo."),
            ["Copy a single column of quantities from Excel."] = ("Kopieren Sie eine einzelne Mengenspalte aus Excel.", "Copia una sola colonna di quantità da Excel."),
            ["Could not read the clipboard. Copy the Excel column again."] = ("Die Zwischenablage konnte nicht gelesen werden. Kopieren Sie die Excel-Spalte erneut.", "Impossibile leggere gli appunti. Copia di nuovo la colonna Excel."),
            ["No changes selected."] = ("Keine Änderungen ausgewählt.", "Nessuna modifica selezionata."),
            ["1 change selected."] = ("1 Änderung ausgewählt.", "1 modifica selezionata."),
            ["The workbook quantities were applied. Press Ctrl+Z to undo the import."] = ("Die Mengen aus der Arbeitsmappe wurden übernommen. Strg+Z macht den Import rückgängig.", "Le quantità della cartella sono state applicate. Premi Ctrl+Z per annullare l’importazione."),
            ["Invalid values were copied as empty cells."] = ("Ungültige Werte wurden als leere Zellen kopiert.", "I valori non validi sono stati copiati come celle vuote."),
            ["Each row of the Excel block must have the same number of columns."] = ("Jede Zeile des Excel-Blocks muss gleich viele Spalten enthalten.", "Ogni riga del blocco Excel deve avere lo stesso numero di colonne."),
            ["The block extends beyond this centre’s grid. No quantities were changed."] = ("Der Block überschreitet die Tabelle dieses Zentrums. Es wurden keine Mengen geändert.", "Il blocco esce dalla griglia del centro. Nessuna quantità è stata modificata."),
            ["Could not read the clipboard. Copy the Excel block again."] = ("Die Zwischenablage konnte nicht gelesen werden. Kopieren Sie den Excel-Block erneut.", "Impossibile leggere gli appunti. Copia di nuovo il blocco Excel."),
            ["Level 0 item without positive demand."] = ("Artikel der Ebene 0 ohne positiven Bedarf.", "Articolo di livello 0 senza domanda positiva."),
            ["View the issue and add demand"] = ("Auffälligkeit prüfen und Bedarf hinzufügen", "Visualizza l’anomalia e aggiungi domanda"),
            ["Duplicate series and invalid or out-of-horizon values are excluded from the chart."] = ("Doppelte Reihen sowie ungültige Werte oder Werte außerhalb des Horizonts werden nicht dargestellt.", "Le serie duplicate e i valori non validi o fuori orizzonte sono esclusi dal grafico."),
            ["Add routing"] = ("Arbeitsplan hinzufügen", "Aggiungi ciclo di produzione"),
            ["The clipboard contains no quantities to paste."] = ("Die Zwischenablage enthält keine Mengen zum Einfügen.", "Gli appunti non contengono quantità da incollare."),
            ["Capacity"] = ("Kapazität", "Capacità"),
            ["Save"] = ("Speichern", "Salva"),
            ["Unlimited work centre capacity throughout the horizon."] = ("Unbegrenzte Arbeitsplatzkapazität im gesamten Horizont.", "Capacità illimitata del centro di lavoro per tutto l’orizzonte."),
            ["Blank: unlimited (∞) · 0: work centre closed."] = ("Leer: unbegrenzt (∞) · 0: Arbeitsplatz geschlossen.", "Vuoto: illimitata (∞) · 0: centro di lavoro chiuso."),
            ["The imported series does not match the horizon or contains duplicates. Check the resource settings."] = ("Die importierte Reihe passt nicht zum Horizont oder enthält Duplikate. Prüfen Sie die Ressourceneinstellungen.", "La serie importata non corrisponde all’orizzonte o contiene duplicati. Verifica le impostazioni della risorsa."),
            ["Clear selection"] = ("Auswahl aufheben", "Cancella selezione"),
            ["Sites and resources  /  Plants"] = ("Standorte und Ressourcen  /  Werke", "Siti e risorse  /  Stabilimenti"),
            ["empty"] = ("leer", "vuoto"),
            ["Excel preview · {0}"] = ("Excel-Vorschau · {0}", "Anteprima Excel · {0}"),
            ["Paste rejected ({0} invalid value(s)): {1}{2}. No quantities were changed."] = ("Einfügen abgelehnt ({0} ungültige Werte): {1}{2}. Es wurden keine Mengen geändert.", "Incolla rifiutato ({0} valori non validi): {1}{2}. Nessuna quantità è stata modificata."),
            ["{0} changes selected."] = ("{0} Änderungen ausgewählt.", "{0} modifiche selezionate."),
            [" Valid values deselected: {0}."] = (" Gültige Werte abgewählt: {0}.", " Valori validi deselezionati: {0}."),
            ["Correct the invalid entry starting at period {0}."] = ("Korrigieren Sie die ungültige Eingabe ab Periode {0}.", "Correggi l’inserimento non valido a partire dal periodo {0}."),
            [" Invalid pasted values: {0}, starting at period {1}. Original quantities are retained."] = (" Ungültige eingefügte Werte: {0}, ab Periode {1}. Die ursprünglichen Mengen bleiben erhalten.", " Valori incollati non validi: {0}, a partire dal periodo {1}. Le quantità originali vengono conservate."),
            ["Remove the declaration for {0}?"] = ("Deklaration für {0} entfernen?", "Rimuovere la dichiarazione di {0}?"),
            ["The declaration will be removed from {0}. The item stays in the catalogue. Press Ctrl+Z to undo."] = ("Die Deklaration wird aus {0} entfernt. Der Artikel bleibt im Katalog. Strg+Z macht den Vorgang rückgängig.", "La dichiarazione sarà rimossa da {0}. L’articolo resta nel catalogo. Premi Ctrl+Z per annullare."),
            ["These routings still use this item: {0}. Delete those routings before removing the declaration."] = ("Diese Arbeitspläne verwenden den Artikel noch: {0}. Löschen Sie diese Arbeitspläne vor dem Entfernen der Deklaration.", "Questi cicli usano ancora l’articolo: {0}. Eliminali prima di rimuovere la dichiarazione."),
            ["The work centre and its capacities will be removed from {0}. Routing operations removed: {1}. Item–work centre records removed: {2}. Press Ctrl+Z to restore them."] = ("Der Arbeitsplatz und seine Kapazitäten werden aus {0} entfernt. Entfernte Arbeitsgänge: {1}. Entfernte Artikel–Arbeitsplatz-Datensätze: {2}. Mit Strg+Z stellen Sie alles wieder her.", "Il centro di lavoro e le sue capacità saranno rimossi da {0}. Operazioni rimosse: {1}. Schede articolo–centro rimosse: {2}. Premi Ctrl+Z per ripristinarli."),
            ["Finished item · check quantities"] = ("Fertigartikel · Mengen prüfen", "Articolo finito · verifica quantità"),
            ["Level 0 · demand required"] = ("Ebene 0 · Bedarf zu erfassen", "Livello 0 · domanda da inserire"),
            ["No positive distribution demand"] = ("Kein positiver Distributionsbedarf", "Nessuna domanda positiva di distribuzione"),
            ["Plant warehouse missing"] = ("Angebundenes Lager fehlt", "Magazzino di stabilimento mancante"),
            ["Attached warehouse"] = ("Angebundenes Lager", "Magazzino collegato"),
            ["Attached warehouse · {0}"] = ("Angebundenes Lager · {0}", "Magazzino collegato · {0}"),
            ["The workbook lists “{0}”. The open centre must match and its name must be unique: “{1}”."] = ("Die Arbeitsmappe nennt „{0}“. Das geöffnete Zentrum muss übereinstimmen und eindeutig benannt sein: „{1}“.", "La cartella di lavoro indica «{0}». Il centro aperto deve corrispondere e avere un nome univoco: «{1}»."),
            ["Workbook horizon: {0}. Model horizon: {1}."] = ("Horizont der Arbeitsmappe: {0}. Modellhorizont: {1}.", "Orizzonte della cartella di lavoro: {0}. Orizzonte del modello: {1}."),
            ["Excel cell {0} · Invalid item identifier ({1})."] = ("Excel-Zelle {0} · Ungültige Artikelkennung ({1}).", "Cella Excel {0} · Identificativo articolo non valido ({1})."),
            ["Excel cell {0} · Reference {1} is repeated in Excel."] = ("Excel-Zelle {0} · Kennung {1} kommt in Excel mehrfach vor.", "Cella Excel {0} · Il codice {1} è ripetuto in Excel."),
            ["Excel cell {0} · Reference {1} does not identify a unique demand series at {2}."] = ("Excel-Zelle {0} · Kennung {1} bezeichnet keine eindeutige Bedarfsreihe in {2}.", "Cella Excel {0} · Il codice {1} non identifica una serie di domanda univoca a {2}."),
            ["{0} · {1} · period {2} · Fill in the preceding missing period first."] = ("{0} · {1} · Periode {2} · Füllen Sie zuerst die vorherige fehlende Periode aus.", "{0} · {1} · periodo {2} · Compila prima il periodo mancante precedente."),
            ["The quantity is blank."] = ("Die Menge ist leer.", "La quantità è vuota."),
            ["Replace the formula with its numeric value."] = ("Ersetzen Sie die Formel durch ihren Zahlenwert.", "Sostituisci la formula con il suo valore numerico."),
            ["Enter the quantity as an Excel number."] = ("Geben Sie die Menge als Excel-Zahl ein.", "Inserisci la quantità come numero Excel."),
            ["The quantity must be nonnegative."] = ("Die Menge muss nichtnegativ sein.", "La quantità deve essere non negativa."),
            ["Invalid quantity"] = ("Ungültige Menge", "Quantità non valida"),
            ["Excel cell {0} · {1} · period {2}\n{3}{4}"] = ("Excel-Zelle {0} · {1} · Periode {2}\n{3}{4}", "Cella Excel {0} · {1} · periodo {2}\n{3}{4}"),
            ["invalid value"] = ("ungültiger Wert", "valore non valido"),
            ["missing value"] = ("fehlender Wert", "valore mancante"),
            ["{0} · Period {1} · {2} → {3}  (Excel {4})"] = ("{0} · Periode {1} · {2} → {3}  (Excel {4})", "{0} · Periodo {1} · {2} → {3}  (Excel {4})"),
            ["Add item to warehouse {0}"] = ("Artikel zum Lager {0} hinzufügen", "Aggiungi articolo al magazzino {0}"),
            ["Select period numbers or Ctrl-click cells to enter a shared value."] = ("Wählen Sie Periodennummern aus oder klicken Sie mit Strg auf Zellen, um einen gemeinsamen Wert einzugeben.", "Seleziona i numeri dei periodi o usa Ctrl+clic sulle celle per inserire un valore comune."),
            ["Select a point to edit its period. Enter ∞ or right-click to remove the cap."] = ("Wählen Sie einen Punkt, um seine Periode zu bearbeiten. Geben Sie ∞ ein oder entfernen Sie die Obergrenze per Rechtsklick.", "Seleziona un punto per modificare il suo periodo. Inserisci ∞ o usa il clic destro per rimuovere il limite."),
            ["Select a point or cell. Paste an Excel row starting at the selected period."] = ("Wählen Sie einen Punkt oder eine Zelle aus. Fügen Sie ab der gewählten Periode eine Excel-Zeile ein.", "Seleziona un punto o una cella. Incolla una riga Excel dal periodo selezionato."),
            ["{0} declared at {1}."] = ("{0} wurde in {1} deklariert.", "{0} dichiarato a {1}."),
            ["Declaration removed from {0}. {1} remains in the catalogue."] = ("Deklaration aus {0} entfernt. {1} bleibt im Katalog.", "Dichiarazione rimossa da {0}. {1} resta nel catalogo."),
            ["Setup family {0} requires a routing for this item on one of the affected work centres. Add a replacement routing before deleting this one."] = ("Rüstfamilie {0} benötigt für diesen Artikel einen Arbeitsplan an einem der betroffenen Arbeitsplätze. Legen Sie vor dem Löschen einen Ersatzarbeitsplan an.", "La famiglia di attrezzaggio {0} richiede un ciclo per questo articolo presso uno dei centri interessati. Aggiungi un ciclo sostitutivo prima di eliminare questo."),
        };

    private static readonly (Regex Pattern, string German, string Italian)[] Templates =
    [
        (Template(@"Period (\d+) selected"), "Periode $1 ausgewählt", "Periodo $1 selezionato"),
        (Template(@"Period (\d+): enter a nonnegative value\."), "Periode $1: Geben Sie einen nichtnegativen Wert ein.", "Periodo $1: inserisci un valore non negativo."),
        (Template(@"Sites and resources  /  (.+)"), "Standorte und Ressourcen  /  $1", "Siti e risorse  /  $1"),
        (Template(@"Excel preview · (.+)"), "Excel-Vorschau · $1", "Anteprima Excel · $1"),
        (Template(@"(.+) of (.+) changes selected · (.+) error\(s\)"), "$1 von $2 Änderungen ausgewählt · $3 Fehler", "$1 modifiche selezionate su $2 · $3 errori"),
        (Template(@"(.+) · period (\d+) \((.+)\)"), "$1 · Periode $2 ($3)", "$1 · periodo $2 ($3)"),
        (Template(@" and (\d+) more"), " und $1 weitere", " e altri $1"),
        (Template(@"Review issue for (.+): no positive demand"), "Auffälligkeit für $1 prüfen: kein positiver Bedarf", "Verifica l’anomalia di $1: nessuna domanda positiva"),
        (Template(@"Finished item · at least (.+) requesting depot\(s\)"), "Fertigartikel · mindestens $1 Lager mit Bedarf", "Articolo finito · almeno $1 depositi con domanda"),
        (Template(@"Finished item · (.+) requesting depot\(s\)"), "Fertigartikel · $1 Lager mit Bedarf", "Articolo finito · $1 depositi con domanda"),
        (Template(@"Quantity for period (\d+)"), "Menge · Periode $1", "Quantità · Periodo $1"),
        (Template(@"Apply the change for period (\d+)"), "Änderung übernehmen · Periode $1", "Applica la modifica · Periodo $1"),
        (Template(@"Current quantity · Period (\d+) : (.+)"), "Aktuelle Menge · Periode $1: $2", "Quantità attuale · Periodo $1: $2"),
        (Template(@"Ref\. (.+) · Plant warehouse missing · (\d+) work centres?"), "Ref. $1 · Angebundenes Lager fehlt · $2 Arbeitsplatz/Arbeitsplätze", "Rif. $1 · Magazzino di stabilimento mancante · $2 centri di lavoro"),
        (Template(@"Ref\. (.+) · (.+) · (\d+) work centres?"), "Ref. $1 · $2 · $3 Arbeitsplatz/Arbeitsplätze", "Rif. $1 · $2 · $3 centri di lavoro"),
        (Template(@"Plant warehouse missing · (\d+) work centres?"), "Angebundenes Lager fehlt · $1 Arbeitsplatz/Arbeitsplätze", "Magazzino di stabilimento mancante · $1 centri di lavoro"),
        (Template(@"1 attached warehouse · (\d+) work centres?"), "1 angebundenes Lager · $1 Arbeitsplatz/Arbeitsplätze", "1 magazzino collegato · $1 centri di lavoro"),
        (Template(@"Back to plant (.+)"), "Zurück zum Werk $1", "Torna allo stabilimento $1"),
        (Template(@"Open stock record · (.+)"), "Lagerbestand öffnen · $1", "Apri la scheda delle scorte · $1"),
        (Template(@"Stock settings · (.+)"), "Bestandseinstellungen · $1", "Impostazioni delle scorte · $1"),
        (Template(@"(.+) · Period entry · (\d+) periods"), "$1 · Eingabe je Periode · $2 Perioden", "$1 · Immissione per periodo · $2 periodi"),
        (Template(@"Apply the cost for period (\d+)"), "Kosten für Periode $1 übernehmen", "Applica il costo del periodo $1"),
        (Template(@"Correct (.+), (.+), period (\d+), (missing|invalid) quantity"), "Menge korrigieren: $1, $2, Periode $3", "Correggi la quantità: $1, $2, periodo $3"),
    ];

    internal static string? Translate(string code, string english)
    {
        if (code is not ("de" or "it"))
            return null;

        if (Translations.TryGetValue(english, out var translation))
            return code == "de" ? translation.German : translation.Italian;

        foreach (var (pattern, german, italian) in Templates)
        {
            var match = pattern.Match(english);
            if (match.Success)
                return match.Result(code == "de" ? german : italian);
        }
        return null;
    }

    private static Regex Template(string pattern) => new(
        $"\\A(?:{pattern})\\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static string Format(string french, string english, params object?[] values) =>
        string.Format(CultureInfo.CurrentUICulture,
            UiLanguage.Code == "fr" ? french : Translate(UiLanguage.Code, english) ?? english, values);
}
