using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Xml.Linq;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    public Func<Task<string?>>? PickCapacityCalendar { get; set; }
    public Func<Task<string?>>? SaveCapacityCalendar { get; set; }

    private sealed record ClosureCalendar(string Name, int First, int Last, int Interval);

    private Button CreateCapacityCalendarButton(XElement plant, XElement[] centers)
    {
        var button = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Calendriers de fermeture", "Closure calendars");
        button.Click += async (_, _) =>
        {
            if (busy || document is not { } instance || current != plant ||
                GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon") is not int horizon || horizon is <= 0 or > 10_000)
                return;
            var title = UiLanguage.Attach(new TextBox { Text = UiLanguage.Text("Maintenance", "Maintenance") }, TextBox.HeaderProperty, "Nom du calendrier", "Calendar name");
            var first = NumericInput.IntegerBox(UiLanguage.Text("Première période", "First period"), 1);
            var last = NumericInput.IntegerBox(UiLanguage.Text("Dernière période", "Last period"), horizon);
            var step = NumericInput.IntegerBox(UiLanguage.Text("Fermer toutes les N périodes", "Close every N periods"), 1);
            var fields = new StackPanel { Spacing = 8, Children = { title, first, last, step } };
            var open = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Ouvrir un calendrier", "Open calendar");
            var save = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Enregistrer le calendrier", "Save calendar");
            var status = CapacityText("");
            var targets = centers.Select(center => (Center: center, Box: new CheckBox
            {
                Content = SiteName(center),
                IsEnabled = center.Element("fixedUsageCost") is null ||
                    center.Element("capacityConstraint")?.Elements("values").Count() == horizon
            })).ToArray();
            fields.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { open, save } });
            fields.Children.Add(SiteSectionTitle("Postes à fermer", Symbol.Setting, "Work centres to close"));
            foreach (var target in targets)
                fields.Children.Add(target.Box);
            if (targets.Any(target => !target.Box.IsEnabled))
                fields.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Un poste à coût fixe doit d’abord avoir une capacité finie sur tout l’horizon.", "A work centre with a fixed cost must first have finite capacity for the entire horizon."));
            fields.Children.Add(status);
            var preview = new StackPanel { Spacing = 4 };
            fields.Children.Add(preview);
            var dialog = new ContentDialog
            {
                XamlRoot = button.XamlRoot, Title = UiLanguage.Text("Calendrier de fermeture", "Closure calendar"),
                Content = new ScrollViewer { Content = fields, MaxHeight = 560 },
                PrimaryButtonText = UiLanguage.Text("Appliquer les fermetures", "Apply closures"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                DefaultButton = ContentDialogButton.Close, IsPrimaryButtonEnabled = false
            };
            title.TextChanged += (_, _) => Refresh();
            first.TextChanged += (_, _) => Refresh();
            last.TextChanged += (_, _) => Refresh();
            step.TextChanged += (_, _) => Refresh();
            foreach (var target in targets)
            {
                target.Box.Checked += (_, _) => Refresh();
                target.Box.Unchecked += (_, _) => Refresh();
            }
            open.Click += async (_, _) =>
            {
                try
                {
                    if (PickCapacityCalendar is not { } pick || await pick() is not string path)
                        return;
                    var loaded = JsonSerializer.Deserialize<ClosureCalendar>(await File.ReadAllTextAsync(path));
                    if (!IsValid(loaded))
                        throw new InvalidDataException(UiLanguage.Text("Les périodes du calendrier doivent être comprises dans l’horizon courant.", "Calendar periods must be within the current planning horizon."));
                    title.Text = loaded!.Name;
                    first.Text = loaded.First.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    last.Text = loaded.Last.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    step.Text = loaded.Interval.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Refresh();
                }
                catch (Exception error) { status.Text = UiLanguage.Text($"Calendrier illisible. {error.GetBaseException().Message}", $"Unreadable calendar. {error.GetBaseException().Message}"); }
            };
            save.Click += async (_, _) =>
            {
                var preset = ReadCalendar();
                if (preset is null)
                    return;
                try
                {
                    if (SaveCapacityCalendar is not { } pick || await pick() is not string path)
                        return;
                    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }));
                    status.Text = UiLanguage.Text($"Calendrier enregistré · {Path.GetFileName(path)}", $"Calendar saved · {Path.GetFileName(path)}");
                }
                catch (Exception error) { status.Text = UiLanguage.Text($"Enregistrement impossible. {error.GetBaseException().Message}", $"Could not save. {error.GetBaseException().Message}"); }
            };
            bool IsValid(ClosureCalendar? preset) => preset is { Name.Length: > 0, First: >= 1, Interval: >= 1 } &&
                preset.First <= preset.Last && preset.Last <= horizon && preset.Interval <= horizon;
            ClosureCalendar? ReadCalendar()
            {
                if (!int.TryParse(first.Text, out var start) || !int.TryParse(last.Text, out var end) ||
                    !int.TryParse(step.Text, out var interval))
                    return null;
                var preset = new ClosureCalendar(title.Text.Trim(), start, end, interval);
                return IsValid(preset) ? preset : null;
            }
            void Refresh()
            {
                var preset = ReadCalendar();
                var selected = targets.Count(target => target.Box.IsChecked == true);
                save.IsEnabled = preset is not null;
                dialog.IsPrimaryButtonEnabled = preset is not null && selected > 0;
                preview.Children.Clear();
                if (preset is null)
                {
                    status.Text = UiLanguage.Text("Vérifie le nom et les bornes de la récurrence.", "Check the name and recurrence limits.");
                    return;
                }
                var periods = Enumerable.Range(0, (preset.Last - preset.First) / preset.Interval + 1)
                    .Select(index => preset.First + index * preset.Interval).ToArray();
                status.Text = $"{periods.Length} période(s) · {selected} poste(s) sélectionné(s)";
                preview.Children.Add(CapacityText(UiLanguage.Text("Périodes fermées : ", "Closed periods: ") + string.Join(", ", periods)));
                var changedCount = 0;
                foreach (var (center, _) in targets.Where(target => target.Box.IsChecked == true))
                {
                    var entries = center.Element("capacityConstraint")?.Elements("values").ToArray() ?? [];
                    var changes = periods.Select(period =>
                    {
                        var value = period > entries.Length || entries[period - 1].Value == "INF" ? "∞"
                            : ReadDemandValue(entries[period - 1]) is double currentValue ? currentValue.ToString("G") : UiLanguage.Text("À corriger", "Needs correction");
                        if (value == "0")
                            return $"{period} : déjà fermé";
                        changedCount++;
                        return $"{period} : {value} → 0";
                    });
                    preview.Children.Add(SiteSectionTitle(SiteName(center), Symbol.Setting));
                    preview.Children.Add(CapacityText(string.Join("  ·  ", changes)));
                }
                dialog.IsPrimaryButtonEnabled = changedCount > 0;
                if (selected > 0)
                    status.Text += changedCount > 0 ? $" · {changedCount} nouvelle(s) fermeture(s)" : " · Toutes les périodes ciblées sont déjà fermées.";
            }

            Refresh();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance || current != plant ||
                GuidedSupplyNetwork.Id(instance.Root.Element("supplyChain"), "planningHorizon") != horizon ||
                ReadCalendar() is not { } calendar)
                return;

            var changes = new List<(XElement Center, XElement? Existing, GuidedMember? Declaration, XElement Updated)>();
            foreach (var (center, check) in targets.Where(target => target.Box.IsChecked == true))
            {
                if (center.Parent != plant.Element("workCenters") || center.Elements("capacityConstraint").Skip(1).Any())
                    return;
                var existing = center.Element("capacityConstraint");
                var updated = existing is null ? new XElement("capacityConstraint") : new XElement(existing);
                var cells = updated.Elements("values").ToList();
                if (cells.Count > horizon || cells.Any(cell => cell.HasElements) ||
                    (center.Element("fixedUsageCost") is not null && cells.Count != horizon))
                {
                    SetResult($"Vérifie la série de capacité de {SiteName(center)} avant d’appliquer le calendrier.", InfoBarSeverity.Warning);
                    return;
                }
                while (cells.Count < horizon)
                {
                    var unlimited = new XElement("values", "INF");
                    updated.Add(unlimited);
                    cells.Add(unlimited);
                }
                for (var period = calendar.First; period <= calendar.Last; period += calendar.Interval)
                    cells[period - 1].Value = "0";
                if (center.Element("fixedUsageCost") is not null && cells.Any(cell => !ReadDemandValue(cell).HasValue))
                {
                    SetResult($"Un plafond fini est requis pour {SiteName(center)} hors des périodes fermées.", InfoBarSeverity.Warning);
                    return;
                }
                if (XNode.DeepEquals(existing, updated))
                    continue;
                var declaration = instance.Members(center).FirstOrDefault(member => !member.IsAttribute && member.Name == "capacityConstraint");
                if (existing is null && declaration is null)
                    return;
                changes.Add((center, existing, declaration, updated));
            }
            if (changes.Count == 0)
                return;
            foreach (var change in changes)
            {
                var old = change.Existing ?? instance.AddChild(change.Center, change.Declaration!);
                old.ReplaceWith(change.Updated);
                if (plantCapacityViews.TryGetValue($"center/{SiteReference(change.Center)}", out var view))
                {
                    for (var period = calendar.First; period <= calendar.Last; period += calendar.Interval)
                    {
                        view.Draft.Remove(period - 1);
                        view.PastedPeriods.Remove(period - 1);
                        view.InvalidPaste.Remove(period - 1);
                        view.ExcludedPeriods.Remove(period - 1);
                    }
                }
            }
            Changed($"Calendrier · {calendar.Name}");
            Render();
            DiagramHistoryButton.Focus(FocusState.Programmatic);
            SetResult($"Calendrier appliqué à {changes.Count} poste(s). Ctrl+Z annule toute l’opération.", InfoBarSeverity.Success);
        };
        return button;
    }
}