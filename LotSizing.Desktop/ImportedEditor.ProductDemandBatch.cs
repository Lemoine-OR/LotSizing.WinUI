using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task<bool> EditDepotPeriods(XElement demand, string product, string depot, int period,
        GuidedInstanceDocument instance, string initialSnapshot)
    {
        if (GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon") is not int horizon ||
            horizon is < 1 or > 10_000 || period < 0 || period >= horizon)
            return false;

        const int pageSize = 6;
        var page = period / pageSize;
        var original = new double?[horizon];
        var importedText = new string?[horizon];
        var position = 0;
        foreach (var cell in demand.Elements("quantities").Take(horizon))
        {
            importedText[position] = cell.Value;
            original[position++] = ReadDemandValue(cell);
        }

        var draft = new Dictionary<int, (string Text, double? Amount, bool FromPaste)>();
        var excluded = new HashSet<int>();
        var draftRevision = 0;
        var pastePending = false;
        var dialogClosed = false;
        string? clipboardError = null;
        var rows = new StackPanel { Spacing = 5 };
        var header = PeriodReviewRow(heading: true);
        Put(header, 0, ReviewLabel("Période"));
        Put(header, 1, ReviewLabel("Ancienne valeur"));
        Put(header, 2, ReviewLabel("Nouvelle valeur"));
        Put(header, 3, ReviewLabel("Appliquer"));
        var previous = new Button { Content = "‹" };
        var next = new Button { Content = "›" };
        UiLanguage.Attach(previous, AutomationProperties.NameProperty, "Périodes précédentes", "Previous periods");
        UiLanguage.Attach(next, AutomationProperties.NameProperty, "Périodes suivantes", "Next periods");
        var range = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var selectAll = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tout cocher", "Select all");
        var deselectAll = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Tout décocher", "Clear all");
        var filter = UiLanguage.Attach(new CheckBox(), ContentControl.ContentProperty, "Modifiées ou en erreur uniquement", "Only edited or invalid");
        var body = new StackPanel
        {
            Spacing = 10, MinWidth = 455,
            Children =
            {
                new TextBlock { Text = $"{product} · {depot}", TextWrapping = TextWrapping.Wrap },
                new TextBlock
                {
                    Text = UiLanguage.Text("Quantités demandées (unités). Sélectionnez une période et collez une colonne Excel avec Ctrl+V.", "Demand quantities (units). Select a period and paste an Excel column with Ctrl+V."),
                    TextWrapping = TextWrapping.Wrap
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { selectAll, deselectAll } },
                filter,
                header,
                rows,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, range, next } },
                status
            }
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiLanguage.Text("Modifier les quantités par période", "Edit quantities by period"),
            Content = new ScrollViewer { Content = body, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
            IsPrimaryButtonEnabled = false
        };

        selectAll.Click += (_, _) => SelectAllChanges(true);
        deselectAll.Click += (_, _) => SelectAllChanges(false);
        filter.Checked += (_, _) => { page = 0; DrawPage(); };
        filter.Unchecked += (_, _) => DrawPage(period);
        previous.Click += (_, _) => { page--; DrawPage(); };
        next.Click += (_, _) => { page++; DrawPage(); };
        DrawPage();
        var result = await dialog.ShowAsync();
        dialogClosed = true;
        if (result != ContentDialogResult.Primary || busy || !ReferenceEquals(document, instance) ||
            initialSnapshot != modelSnapshot || !CanApplyDraft())
            return false;

        foreach (var (index, value) in draft.Where(IsSelected).OrderBy(entry => entry.Key))
            SetDemandGridValue(demand, index, value.Amount!.Value.ToString("R", CultureInfo.InvariantCulture));
        return true;

        void DrawPage(int? focusPeriod = null)
        {
            rows.Children.Clear();
            var filtered = filter.IsChecked == true;
            var visiblePeriods = Enumerable.Range(0, horizon).Where(index => !filtered || IsReviewPeriod(index)).ToArray();
            var focusIndex = focusPeriod is int focus ? Array.IndexOf(visiblePeriods, focus) : -1;
            if (focusIndex >= 0)
                page = focusIndex / pageSize;
            page = Math.Clamp(page, 0, Math.Max(0, (visiblePeriods.Length - 1) / pageSize));
            var start = page * pageSize;
            var end = Math.Min(start + pageSize, visiblePeriods.Length);
            header.Visibility = visiblePeriods.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            range.Text = visiblePeriods.Length == 0 ? UiLanguage.Text("Aucune période modifiée ou en erreur.", "No edited or invalid period.")
                : filtered ? $"Résultats {start + 1} à {end} sur {visiblePeriods.Length}"
                : $"Périodes {start + 1} à {end} sur {horizon}";
            previous.IsEnabled = page > 0;
            next.IsEnabled = end < visiblePeriods.Length;
            foreach (var target in visiblePeriods.Skip(start).Take(pageSize))
            {
                var initial = InitialText(target);
                var importedInvalid = original[target] is null && !string.IsNullOrWhiteSpace(initial);
                var input = new TextBox
                {
                    Text = draft.TryGetValue(target, out var edit) ? edit.Text : initial,
                    PlaceholderText = UiLanguage.Text("Manquante", "Missing"), Tag = target
                };
                var label = $"Période {target + 1}";
                var englishLabel = $"Period {target + 1}";
                UiLanguage.Attach(input, AutomationProperties.NameProperty, $"Quantité · {label}", $"Quantity for period {target + 1}");
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                var error = new TextBlock
                {
                    Text = UiLanguage.Text("Saisissez un nombre positif ou nul.", "Enter a nonnegative number."),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
                };
                var include = new CheckBox { MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Center };
                UiLanguage.Attach(include, AutomationProperties.NameProperty, $"Appliquer la modification · {label}", $"Apply the change for period {target + 1}");
                var updating = false;
                var row = PeriodReviewRow();
                Put(row, 0, UiLanguage.Attach(ReviewLabel(label), TextBlock.TextProperty, label, englishLabel));
                var current = ReviewLabel(string.IsNullOrWhiteSpace(initial) ? "—" : initial);
                UiLanguage.Attach(current, AutomationProperties.NameProperty, $"Quantité actuelle · {label} : {current.Text}",
                    $"Current quantity · {englishLabel} : {current.Text}");
                Put(row, 1, current);
                Put(row, 2, input);
                Put(row, 3, include);
                var editorRow = new StackPanel { Children = { row, error } };
                rows.Children.Add(editorRow);
                UpdateRow();
                input.LostFocus += (_, _) =>
                {
                    if (filter.IsChecked != true || IsReviewPeriod(target))
                        return;
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (!dialogClosed && filter.IsChecked == true && rows.Children.Contains(editorRow) && !IsReviewPeriod(target))
                        {
                            var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as TextBox;
                            DrawPage(focused?.Tag as int?);
                        }
                    });
                };
                include.Checked += (_, _) => ChangeSelection(true);
                include.Unchecked += (_, _) => ChangeSelection(false);
                input.GotFocus += (_, _) => input.SelectAll();
                input.Paste += async (_, args) =>
                {
                    args.Handled = true;
                    await PasteColumn(target);
                };
                input.TextChanged += (_, _) =>
                {
                    draftRevision++;
                    clipboardError = null;
                    UpdateDraft(target, input.Text);
                    UpdateRow();
                    UpdateStatus();
                };
                if (target == focusPeriod)
                    input.Loaded += (_, _) => input.Focus(FocusState.Programmatic);

                void ChangeSelection(bool selected)
                {
                    if (updating || !include.IsEnabled)
                        return;
                    if (selected)
                        excluded.Remove(target);
                    else
                        excluded.Add(target);
                    draftRevision++;
                    UpdateStatus();
                }

                void UpdateRow()
                {
                    var hasEdit = draft.TryGetValue(target, out var pending);
                    var selectable = hasEdit && pending.Amount.HasValue;
                    updating = true;
                    include.IsEnabled = selectable;
                    include.IsChecked = selectable && !excluded.Contains(target);
                    updating = false;
                    error.Text = hasEdit
                        ? pending.FromPaste
                            ? "Quantité collée invalide. La valeur d’origine sera conservée si vous appliquez le reste."
                            : UiLanguage.Text("Saisissez un nombre positif ou nul.", "Enter a nonnegative number.")
                        : "Valeur importée invalide.";
                    error.Visibility = (hasEdit ? !pending.Amount.HasValue : importedInvalid)
                        ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            UpdateStatus();
        }

        string InitialText(int index) =>
            original[index]?.ToString("R", CultureInfo.CurrentCulture) ?? importedText[index] ?? "";

        void UpdateDraft(int index, string text, bool pasted = false)
        {
            var amount = TryDemandQuantity(text, out var value) ? (double?)value : null;
            if ((!pasted && text == InitialText(index)) || (amount.HasValue && amount == original[index]))
            {
                draft.Remove(index);
                excluded.Remove(index);
            }
            else
                draft[index] = (text, amount, pasted);
        }

        async Task PasteColumn(int start)
        {
            if (pastePending)
                return;
            pastePending = true;
            var revision = draftRevision;
            var startingPage = page;
            clipboardError = null;
            UpdateStatus();
            try
            {
                var clipboard = Clipboard.GetContent();
                if (!clipboard.Contains(StandardDataFormats.Text))
                {
                    clipboardError = UiLanguage.Text("Le presse-papiers ne contient pas de quantités à coller.", "The clipboard contains no quantities to paste.");
                    return;
                }

                var text = await clipboard.GetTextAsync();
                if (dialogClosed)
                    return;
                if (draftRevision != revision || page != startingPage)
                {
                    clipboardError = "La saisie a changé pendant la lecture. Collez de nouveau la colonne.";
                    return;
                }

                var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
                if (normalized.EndsWith('\n'))
                    normalized = normalized[..^1];
                if (normalized.Contains('\t'))
                {
                    clipboardError = UiLanguage.Text("Copiez une seule colonne de quantités dans Excel.", "Copy a single column of quantities from Excel.");
                    return;
                }
                var values = normalized.Split('\n', horizon - start + 1);
                if (values.Length > horizon - start)
                {
                    clipboardError = $"La colonne dépasse l’horizon à partir de la période {start + 1}.";
                    return;
                }

                for (var offset = 0; offset < values.Length; offset++)
                    UpdateDraft(start + offset, values[offset].Trim(), pasted: true);
                var focus = filter.IsChecked == true
                    ? Enumerable.Range(start, values.Length).FirstOrDefault(IsReviewPeriod, start) : start;
                DrawPage(focus);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                clipboardError = UiLanguage.Text("Impossible de lire le presse-papiers. Copiez à nouveau la colonne Excel.", "Could not read the clipboard. Copy the Excel column again.");
            }
            finally
            {
                pastePending = false;
                if (!dialogClosed)
                    UpdateStatus();
            }
        }

        bool IsReviewPeriod(int index) => draft.ContainsKey(index) || original[index] is null;

        void SelectAllChanges(bool selected)
        {
            foreach (var (index, value) in draft)
            {
                if (!value.Amount.HasValue)
                    continue;
                if (selected)
                    excluded.Remove(index);
                else
                    excluded.Add(index);
            }
            draftRevision++;
            DrawPage();
        }

        bool IsSelected(KeyValuePair<int, (string Text, double? Amount, bool FromPaste)> entry) =>
            entry.Value.Amount.HasValue && !excluded.Contains(entry.Key);

        bool CanApplyDraft() => !pastePending && draft.Any(IsSelected) &&
            !draft.Values.Any(value => !value.Amount.HasValue && !value.FromPaste);

        void UpdateStatus()
        {
            var invalid = draft.Where(entry => !entry.Value.Amount.HasValue).OrderBy(entry => entry.Key).ToArray();
            var invalidManual = invalid.Where(entry => !entry.Value.FromPaste).ToArray();
            var selectedCount = draft.Count(IsSelected);
            var unselectedCount = draft.Count - invalid.Length - selectedCount;
            selectAll.IsEnabled = !pastePending && unselectedCount > 0;
            deselectAll.IsEnabled = !pastePending && selectedCount > 0;
            dialog.PrimaryButtonText = draft.Count > 0
                ? UiLanguage.Text("Appliquer la sélection", "Apply selection") : UiLanguage.Text("Appliquer", "Apply");
            dialog.IsPrimaryButtonEnabled = CanApplyDraft();
            var draftStatus = selectedCount switch
            {
                0 => UiLanguage.Text("Aucune modification sélectionnée.", "No changes selected."),
                1 => UiLanguage.Text("1 modification sélectionnée.", "1 change selected."),
                _ => UiDataEntryFeedbackCatalog.Format("{0} modifications sélectionnées.", "{0} changes selected.", selectedCount)
            };
            if (unselectedCount > 0)
                draftStatus += UiDataEntryFeedbackCatalog.Format(" Valeurs valides décochées : {0}.", " Valid values deselected: {0}.", unselectedCount);
            if (invalidManual.Length > 0)
                draftStatus = UiDataEntryFeedbackCatalog.Format("Corrigez la saisie invalide à partir de la période {0}.",
                    "Correct the invalid entry starting at period {0}.", invalidManual[0].Key + 1);
            else if (invalid.Length > 0)
                draftStatus += UiDataEntryFeedbackCatalog.Format(" Valeurs collées invalides : {0}, à partir de la période {1}. Les quantités d’origine sont conservées.",
                    " Invalid pasted values: {0}, starting at period {1}. Original quantities are retained.", invalid.Length, invalid[0].Key + 1);
            status.Text = clipboardError is null ? draftStatus : $"{clipboardError} {draftStatus}";
        }

        static Grid PeriodReviewRow(bool heading = false)
        {
            var row = TableAppearance.Row(heading, spacing: 10, horizontalInset: 8);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            return row;
        }

        static TextBlock ReviewLabel(string text) => new()
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
    }
}
