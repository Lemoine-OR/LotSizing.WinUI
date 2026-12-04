using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task<bool> PreviewDemandImport(DemandWorkbookImport workbook, XElement chain, XElement center, int horizon,
        (XElement Record, string Name, int? ItemId)[] demands, string baseline)
    {
        var centerName = ((string?)center.Attribute("name") ?? NodeTitle(center)).Trim();
        var errors = new List<string>();
        var changes = new List<(XElement Demand, string Name, int Period, string Before, double After, string Address)>();
        var matchingCenters = GuidedSupplyNetwork.Records(chain, "distributionCenters")
            .Where(candidate => Matches(candidate, workbook.Center)).Take(2).ToArray();
        var wrongCenter = matchingCenters.Length != 1 || !ReferenceEquals(matchingCenters[0], center);
        var wrongHorizon = workbook.Horizon != horizon;
        if (wrongCenter)
            errors.Add(UiDataEntryFeedbackCatalog.Format("Le classeur indique « {0} ». Le centre ouvert doit correspondre et son nom doit être unique : « {1} ».", "The workbook lists “{0}”. The open centre must match and its name must be unique: “{1}”.", workbook.Center, centerName));
        if (wrongHorizon)
            errors.Add(UiDataEntryFeedbackCatalog.Format("Horizon du classeur : {0}. Horizon du modèle : {1}.", "Workbook horizon: {0}. Model horizon: {1}.", workbook.Horizon, horizon));

        static bool Matches(XElement candidate, string label) =>
            string.Equals(((string?)candidate.Attribute("name"))?.Trim(), label, StringComparison.Ordinal) ||
            string.Equals(NodeTitle(candidate).Trim(), label, StringComparison.Ordinal);

        var byReference = demands.Where(row => row.ItemId is > 0).ToLookup(row => row.ItemId!.Value);
        var duplicates = workbook.Rows.Where(row => row.Reference.HasValue)
            .GroupBy(row => row.Reference).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        foreach (var row in workbook.Rows)
        {
            if (row.Reference is not int reference || reference <= 0)
            {
                errors.Add(UiDataEntryFeedbackCatalog.Format("Cellule Excel {0} · Identifiant d’article invalide ({1}).", "Excel cell {0} · Invalid item identifier ({1}).", row.ReferenceAddress, row.Article));
                continue;
            }
            if (duplicates.Contains(reference))
            {
                errors.Add(UiDataEntryFeedbackCatalog.Format("Cellule Excel {0} · Référence {1} répétée dans Excel.", "Excel cell {0} · Reference {1} is repeated in Excel.", row.ReferenceAddress, reference));
                continue;
            }
            var matches = byReference[reference].ToArray();
            if (matches.Length != 1)
            {
                errors.Add(UiDataEntryFeedbackCatalog.Format("Cellule Excel {0} · La référence {1} ne désigne pas une demande unique à {2}.", "Excel cell {0} · Reference {1} does not identify a unique demand series at {2}.", row.ReferenceAddress, reference, centerName));
                continue;
            }

            var demand = matches[0];
            var quantities = demand.Record.Elements("quantities").Take(horizon).ToArray();
            var missingPeriodBlocked = false;
            for (var period = 0; period < Math.Min(horizon, row.Cells.Count); period++)
            {
                var cell = row.Cells[period];
                if (cell.Value is not double after || cell.Error is not null)
                {
                    missingPeriodBlocked |= period >= quantities.Length;
                    var raw = cell.Raw.Length > 25 ? cell.Raw[..25] + "…" : cell.Raw;
                    var explanation = cell.Error switch
                    {
                        "La quantité est vide." => UiLanguage.Text("La quantité est vide.", "The quantity is blank."),
                        "Remplacez la formule par sa valeur numérique." => UiLanguage.Text("Remplacez la formule par sa valeur numérique.", "Replace the formula with its numeric value."),
                        "La quantité doit être saisie comme un nombre Excel." => UiLanguage.Text("La quantité doit être saisie comme un nombre Excel.", "Enter the quantity as an Excel number."),
                        "La quantité doit être positive ou nulle." => UiLanguage.Text("La quantité doit être positive ou nulle.", "The quantity must be nonnegative."),
                        null => UiLanguage.Text("Quantité invalide", "Invalid quantity"),
                        _ => cell.Error
                    };
                    errors.Add(UiDataEntryFeedbackCatalog.Format("Cellule Excel {0} · {1} · période {2}\n{3}{4}", "Excel cell {0} · {1} · period {2}\n{3}{4}", cell.Address, demand.Name, period + 1, explanation, raw.Length == 0 ? "" : $" (« {raw} »)"));
                    continue;
                }

                if (period >= quantities.Length && missingPeriodBlocked)
                {
                    errors.Add(UiDataEntryFeedbackCatalog.Format("{0} · {1} · période {2} · Complétez d’abord la période manquante précédente.", "{0} · {1} · period {2} · Fill in the preceding missing period first.", cell.Address, demand.Name, period + 1));
                    continue;
                }

                var before = period < quantities.Length ? ReadDemandValue(quantities[period]) : null;
                if (after != before)
                {
                    var previous = before?.ToString("G", CultureInfo.CurrentCulture) ??
                        (period < quantities.Length ? UiLanguage.Text("invalide", "invalid value") : UiLanguage.Text("absente", "missing value"));
                    changes.Add((demand.Record, demand.Name, period, previous, after, cell.Address));
                }
            }
        }

        return await PreviewDemandChanges(center, baseline, changes, errors, wrongCenter || wrongHorizon, fromClipboard: false);
    }

    private async Task<bool> PreviewDemandChanges(XElement center, string baseline,
        List<(XElement Demand, string Name, int Period, string Before, double After, string Address)> changes,
        List<string> errors, bool wrongWorkbook, bool fromClipboard)
    {
        var centerName = ((string?)center.Attribute("name") ?? NodeTitle(center)).Trim();
        var previewStarted = Stopwatch.GetTimestamp();
        var culture = CultureInfo.CurrentCulture;
        var changeText = changes.Select(change =>
            UiDataEntryFeedbackCatalog.Format("{0} · Période {1} · {2} → {3}  (Excel {4})", "{0} · Period {1} · {2} → {3}  (Excel {4})", change.Name, change.Period + 1, change.Before, change.After.ToString("G", culture), change.Address))
            .ToArray();
        var content = new StackPanel { Spacing = 9, MinWidth = 440 };
        var status = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        content.Children.Add(status);
        content.Children.Add(hint);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = fromClipboard ? UiLanguage.Format("Aperçu du collage · {0}", "Paste preview · {0}", centerName)
                : UiDataEntryFeedbackCatalog.Format("Aperçu Excel · {0}", "Excel preview · {0}", centerName), Content = content,
            PrimaryButtonText = UiLanguage.Text("Appliquer la sélection", "Apply selection"), CloseButtonText = UiLanguage.Text("Fermer", "Close"),
            DefaultButton = ContentDialogButton.Close
        };
        if (errors.Count > 0)
        {
            content.Children.Add(new TextBlock
            {
                Text = UiLanguage.Text("Erreurs Excel · cellules ignorées", "Excel errors · cells ignored"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
            });
            content.Children.Add(MakeList(errors, ListViewSelectionMode.None, 128));
        }

        var choices = MakeList(changeText, ListViewSelectionMode.Multiple, errors.Count > 0 ? 205 : 315);
        if (changes.Count > 0)
        {
            var toggle = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tout décocher", "Clear all");
            var toolbar = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = UiLanguage.Text("Changements valides", "Valid changes"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    toggle
                }
            };
            content.Children.Add(toolbar);
            content.Children.Add(choices);
            choices.SelectionChanged += (_, _) =>
            {
                var allSelected = choices.SelectedItems.Count == changes.Count;
                UiLanguage.Attach(toggle, ContentControl.ContentProperty,
                    allSelected ? "Tout décocher" : "Tout cocher", allSelected ? "Clear all" : "Select all");
                UpdateSelection();
            };
            toggle.Click += (_, _) =>
            {
                if (choices.SelectedItems.Count == changes.Count)
                    choices.SelectedItems.Clear();
                else
                    choices.SelectAll();
            };
            choices.SelectAll();
        }
        UpdateSelection();

        if (fromClipboard)
            dialog.Opened += (_, _) => RecordDemandTiming("preview", changes.Count, previewStarted);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document is null || !ReferenceEquals(current, center)
            || document.Snapshot() != baseline || wrongWorkbook)
            return false;

        var applyStarted = Stopwatch.GetTimestamp();
        var selected = SelectedChanges();
        if (selected.Length == 0 || HasGaps(selected))
            return false;
        foreach (var group in selected.GroupBy(change => change.Demand))
        {
            var quantities = group.Key.Elements("quantities").ToList();
            foreach (var change in group.OrderBy(change => change.Period))
            {
                var value = change.After.ToString("R", CultureInfo.InvariantCulture);
                if (change.Period == quantities.Count)
                {
                    var element = new XElement("quantities", value);
                    group.Key.Add(element);
                    quantities.Add(element);
                }
                else
                    quantities[change.Period].Value = value;
            }
        }
        Changed(fromClipboard
            ? UiLanguage.Format("Collage · {0} quantité(s)", "Paste · {0} quantities", selected.Length)
            : UiLanguage.Format("Import Excel · {0} quantité(s)", "Excel import · {0} quantities", selected.Length));
        if (fromClipboard)
            RecordDemandTiming("apply", selected.Length, applyStarted);
        return true;

        (XElement Demand, string Name, int Period, string Before, double After, string Address)[] SelectedChanges()
        {
            var selectedItems = choices.SelectedItems.OfType<string>().ToHashSet(StringComparer.Ordinal);
            return changes.Where((_, index) => selectedItems.Contains(changeText[index])).ToArray();
        }

        static bool HasGaps(IEnumerable<(XElement Demand, string Name, int Period, string Before, double After, string Address)> selection)
        {
            foreach (var group in selection.GroupBy(change => change.Demand))
            {
                var count = group.Key.Elements("quantities").Count();
                foreach (var change in group.OrderBy(change => change.Period))
                {
                    if (change.Period > count)
                        return true;
                    if (change.Period == count)
                        count++;
                }
            }
            return false;
        }

        void UpdateSelection()
        {
            var selectedCount = choices.SelectedItems.Count;
            status.Text = UiLanguage.Format("{0:N0} changement(s) coché(s) sur {1:N0} · {2:N0} erreur(s)",
                "{0:N0} of {1:N0} changes selected · {2:N0} error(s)", selectedCount, changes.Count, errors.Count);
            var gaps = selectedCount > 0 && HasGaps(SelectedChanges());
            dialog.IsPrimaryButtonEnabled = !wrongWorkbook && selectedCount > 0 && !gaps;
            hint.Text = wrongWorkbook ? UiLanguage.Text("Ouvrez le centre et l’horizon qui correspondent au classeur.", "Open the centre and horizon matching the workbook.")
                : gaps ? UiLanguage.Text("Une série est incomplète. Cochez aussi les périodes manquantes qui précèdent les périodes sélectionnées.", "A series is incomplete. Also select the missing periods before the selected ones.")
                : changes.Count == 0 ? UiLanguage.Text("Aucun changement valide à appliquer.", "No valid changes to apply.")
                : UiLanguage.Text("Seules les quantités cochées seront appliquées. Les cellules invalides garderont leur valeur actuelle.", "Only selected quantities will be applied. Invalid cells keep their current values.");
        }

        static ListView MakeList(IEnumerable<string> entries, ListViewSelectionMode selectionMode, double height)
        {
            var list = new ListView
            {
                ItemsSource = entries.ToArray(), SelectionMode = selectionMode, MaxHeight = height,
                ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
                    <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                        <TextBlock Text="{Binding}" TextWrapping="Wrap" />
                    </DataTemplate>
                    """)
            };
            ScrollViewer.SetHorizontalScrollMode(list, ScrollMode.Disabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            return list;
        }
    }
}
