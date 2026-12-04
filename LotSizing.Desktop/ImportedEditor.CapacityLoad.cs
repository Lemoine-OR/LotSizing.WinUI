using LotSizing.Validation;
using LotSizingDataModel.Core.Analysis;
using LotSizingDataModel.Core.DecisionModel.Constraints;
using LotSizingDataModel.Core.PhysicalModel;
using LotSizingDataModel.Instance;
using LotSizingDataModel.Instance.Serialization;
using LotSizingDataModel.Solution;
using LotSizingDataModel.Solution.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Xml;
using System.Xml.Linq;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    public Func<Task<string?>>? PickProductionPlan { get; set; }
    private (GuidedInstanceDocument Document, string Filename, LotSizingSolution Solution)? capacityPlan;

    private sealed record CapacityOperation(int RoutingId, ResourceLoadAnalyzer.ItemLoadResult Load);
    private sealed record FamilyLoad(string Name, double Capacity);
    private sealed record PeriodLoad(int Period, double? MaximumTotalCapacity, IReadOnlyList<CapacityOperation> Operations, IReadOnlyList<FamilyLoad> Families, double? FixedUsageCost)
    {
        public double Required => Operations.Sum(operation => operation.Load.RequiredCapacity) + Families.Sum(family => family.Capacity);
        public double Excess => MaximumTotalCapacity is double limit ? Math.Max(0, Required - limit) : 0;
        public bool Overloaded => Excess > 0 || (MaximumTotalCapacity == 0 && Operations.Count > 0);
    }

    private Button CreateCapacityLoadButton(GuidedInstanceDocument instance, XElement plant, XElement? resource, int horizon)
    {
        var button = new Button { Content = resource is null ? UiLanguage.Text("Charge / capacité de l’usine", "Plant load / capacity") : UiLanguage.Text("Charge / capacité", "Load / capacity"), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += async (_, _) =>
        {
            if (busy || document != instance || current != plant)
                return;

            var panel = new StackPanel { Spacing = 10, MaxWidth = 620 };
            var pick = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Ouvrir un plan ou une instance résolue", "Open a plan or solved instance");
            var status = CapacityText("");
            var periods = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Left }, ComboBox.HeaderProperty, "Périodes", "Periods");
            var results = new StackPanel { Spacing = 5 };
            var details = new StackPanel { Spacing = 6 };
            panel.Children.Add(pick);
            panel.Children.Add(status);
            var workCenters = new StackPanel { Spacing = 4 };
            if (resource is null)
                panel.Children.Add(workCenters);
            var selectedCenter = CapacityText("");
            if (resource is null)
                panel.Children.Add(selectedCenter);
            panel.Children.Add(periods);
            var overloadOnly = UiLanguage.Attach(new CheckBox { IsEnabled = false }, ContentControl.ContentProperty, "Surcharges uniquement", "Overloads only");
            var chart = new Canvas { Height = 240 };
            var chargeColor = Brush(42, 101, 181);
            var overloadColor = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            var capacityColor = Brush(22, 125, 105);
            var chargeKey = UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "● Charge planifiée", "● Planned load");
            chargeKey.Foreground = chargeColor;
            var capacityKey = UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "● Capacité maximale", "● Maximum capacity");
            capacityKey.Foreground = capacityColor;
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16,
                Children = { chargeKey, capacityKey } };
            chart.Visibility = legend.Visibility = Visibility.Collapsed;
            panel.Children.Add(overloadOnly);
            panel.Children.Add(legend);
            panel.Children.Add(chart);
            panel.Children.Add(results);

            var dialog = new ContentDialog
            {
                XamlRoot = button.XamlRoot, Title = $"Charge / capacité · {SiteName(resource ?? plant)}",
                Content = new ScrollViewer { Content = panel, MaxHeight = 570, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                CloseButtonText = UiLanguage.Text("Fermer", "Close")
            };

            var items = new Dictionary<int, string>();
            var reports = new List<PeriodLoad>();
            var resourceId = GuidedSupplyNetwork.Id(resource);
            var plantId = GuidedSupplyNetwork.Id(plant)!.Value;
            int? selectedCenterId = null;
            int? selectedPeriod = null;
            LotSizingSolution? activeSolution = null;
            string? activeFilename = null;
            var needsRefresh = false;
            panel.PreviewKeyDown += (_, args) =>
            {
                if (args.Key is not (Windows.System.VirtualKey.Z or Windows.System.VirtualKey.Y) ||
                    (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) &
                        Windows.UI.Core.CoreVirtualKeyStates.Down) == 0)
                    return;
                args.Handled = true;
                if (activeSolution is null || !CanReplayEdits)
                    return;
                var redo = args.Key == Windows.System.VirtualKey.Y;
                var source = redo ? redoEdits : undoEdits;
                if (source.Count == 0)
                    return;
                ReplayEdit(source, redo ? undoEdits : redoEdits, redo);
                RefreshReports();
            };

            void RefreshReports()
            {
                if (activeSolution is null || activeFilename is null)
                    return;
                if (document != instance || current is null || GuidedSupplyNetwork.Id(current) != plantId)
                {
                    dialog.Hide();
                    return;
                }
                plant = current;
                resource = resourceId is int id
                    ? GuidedSupplyNetwork.Records(plant, "workCenters").SingleOrDefault(center => GuidedSupplyNetwork.Id(center) == id)
                    : null;
                if (resourceId.HasValue && resource is null)
                {
                    dialog.Hide();
                    return;
                }
                var period = selectedPeriod;
                try
                {
                    LoadReports(activeSolution, activeFilename);
                    if (period is int value && reports.FirstOrDefault(row => row.Period == value) is { } report)
                    {
                        periods.SelectedIndex = (value - 1) / 12;
                        if (!report.Overloaded)
                            overloadOnly.IsChecked = false;
                        if (results.Children.OfType<Button>().FirstOrDefault(row => row.Tag is int number && number == value) is { } entry)
                        {
                            ShowOperations(entry, report);
                            dialog.UpdateLayout();
                            entry.Focus(FocusState.Programmatic);
                        }
                    }
                }
                catch (Exception error)
                {
                    reports.Clear();
                    DrawPeriods();
                    chart.Visibility = legend.Visibility = Visibility.Collapsed;
                    status.Text = UiLanguage.Text($"Plan incompatible. {error.GetBaseException().Message}", $"Incompatible plan. {error.GetBaseException().Message}");
                }
            }
            string? displayedPlanSummary = null;

            periods.SelectionChanged += (_, _) => DrawPeriods();
            overloadOnly.Checked += (_, _) => DrawPeriods();
            overloadOnly.Unchecked += (_, _) => DrawPeriods();
            chart.SizeChanged += (_, _) => DrawLoadChart();
            pick.Click += async (_, _) =>
            {
                if (PickProductionPlan is null)
                    return;
                pick.IsEnabled = false;
                try
                {
                    var path = await PickProductionPlan();
                    if (path is null || document != instance || current != plant)
                        return;
                    var solution = await Task.Run(() => ReadCapacityPlan(path));
                    if (document != instance || current != plant)
                        return;
                    LoadReports(solution, Path.GetFileName(path));
                    capacityPlan = (instance, Path.GetFileName(path), solution);
                }
                catch (Exception error)
                {
                    status.Text = UiLanguage.Text($"Plan illisible ou incompatible. {error.GetBaseException().Message}", $"Unreadable or incompatible plan. {error.GetBaseException().Message}");
                    if (displayedPlanSummary is not null)
                        status.Text += $" Résultats affichés : {displayedPlanSummary}";
                }
                finally { pick.IsEnabled = true; }
            };
            if (capacityPlan is { } cached && cached.Document == instance)
            {
                try { LoadReports(cached.Solution, cached.Filename); }
                catch (Exception error) { status.Text = UiLanguage.Text($"Plan incompatible. {error.GetBaseException().Message}", $"Incompatible plan. {error.GetBaseException().Message}"); }
            }
            else
                status.Text = UiLanguage.Text("Ouvre un plan de production pour comparer les quantités planifiées à la capacité du poste.", "Open a production plan to compare planned quantities with work centre capacity.");
            await dialog.ShowAsync();
            if (needsRefresh && document == instance && current == plant)
                Render(restoredWorkCenter: resource);

            void LoadReports(LotSizingSolution solution, string filename)
            {
                var native = LotSizingInstanceXmlSerializer.DeserializeFromString(instance.Snapshot(), false, false);
                if (solution.PlanningHorizon != horizon || !solution.HasConsistentPlanningHorizon ||
                    string.IsNullOrWhiteSpace(native.InstanceId) || solution.InstanceIdentifier != native.InstanceId)
                    throw new InvalidDataException("L’instance et le plan doivent avoir le même identifiant et le même horizon.");

                activeSolution = solution;
                activeFilename = filename;
                var chain = native.SupplyChain;
                var routings = chain.ProductionRoutings.ToDictionary(routing => routing.Id);
                var decisions = solution.ProductionDecisions.ToDictionary(decision => decision.RoutingId);
                if (decisions.Keys.Any(id => !routings.ContainsKey(id)))
                    throw new InvalidDataException("Le plan contient des gammes inconnues.");
                var analyzer = new ResourceLoadAnalyzer(chain);
                var centers = resource is not null ? new[] { resource } : plant.Element("workCenters")?.Elements("workCenter").ToArray() ?? [];
                var siteReports = centers.Select(center =>
                    (Id: GuidedSupplyNetwork.Id(center)!.Value, Name: SiteName(center), Reports: CalculateCenter(GuidedSupplyNetwork.Id(center)!.Value))).ToArray();
                items = chain.Items.ToDictionary(item => item.Id, item => item.Name);
                var total = siteReports.Sum(center => center.Reports.Count(report => report.Overloaded));
                status.Text = UiLanguage.Text($"{filename} · {total} surcharge(s) poste–période. Capacité maximale, complément autorisé inclus.", $"{filename} · {total} work centre–period overload(s). Maximum capacity includes authorised additional capacity.");
                displayedPlanSummary = status.Text;
                workCenters.Children.Clear();
                if (resource is null)
                {
                    foreach (var center in siteReports)
                    {
                        var overloads = center.Reports.Count(report => report.Overloaded);
                        var show = new Button { Content = $"{center.Name} · {overloads} surcharge(s)" };
                        show.Click += (_, _) => DisplayCenter(center.Id, center.Name, center.Reports);
                        workCenters.Children.Add(show);
                    }
                }
                if (siteReports.Length > 0)
                {
                    var selected = siteReports.FirstOrDefault(center => center.Id == selectedCenterId,
                        siteReports.FirstOrDefault(center => center.Reports.Any(report => report.Overloaded), siteReports[0]));
                    DisplayCenter(selected.Id, selected.Name, selected.Reports);
                }

                List<PeriodLoad> CalculateCenter(int centerId)
                {
                    var reference = new WorkCenterReference { PlantId = plantId, WorkCenterId = centerId };
                    var operations = routings.Values.Where(routing => decisions.ContainsKey(routing.Id) && routing.WorkCenters.Any(
                        center => center.PlantId == reference.PlantId && center.WorkCenterId == reference.WorkCenterId)).ToArray();
                    foreach (var itemId in operations.Select(routing => routing.ItemId).Distinct())
                    {
                        var characteristic = analyzer.Queries.GetRequiredProductionCharacteristic(itemId, reference);
                        // Use the standard production formulation's implicit consumption when unspecified.
                        characteristic.UnitCapacityConsumption ??= new UnitCapacityConsumption(horizon, 1);
                    }
                    var families = chain.ProductionSetupFamilies.Where(family => family.WorkCenter.PlantId == plantId &&
                        family.WorkCenter.WorkCenterId == centerId && family.SetupTime is not null).Select(family =>
                        (Family: family, Routes: operations.Where(route => family.MemberItemIds.Contains(route.ItemId)).Select(route => route.Id).ToHashSet())).ToArray();
                    var activation = solution.WorkCenterCapacityDecisions.SingleOrDefault(decision =>
                        decision.WorkCenter.PlantId == plantId && decision.WorkCenter.WorkCenterId == centerId);
                    var workCenter = chain.Plants.Single(site => site.Id == plantId).WorkCenters.Single(center => center.Id == centerId);
                    var calculated = new List<PeriodLoad>(horizon);
                    for (var period = 1; period <= horizon; period++)
                    {
                        var capacity = analyzer.Queries.GetWorkCenterCapacity(reference, period);
                        var loads = new List<CapacityOperation>();
                        foreach (var routing in operations)
                        {
                            var planned = decisions[routing.Id];
                            var quantity = planned.GetQuantity(period);
                            var setup = planned.IsSetupActivated(period);
                            if (quantity == 0 && !setup)
                                continue;
                            var activity = new ResourceLoadAnalyzer.ItemResourceActivity(routing.ItemId, quantity, setup);
                            var entry = analyzer.AnalyzeWorkCenterLoad(reference, period, [activity]).ItemLoads[0];
                            loads.Add(new CapacityOperation(routing.Id, entry));
                        }
                        var maximum = capacity.MaximumRegularCapacity is double regular
                            ? regular + (regular > 0 ? capacity.MaximumAdditionalCapacity ?? 0 : 0) : (double?)null;
                        var familyLoads = families.Where(family => loads.Any(load =>
                            load.Load.SetupActivated && family.Routes.Contains(load.RoutingId)))
                            .Select(family => new FamilyLoad($"Famille {family.Family.Id}", family.Family.SetupTime![period]))
                            .Where(family => family.Capacity > 0).ToArray();
                        var fixedCost = activation is not null && workCenter.FixedUsageCost is { } tariff
                            ? (activation.IsActivated(period) ? tariff[period] : 0) : (double?)null;
                        calculated.Add(new PeriodLoad(period, maximum, loads, familyLoads, fixedCost));
                    }
                    return calculated;
                }
            }

            void DisplayCenter(int centerId, string centerName, List<PeriodLoad> calculated)
            {
                selectedCenterId = centerId;
                selectedPeriod = null;
                selectedCenter.Text = UiLanguage.Text($"Poste affiché : {centerName}", $"Work centre shown: {centerName}");
                reports = calculated;
                overloadOnly.IsEnabled = reports.Count > 0;
                var overloads = reports.Count(report => report.Overloaded);
                periods.ItemsSource = Enumerable.Range(0, (horizon + 11) / 12)
                    .Select(page => $"{page * 12 + 1} à {Math.Min(horizon, (page + 1) * 12)}").ToArray();
                periods.SelectedIndex = overloads > 0 ? reports.FindIndex(report => report.Overloaded) / 12 : 0;
                DrawPeriods();
            }

            void DrawLoadChart()
            {
                if (periods.SelectedIndex < 0)
                    return;
                var page = reports.Skip(periods.SelectedIndex * 12).Take(12).ToArray();
                if (page.Length == 0)
                    return;
                chart.Visibility = legend.Visibility = Visibility.Visible;
                RenderDemandChart(chart, page[0].Period - 1, page.Length,
                    [(UiLanguage.Text("Charge planifiée", "Planned load"), chargeColor, page.Select(report =>
                        overloadOnly.IsChecked != true || report.Overloaded ? report.Required : double.NaN).ToArray()),
                     (UiLanguage.Text("Capacité maximale", "Maximum capacity"), capacityColor, page.Select(report => report.MaximumTotalCapacity ?? double.NaN).ToArray())],
                    grouped: false, showLabels: false, axisTitle: UiLanguage.Text("Charge et capacité", "Load and capacity"),
                    segmentActions: [OpenPeriod, null], pointUnit: null, pointActionVerb: UiLanguage.Text("Voir les opérations", "View operations"),
                    capacityBands: page.Select(report => report.MaximumTotalCapacity switch
                    {
                        null => CapacityPeriodBand.Unlimited,
                        0 => CapacityPeriodBand.Closed,
                        _ => CapacityPeriodBand.None
                    }).ToArray(),
                    pointAlert: (seriesIndex, period) =>
                    {
                        var report = page[period - page[0].Period];
                        return seriesIndex == 0 && report.Overloaded
                            ? (overloadColor, report.Excess > 0 ? $"+{report.Excess:0.##}" : UiLanguage.Text("Fermé", "Closed"))
                            : null;
                    });

                Task OpenPeriod(int index)
                {
                    var button = results.Children.OfType<Button>().FirstOrDefault(row => row.Tag is int period && period == index + 1);
                    if (button is not null && page.FirstOrDefault(report => report.Period == index + 1) is { } report)
                        ShowOperations(button, report);
                    return Task.CompletedTask;
                }
            }

            void DrawPeriods()
            {
                results.Children.Clear();
                details.Children.Clear();
                if (periods.SelectedIndex < 0)
                    return;
                DrawLoadChart();
                var visible = reports.Skip(periods.SelectedIndex * 12).Take(12)
                    .Where(report => overloadOnly.IsChecked != true || report.Overloaded).ToArray();
                if (visible.Length == 0)
                    results.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucune surcharge dans cette plage.", "No overloads in this range."));
                foreach (var report in visible)
                {
                    var limit = report.MaximumTotalCapacity is double amount ? amount.ToString("0.##") : "∞";
                    var overload = report.Overloaded;
                    var state = overload ? report.Excess > 0 ? $" · Surcharge +{report.Excess:0.##}" : " · Production sur poste fermé" : "";
                    var entry = new Button
                    {
                        Content = $"Période {report.Period}   ·   {report.Required:0.##} / {limit}{state}",
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Tag = report.Period
                    };
                    if (overload)
                        entry.Foreground = overloadColor;
                    entry.Click += (_, _) => ShowOperations(entry, report);
                    results.Children.Add(entry);
                }
            }

            void ShowOperations(Button entry, PeriodLoad report)
            {
                selectedPeriod = report.Period;
                results.Children.Remove(details);
                details.Children.Clear();
                results.Children.Insert(results.Children.IndexOf(entry) + 1, details);
                details.Children.Add(SiteSectionTitle($"Opérations · Période {report.Period}", Symbol.List));
                if (report.FixedUsageCost is double cost)
                    details.Children.Add(CapacityText($"Coût fixe d’utilisation calculé : {cost:0.##} (monnaie du modèle)"));
                AddPeriodCapacityEditor(report.Period);
                if (report.Operations.Count == 0)
                    details.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucune opération planifiée.", "No planned operations."));
                foreach (var operation in report.Operations)
                {
                    var item = operation.Load;
                    var label = items.GetValueOrDefault(item.ItemId, $"Article {item.ItemId}");
                    details.Children.Add(CapacityText($"{label} · Gamme {operation.RoutingId} · {item.Quantity:0.##} × {item.UnitCapacity:0.##} + {item.SetupCapacity:0.##} de réglage = {item.RequiredCapacity:0.##}"));
                    AddConsumptionEditor(report.Period, item.ItemId, item.UnitCapacity, label);
                }
                foreach (var family in report.Families)
                    details.Children.Add(CapacityText($"{family.Name} · Réglage partagé : {family.Capacity:0.##}"));
                details.StartBringIntoView();
            }

            void AddPeriodCapacityEditor(int period)
            {
                var centers = GuidedSupplyNetwork.Records(plant, "workCenters")
                    .Where(candidate => GuidedSupplyNetwork.Id(candidate) == selectedCenterId).Take(2).ToArray();
                if (centers is not [var owner])
                    return;

                const string memberName = "capacityConstraint";
                var constraints = owner.Elements(memberName).Take(2).ToArray();
                var constraint = constraints.FirstOrDefault();
                var cells = constraint?.Elements("values").ToArray() ?? [];
                var member = instance.Members(owner).FirstOrDefault(entry => !entry.IsAttribute && entry.Name == memberName);
                if (constraints.Length > 1 || cells.Length > horizon || cells.Any(cell => cell.HasElements) ||
                    (constraint is null && member is null))
                    return;

                var cell = cells.ElementAtOrDefault(period - 1);
                var initial = cell is null ? null : ReadDemandValue(cell);
                var input = new TextBox
                {
                    Header = UiLanguage.Text("Capacité régulière maximale", "Maximum regular capacity"),
                    PlaceholderText = UiLanguage.Text("Sans plafond (∞)", "Unlimited (∞)"),
                    Text = initial?.ToString("R", System.Globalization.CultureInfo.CurrentCulture) ?? "",
                    Width = 218
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, $"Capacité régulière maximale · {SiteName(owner)} · Période {period}");
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                var apply = UiLanguage.Attach(new Button { IsEnabled = false, VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Appliquer la capacité", "Apply capacity");
                var guide = UiLanguage.Text("Vide : sans plafond (∞) · 0 : poste fermé.", "Blank: unlimited (∞) · 0: work centre closed.");
                var hint = CapacityText(guide);
                input.TextChanged += (_, _) =>
                {
                    var valid = TryCapacity(out var value);
                    apply.IsEnabled = valid && value != initial;
                    hint.Text = valid || string.IsNullOrWhiteSpace(input.Text) ? guide : UiLanguage.Text("Saisissez une capacité positive ou nulle.", "Enter a non-negative capacity.");
                };
                apply.Click += (_, _) =>
                {
                    if (document != instance || current != plant || owner.Document != instance.Root.Document ||
                        !TryCapacity(out var value) || value == initial)
                        return;
                    var serialized = value?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "INF";
                    constraint ??= instance.AddChild(owner, member!);
                    if (cell is not null)
                        cell.Value = serialized;
                    else
                        for (var index = cells.Length; index < horizon; index++)
                            constraint.Add(new XElement("values", index == period - 1 ? serialized : "INF"));
                    Changed($"Capacité régulière · {SiteName(owner)} · Période {period}");
                    needsRefresh = true;
                    RefreshReports();
                };
                details.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, apply } });
                details.Children.Add(hint);

                bool TryCapacity(out double? value)
                {
                    value = null;
                    if (string.IsNullOrWhiteSpace(input.Text))
                        return true;
                    if (!TryDemandQuantity(input.Text, out var amount))
                        return false;
                    value = amount;
                    return true;
                }
            }

            void AddConsumptionEditor(int period, int itemId, double initial, string label)
            {
                var chain = instance.Root.Element("supplyChain")!;
                var matches = GuidedSupplyNetwork.Records(chain, "productionCharacteristics").Where(record =>
                    GuidedSupplyNetwork.Id(record, "itemId") == itemId && record.Element("workCenter") is { } reference &&
                    GuidedSupplyNetwork.Id(reference, "plantId") == plantId &&
                    GuidedSupplyNetwork.Id(reference, "workCenterId") == selectedCenterId).Take(2).ToArray();
                if (matches is not [var owner])
                    return;
                const string memberName = "unitCapacityConsumption";
                var series = owner.Element(memberName);
                var cells = series?.Elements("values").ToArray() ?? [];
                var member = instance.Members(owner).FirstOrDefault(entry => !entry.IsAttribute && entry.Name == memberName);
                if (owner.Elements(memberName).Skip(1).Any() ||
                    (series is null ? member is null : cells.Length != horizon || cells.Any(cell => cell.HasElements)))
                    return;

                var input = new TextBox
                {
                    Header = UiLanguage.Text("Consommation unitaire", "Unit usage"),
                    Text = initial.ToString("R", System.Globalization.CultureInfo.CurrentCulture),
                    Width = 158
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, $"Consommation unitaire · {label} · Période {period}");
                NumericInput.Filter(input, NumericInput.NumberKind.Decimal, scientific: true);
                var apply = UiLanguage.Attach(new Button { IsEnabled = false, VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Appliquer", "Apply");
                var hint = CapacityText("");
                input.TextChanged += (_, _) =>
                {
                    var valid = TryDemandQuantity(input.Text, out var amount);
                    apply.IsEnabled = valid && amount != initial;
                    hint.Text = valid ? "" : UiLanguage.Text("Saisissez une valeur positive ou nulle.", "Enter a non-negative value.");
                };
                apply.Click += (_, _) =>
                {
                    if (document != instance || current != plant || owner.Document != instance.Root.Document ||
                        !TryDemandQuantity(input.Text, out var value) || value == initial)
                        return;
                    var serialized = value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                    if (series is null)
                    {
                        series = instance.AddChild(owner, member!);
                        series.Add(Enumerable.Range(1, horizon)
                            .Select(index => new XElement("values", index == period ? serialized : "1")));
                    }
                    else
                        cells[period - 1].Value = serialized;
                    Changed($"Consommation unitaire · {label} · Période {period}");
                    needsRefresh = true;
                    RefreshReports();
                };
                details.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, apply } });
                details.Children.Add(hint);
            }
        };
        return button;
    }

    private static LotSizingSolution ReadCapacityPlan(string path)
    {
        var xml = File.ReadAllText(path);
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        reader.MoveToContent();
        if (reader.LocalName == "lotSizingInstance")
        {
            var resolved = LotSizingInstanceXmlSerializer.DeserializeFromString(xml, false, false);
            return resolved.BestKnownResult?.DetailedSolution
                ?? throw new InvalidDataException("Le meilleur résultat de cette instance ne contient pas de plan détaillé.");
        }

        return new LotSizingSolutionXmlSerializer().DeserializeFromString(xml);
    }
}
