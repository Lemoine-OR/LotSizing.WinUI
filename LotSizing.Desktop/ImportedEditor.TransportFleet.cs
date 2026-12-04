using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private FrameworkElement RenderFleet(XElement chain, XElement resource, Action refresh)
    {
        var sites = GuidedSupplyNetwork.From(chain.Parent!).Sites
            .Select(site => (Key: TransportFleet.Warehouse(site), Name: NetworkDiagram.Name(site)))
            .Where(site => site.Key is not null).GroupBy(site => site.Key!)
            .Where(group => group.Count() == 1)
            .Select(group => (Key: group.Key, group.Single().Name)).ToArray();
        var keys = sites.Select(site => site.Key).ToHashSet();
        var names = sites.ToDictionary(site => site.Key, site => site.Name);
        var readable = TransportFleet.TryRead(resource, out var fleet);
        var problem = readable ? fleet?.Check(keys) : UiLanguage.Text("Les données de flotte sont illisibles.", "Fleet data cannot be read.");
        var card = new StackPanel { Spacing = 6 };
        card.Children.Add(SiteSectionTitle(UiLanguage.Text("Flotte physique", "Physical fleet"), Symbol.Map));
        card.Children.Add(CapacityText(UiLanguage.Text("Données de l’instance. La planification utilise la capacité globale existante.", "Instance data. Planning uses the existing aggregate capacity.")));
        if (fleet is not null && problem is null)
        {
            card.Children.Add(CapacityText(UiTransportPurchasingObjectiveCatalog.Format("{0} véhicules · {1} par véhicule", "{0} vehicles · {1} per vehicle", fleet.VehicleCount, fleet.CapacityPerVehicle)));
            card.Children.Add(CapacityText(UiLanguage.Text("Répartition initiale : ", "Initial allocation: ") + string.Join(" · ",
                fleet.InitialAllocation.Select(row => $"{names[row.Warehouse]} : {row.Count}"))));
            card.Children.Add(CapacityText(fleet.EmptyMovements.Length == 0 ? UiLanguage.Text("Aucun déplacement à vide déclaré.", "No empty trips recorded.") :
                string.Join(" · ", fleet.EmptyMovements.Select(move =>
                    UiTransportPurchasingObjectiveCatalog.Format("{0} → {1} : {2} p.", "{0} → {1}: {2} periods", names[move.Origin], names[move.Destination], move.Duration)))));
            card.Children.Add(CapacityText(UiLanguage.Text("✓ Répartition et déplacements cohérents", "✓ Allocation and empty trips are consistent")));
        }
        else
            card.Children.Add(CapacityText(problem is null ? UiLanguage.Text("Aucune flotte physique renseignée.", "No physical fleet recorded.") :
                UiTransportPurchasingObjectiveCatalog.FleetProblem(problem)));

        var edit = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Configurer la flotte", "Configure fleet");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { edit } };
        if (!readable || fleet is not null)
        {
            var remove = new Button { Content = UiLanguage.Text("Retirer la flotte", "Remove fleet") };
            actions.Children.Add(remove);
            remove.Click += async (_, _) =>
            {
                var instance = document;
                if (busy || instance is null)
                    return;
                var confirm = new ContentDialog { XamlRoot = XamlRoot, Title = UiLanguage.Text("Retirer les données de flotte ?", "Remove fleet data?"),
                    Content = CapacityText(UiTransportPurchasingObjectiveCatalog.Format("{0} · Les liaisons et la capacité globale sont conservées.", "{0} · Existing lanes and aggregate capacity are preserved.", SiteName(resource))),
                    PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Close };
                if (await confirm.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                    resource.Document != chain.Document)
                    return;
                TransportFleet.Remove(resource);
                Changed(UiTransportPurchasingObjectiveCatalog.Format("Retrait de la flotte · {0}", "Fleet removed · {0}", SiteName(resource)));
                refresh();
            };
        }
        card.Children.Add(actions);
        edit.Click += async (_, _) => await Edit();
        return InspectorCard(card);

        async Task Edit()
        {
            var instance = document;
            if (busy || instance is null)
                return;
            var vehicleCount = UiLanguage.Attach(new TextBox { Text = fleet?.VehicleCount.ToString() ?? "" }, TextBox.HeaderProperty, "Nombre de véhicules", "Number of vehicles");
            var capacity = new TextBox { Header = UiLanguage.Text("Capacité par véhicule (unité de capacité du moyen)", "Capacity per vehicle (resource capacity units)"),
                Text = fleet?.CapacityPerVehicle.ToString(CultureInfo.CurrentCulture) ?? "" };
            NumericInput.Filter(vehicleCount, NumericInput.NumberKind.Integer);
            NumericInput.Filter(capacity, NumericInput.NumberKind.Decimal);
            var fleetSettings = new StackPanel { Spacing = 8, Children = { vehicleCount, capacity,
                SiteSectionTitle(UiLanguage.Text("Répartition initiale", "Initial allocation"), Symbol.Map) } };
            var settings = new Expander { Header = UiLanguage.Text("Véhicules et répartition initiale", "Vehicles and initial allocation"), Content = fleetSettings,
                IsExpanded = fleet is null, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var form = new StackPanel { Spacing = 9 };
            var allocations = sites.Select(site =>
            {
                var input = new TextBox { Header = site.Name, Text = (fleet?.InitialAllocation?
                    .FirstOrDefault(row => row?.Warehouse == site.Key)?.Count ?? 0).ToString() };
                NumericInput.Filter(input, NumericInput.NumberKind.Integer);
                fleetSettings.Children.Add(input);
                return (site.Key, Input: input);
            }).ToArray();
            const double rowHeight = 42;
            const double columnWidth = 116;
            var matrix = new Grid { ColumnSpacing = 5, RowSpacing = 5 };
            var columns = new Grid { ColumnSpacing = 5 };
            var origins = new Grid { RowSpacing = 5 };
            var viewport = new Grid { ColumnSpacing = 5, RowSpacing = 5,
                Height = Math.Min(330, rowHeight + 5 + Math.Max(1, sites.Length) * (rowHeight + 5)) };
            viewport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            viewport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            viewport.RowDefinitions.Add(new RowDefinition { Height = new GridLength(rowHeight) });
            viewport.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var scroller = new ScrollViewer { HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Enabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = matrix };
            var top = new ScrollViewer { HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                IsHitTestVisible = false, Content = columns };
            var left = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollMode = ScrollMode.Enabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                IsHitTestVisible = false, Content = origins };
            scroller.ViewChanged += (_, _) =>
            {
                top.ChangeView(scroller.HorizontalOffset, null, null, true);
                left.ChangeView(null, scroller.VerticalOffset, null, true);
            };
            PutIn(viewport, Header(UiLanguage.Text("Départ / Arrivée", "Origin / Destination")), 0, 0);
            PutIn(viewport, top, 0, 1);
            PutIn(viewport, left, 1, 0);
            PutIn(viewport, scroller, 1, 1);
            var durations = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Durées", "Travel times");
            var prices = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Coûts par véhicule", "Costs per vehicle");
            var guidance = CapacityText("");
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { durations, prices } };
            var mirror = new CheckBox { Content = UiLanguage.Text("Recopier la durée dans le sens inverse", "Copy travel time to the reverse direction") };
            var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
            form.Children.Add(tabs);
            form.Children.Add(guidance);
            form.Children.Add(mirror);
            form.Children.Add(viewport);
            form.Children.Add(error);
            form.Children.Add(settings);
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiBusinessLanguageCatalog.Format("Distancier à vide · {0}", "Empty-trip matrix · {0}", SiteName(resource)),
                PrimaryButtonText = UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"),
                Content = new ScrollViewer { MaxHeight = Math.Max(240, Math.Min(650, XamlRoot.Size.Height - 180)), Content = form } };
            var width = Math.Max(340, Math.Min(870, XamlRoot.Size.Width - 48));
            dialog.Resources["ContentDialogMaxWidth"] = width;
            form.Width = width - 54;
            var cells = new Dictionary<(FleetWarehouse From, FleetWarehouse To), (TextBox Duration, TextBox Cost)>();
            var initialMoves = (fleet?.EmptyMovements ?? []).Where(move => move is not null)
                .ToLookup(move => (move.Origin, move.Destination));
            var legacyMoves = fleet?.EmptyMovements ?? [];
            var unlisted = legacyMoves.Length - initialMoves.Count(group =>
                group.Key.Origin != group.Key.Destination &&
                keys.Contains(group.Key.Origin) && keys.Contains(group.Key.Destination));
            var discard = new CheckBox
            {
                Content = UiBusinessLanguageCatalog.Format("Retirer les trajets non représentables ({0})", "Remove trips that cannot be shown ({0})", unlisted),
                Visibility = unlisted > 0 ? Visibility.Visible : Visibility.Collapsed
            };
            form.Children.Insert(form.Children.Count - 2, discard);
            discard.Checked += (_, _) => Update();
            discard.Unchecked += (_, _) => Update();
            var scriptedValues = new Dictionary<TextBox, string>();
            var cellTiles = new Dictionary<TextBox, (Border Tile, Border NoEntry)>();
            var editingCosts = false;
            var mirrorCosts = false;
            var mirrorDurations = false;
            var switchingMode = false;

            for (var index = 0; index < sites.Length; index++)
            {
                matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(columnWidth) });
                matrix.RowDefinitions.Add(new RowDefinition { Height = new GridLength(rowHeight) });
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(columnWidth) });
                origins.RowDefinitions.Add(new RowDefinition { Height = new GridLength(rowHeight) });
                PutIn(columns, Header(sites[index].Name), 0, index);
                PutIn(origins, Header(sites[index].Name), index, 0);
            }
            for (var origin = 0; origin < sites.Length; origin++)
            {
                for (var destination = 0; destination < sites.Length; destination++)
                {
                    if (origin == destination)
                    {
                        PutIn(matrix, Header("—"), origin, destination);
                        continue;
                    }
                    var from = sites[origin];
                    var to = sites[destination];
                    var key = (from.Key, to.Key);
                    var input = new TextBox { Text = initialMoves[key].FirstOrDefault()?.Duration.ToString() ?? "" };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, UiTransportPurchasingObjectiveCatalog.Format("{0} → {1}, durée en périodes", "{0} → {1}, travel time in periods", from.Name, to.Name));
                    NumericInput.Filter(input, NumericInput.NumberKind.Integer);
                    input.MinWidth = 0;
                    input.TextAlignment = TextAlignment.Right;
                    var cost = new TextBox { MinWidth = 0, TextAlignment = TextAlignment.Right, Text = initialMoves[key].FirstOrDefault()?.CostPerVehicle?.ToString(CultureInfo.CurrentCulture) ?? "" };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(cost, UiTransportPurchasingObjectiveCatalog.Format("{0} → {1}, coût par véhicule", "{0} → {1}, cost per vehicle", from.Name, to.Name));
                    NumericInput.Filter(cost, NumericInput.NumberKind.Decimal);
                    cells.Add(key, (input, cost));
                    var noEntry = new Border
                    {
                        Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
                        Background = Brush(183, 40, 52), HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                        IsHitTestVisible = false,
                        Child = new Border
                        {
                            Width = 10, Height = 3, CornerRadius = new CornerRadius(1),
                            Background = Brush(255, 255, 255), HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    var tile = new Border
                    {
                        CornerRadius = new CornerRadius(6), Padding = new Thickness(3),
                        BorderThickness = new Thickness(2), Child = new Grid { Children = { input, cost, noEntry } }
                    };
                    cellTiles.Add(input, (tile, noEntry));
                    PutIn(matrix, tile, origin, destination);
                    var menu = new MenuFlyout();
                    var forbid = new MenuFlyoutItem { Text = UiLanguage.Text("Interdire le trajet", "Disallow trip") };
                    var allow = new MenuFlyoutItem { Text = UiLanguage.Text("Renseigner une durée pour autoriser", "Enter a travel time to allow this trip") };
                    var copy = new MenuFlyoutItem { Text = UiLanguage.Text("Copier le coût dans le sens inverse", "Copy cost to the reverse direction") };
                    menu.Items.Add(forbid);
                    menu.Items.Add(allow);
                    menu.Items.Add(copy);
                    menu.Opening += (_, _) =>
                    {
                        var active = input.Text.Length > 0;
                        forbid.IsEnabled = active;
                        allow.IsEnabled = !active;
                        copy.IsEnabled = active && cost.Text.Length > 0 &&
                            cells.TryGetValue((to.Key, from.Key), out var reverse) && reverse.Duration.Text.Length > 0;
                    };
                    tile.ContextFlyout = input.ContextFlyout = cost.ContextFlyout = menu;
                    forbid.Click += (_, _) =>
                    {
                        SetDraft(cost, "");
                        SetDraft(input, "");
                        RefreshCells();
                        Update();
                    };
                    allow.Click += (_, _) =>
                    {
                        editingCosts = false;
                        RefreshCells();
                        input.Focus(FocusState.Programmatic);
                    };
                    copy.Click += (_, _) =>
                    {
                        if (cells.TryGetValue((to.Key, from.Key), out var reverse) && reverse.Duration.Text.Length > 0)
                            SetDraft(reverse.Cost, cost.Text);
                        Update();
                    };
                    cost.TextChanged += (_, _) =>
                    {
                        if (IsScriptedChange(cost))
                            return;
                        if (editingCosts && mirrorCosts &&
                            cells.TryGetValue((to.Key, from.Key), out var reverse) && reverse.Duration.Text.Length > 0)
                        {
                            SetDraft(reverse.Cost, cost.Text);
                        }
                        Update();
                    };
                    input.TextChanged += (_, _) =>
                    {
                        if (IsScriptedChange(input))
                            return;
                        if (!editingCosts && mirror.IsChecked == true && cells.TryGetValue((to.Key, from.Key), out var reverse))
                        {
                            SetDraft(reverse.Duration, input.Text);
                        }
                        RefreshCells();
                        Update();
                    };
                }
            }
            mirror.Checked += (_, _) => SetMirror(true);
            mirror.Unchecked += (_, _) => SetMirror(false);
            void SetMirror(bool enabled)
            {
                if (switchingMode) return;
                if (editingCosts) mirrorCosts = enabled;
                else mirrorDurations = enabled;
            }
            durations.Click += (_, _) => { editingCosts = false; RefreshCells(); };
            prices.Click += (_, _) => { editingCosts = true; RefreshCells(); };
            RefreshCells();
            vehicleCount.TextChanged += (_, _) => Update();
            capacity.TextChanged += (_, _) => Update();
            foreach (var row in allocations)
                row.Input.TextChanged += (_, _) => Update();
            Update();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                resource.Document != chain.Document || Read(out var result) is not null || result is null)
                return;
            result.Save(resource);
            Changed(UiTransportPurchasingObjectiveCatalog.Format("Flotte · {0}", "Fleet · {0}", SiteName(resource)));
            refresh();

            FrameworkElement Header(string text) => new Border
            {
                Background = Brush(229, 237, 247), CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 6, 6),
                Child = new TextBlock { Text = text, Foreground = Brush(28, 53, 85),
                    TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center }
            };

            void RefreshCells()
            {
                var accent = (Style)Application.Current.Resources["AccentButtonStyle"];
                durations.Style = editingCosts ? null : accent;
                prices.Style = editingCosts ? accent : null;
                switchingMode = true;
                mirror.Content = editingCosts ? UiLanguage.Text("Recopier le coût si le trajet inverse est autorisé", "Copy the cost if the reverse trip is allowed") : UiLanguage.Text("Recopier la durée dans le sens inverse", "Copy travel time to the reverse direction");
                mirror.IsChecked = editingCosts ? mirrorCosts : mirrorDurations;
                switchingMode = false;
                guidance.Text = editingCosts
                    ? UiLanguage.Text("Coût par véhicule et par sens. Une valeur vide vaut zéro pour un trajet autorisé.", "Cost per vehicle and direction. An empty value is zero for an allowed trip.")
                    : UiLanguage.Text("Durées en périodes. Une case vide indique qu’aucun trajet direct n’est autorisé.", "Travel times are in periods. An empty cell means no direct trip is allowed.");
                foreach (var cell in cells.Values)
                {
                    var active = cell.Duration.Text.Length > 0;
                    cell.Duration.Visibility = editingCosts ? Visibility.Collapsed : Visibility.Visible;
                    cell.Cost.Visibility = editingCosts ? Visibility.Visible : Visibility.Collapsed;
                    cell.Cost.IsEnabled = active || cell.Cost.Text.Length > 0;
                    var (tile, noEntry) = cellTiles[cell.Duration];
                    noEntry.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
                    tile.Background = active ? Brush(218, 237, 253) : Brush(253, 229, 231);
                    tile.BorderBrush = active ? Brush(175, 211, 241) : Brush(205, 95, 102);
                    ToolTipService.SetToolTip(tile, active ? UiLanguage.Text("Trajet autorisé · clic droit pour les actions", "Trip allowed · right-click for actions") :
                        UiLanguage.Text("Trajet interdit · renseignez une durée dans la vue Durées", "Trip disallowed · enter a travel time in Travel times"));
                }
            }

            static void PutIn(Grid grid, FrameworkElement control, int row, int column)
            {
                Grid.SetRow(control, row);
                Grid.SetColumn(control, column);
                grid.Children.Add(control);
            }

            void SetDraft(TextBox input, string value)
            {
                if (input.Text == value)
                    return;
                scriptedValues[input] = value;
                input.Text = value;
            }

            bool IsScriptedChange(TextBox input) =>
                scriptedValues.Remove(input, out var expected) && input.Text == expected;

            void Update()
            {
                var message = Read(out _);
                error.Message = message ?? "";
                error.IsOpen = message is not null;
                dialog.IsPrimaryButtonEnabled = message is null;
            }

            string? Read(out TransportFleet? result)
            {
                result = null;
                if (unlisted > 0 && discard.IsChecked != true)
                    return UiLanguage.Text("Des trajets en double, sur la diagonale ou liés à un entrepôt absent ne figurent pas dans la grille. Confirmez leur retrait pour appliquer.", "Duplicate trips, trips on the diagonal and trips involving a missing warehouse are excluded from the grid. Confirm their removal to apply.");
                if (!TryTransportDelay(vehicleCount.Text, out var count) ||
                    !NumericEntry.TryNonNegativeDecimal(capacity.Text, out var unit))
                    return UiLanguage.Text("Renseignez le nombre de véhicules et la capacité par véhicule.", "Enter the number of vehicles and the capacity per vehicle.");
                var initial = new List<FleetAllocation>();
                foreach (var row in allocations)
                {
                    if (!TryTransportDelay(row.Input.Text, out var number))
                        return UiLanguage.Text("Saisissez un nombre entier de véhicules pour chaque entrepôt.", "Enter a whole number of vehicles for each warehouse.");
                    if (number > 0)
                        initial.Add(new(row.Key, number));
                }
                var movements = new List<FleetMovement>();
                foreach (var (route, cell) in cells)
                {
                    if (cell.Duration.Text.Length == 0)
                    {
                        if (cell.Cost.Text.Length > 0)
                            return UiTransportPurchasingObjectiveCatalog.Format("Renseignez la durée pour {0} → {1} ou effacez son coût.", "Enter a travel time for {0} → {1} or clear its cost.", names[route.From], names[route.To]);
                        continue;
                    }
                    if (!TryTransportDelay(cell.Duration.Text, out var duration) || duration <= 0)
                        return UiTransportPurchasingObjectiveCatalog.Format("La durée {0} → {1} doit être strictement positive.", "Travel time for {0} → {1} must be greater than zero.", names[route.From], names[route.To]);
                    decimal? cost = null;
                    if (cell.Cost.Text.Length > 0)
                    {
                        if (!NumericEntry.TryNonNegativeDecimal(cell.Cost.Text, out var value))
                            return UiTransportPurchasingObjectiveCatalog.Format("Le coût {0} → {1} doit être positif ou nul.", "Cost for {0} → {1} must be zero or greater.", names[route.From], names[route.To]);
                        cost = value;
                    }
                    movements.Add(new(route.From, route.To, duration, cost));
                }
                result = new(count, unit, initial.ToArray(), movements.ToArray());
                return result.Check(keys) is { } fleetIssue ? UiTransportPurchasingObjectiveCatalog.FleetProblem(fleetIssue) : null;
            }
        }
    }
}
