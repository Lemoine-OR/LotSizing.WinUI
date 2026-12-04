using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using System.Xml.Linq;
using LotSizing.Validation;

namespace LotSizing.Desktop;

internal static class NetworkDiagram
{
    private const double Width = 1060;
    private const double NodeWidth = 204;
    private const double NodeHeight = 80;

    public static FrameworkElement Create(GuidedSupplyNetwork network, Action<XElement> open,
        Action<XElement, XElement> openAssignment, Action addSite,
        Func<SupplySite, SupplySite, FlowOffer?> offer, Action<SupplySite, SupplySite> createFlow,
        NetworkLayout layout, Action persist, XElement? selection, out Action<XElement> selectRecord)
    {
        var surface = new StackPanel { Spacing = 12 };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var add = new Button { Content = UiLanguage.Text("Ajouter un site", "Add a site"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        var connect = new ToggleButton { Content = UiLanguage.Text("Relier deux sites", "Connect two sites") };
        var organize = new Button { Content = UiLanguage.Text("Organiser automatiquement", "Auto-arrange"), IsEnabled = network.Sites.Count > 0 };
        var arrangeStatus = new InfoBar { IsClosable = true, Severity = InfoBarSeverity.Informational };
        IReadOnlyDictionary<SupplySite, NetworkPosition>? unsavedPositions = null;
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        SupplySite? origin = null;
        add.Click += (_, _) => addSite();
        toolbar.Children.Add(add);
        toolbar.Children.Add(connect);
        toolbar.Children.Add(organize);
        var visibleKinds = Enum.GetValues<FlowKind>().Where(kind => kind != FlowKind.Ownership).ToArray();
        var filter = new ComboBox
        {
            Header = UiLanguage.Text("Flux affichés", "Displayed flows"), SelectedIndex = -1,
            ItemsSource = new[] { UiLanguage.Text("Tous les flux", "All flows") }.Concat(visibleKinds.Select(FlowLabel)).Append(UiLanguage.Text("Trajets à vide", "Empty trips")).ToArray()
        };
        var sitesByWarehouse = network.Sites.Where(site => TransportFleet.Warehouse(site) is not null)
            .GroupBy(site => TransportFleet.Warehouse(site)!).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        var emptyTrips = new List<(SupplyFlow Flow, string Title)>();
        var chain = network.Sites.FirstOrDefault()?.Record.Document?.Root?.Element("supplyChain");
        if (chain is not null)
        {
            foreach (var resource in GuidedSupplyNetwork.Records(chain, "transportResources"))
            {
                if (!TransportFleet.TryRead(resource, out var fleet) || fleet is null)
                    continue;
                foreach (var trip in fleet.EmptyMovements)
                {
                    if (!sitesByWarehouse.TryGetValue(trip.Origin, out var from) ||
                        !sitesByWarehouse.TryGetValue(trip.Destination, out var to))
                        continue;
                    var cost = trip.CostPerVehicle ?? 0;
                    emptyTrips.Add((new SupplyFlow(FlowKind.TransportLane, from, to, resource),
                        UiLanguage.Text($"{Name(from)} → {Name(to)} · À vide · {(string?)resource.Attribute("name")} · {trip.Duration} p. · {cost} par véhicule", $"{Name(from)} → {Name(to)} · Empty · {(string?)resource.Attribute("name")} · {trip.Duration} periods · {cost} per vehicle")));
                }
            }
        }
        var focusedSite = network.Sites.FirstOrDefault(site => ReferenceEquals(site.Record, selection));
        var directionFilter = new ComboBox
        {
            Header = focusedSite is null ? "Sens · sélectionnez un site" : UiLanguage.Text($"Sens · {Name(focusedSite)}", $"Direction · {Name(focusedSite)}"),
            ItemsSource = new[] { UiLanguage.Text("Les deux", "Both"), UiLanguage.Text("Entrées", "Incoming"), UiLanguage.Text("Sorties", "Outgoing") },
            SelectedIndex = 0, IsEnabled = focusedSite is not null
        };
        var emptyIndex = visibleKinds.Length + 1;
        var board = new Canvas { Width = Width, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var groupsLayer = new Canvas { IsHitTestVisible = false };
        var edgeLayer = new Canvas { IsHitTestVisible = true };
        var labelLayer = new Canvas();
        var viewport = new Canvas();
        var scale = new ScaleTransform();
        board.RenderTransform = scale;
        viewport.Children.Add(board);
        var zoomOut = new Button { Content = "−" };
        var zoomIn = new Button { Content = "+" };
        var resetZoom = new Button();
        AutomationProperties.SetName(zoomOut, UiLanguage.Text("Réduire le zoom", "Zoom out"));
        AutomationProperties.SetName(zoomIn, UiLanguage.Text("Agrandir le zoom", "Zoom in"));
        AutomationProperties.SetName(resetZoom, UiLanguage.Text("Rétablir le zoom à 100 %", "Reset zoom to 100%"));
        toolbar.Children.Add(zoomOut);
        toolbar.Children.Add(resetZoom);
        toolbar.Children.Add(zoomIn);
        zoomOut.Click += (_, _) => ChangeZoom(-0.25);
        zoomIn.Click += (_, _) => ChangeZoom(0.25);
        resetZoom.Click += (_, _) => ChangeZoom(1 - layout.Zoom);
        board.PointerWheelChanged += (_, args) =>
        {
            if ((args.KeyModifiers & Windows.System.VirtualKeyModifiers.Control) == 0)
                return;
            var delta = args.GetCurrentPoint(board).Properties.MouseWheelDelta;
            if (delta != 0)
                ChangeZoom(Math.Sign(delta) * .25);
            args.Handled = true;
        };
        var keys = network.Sites.Select(NetworkLayout.SiteKey).Where(key => key is not null)
            .GroupBy(key => key!, StringComparer.Ordinal).Where(group => group.Count() == 1)
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        surface.Children.Add(toolbar);
        surface.Children.Add(arrangeStatus);
        surface.Children.Add(hint);
        surface.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { filter, directionFilter } });
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        for (var index = 0; index < visibleKinds.Length; index++)
        {
            var kind = visibleKinds[index];
            var selectedIndex = index + 1;
            var count = network.Flows.Count(flow => flow.Kind == kind);
            if (count == 0)
                continue;
            var text = kind == FlowKind.TransportLane ? UiLanguage.Text("Transport entre entrepôts", "Warehouse-to-warehouse transport") : FlowLabel(kind);
            var chip = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new Rectangle { Width = 15, Height = 3, Fill = FlowColor(kind), VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = $"{text} · {count}" }
                    }
                }
            };
            AutomationProperties.SetName(chip, UiLanguage.Text($"{text}, {count} flux", $"{text}, {count} flows"));
            chip.Click += (_, _) => filter.SelectedIndex = filter.SelectedIndex == selectedIndex ? 0 : selectedIndex;
            legend.Children.Add(chip);
        }
        if (legend.Children.Count > 0)
            surface.Children.Add(legend);
        surface.Children.Add(new Border
        {
            Child = viewport, CornerRadius = new CornerRadius(10),
            Background = Brush(237, 245, 253), BorderBrush = Brush(197, 218, 240), BorderThickness = new Thickness(1)
        });
        if (network.Unresolved.Count > 0)
        {
            surface.Children.Add(new TextBlock
            {
                Text = UiLanguage.Text("Références à corriger", "References to fix"), Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"]
            });
            foreach (var row in network.Unresolved)
                surface.Children.Add(LinkButton(row.Label, row.Record, open));
        }
        connect.Checked += (_, _) => { organize.IsEnabled = false; Draw(); };
        connect.Unchecked += (_, _) => { origin = null; organize.IsEnabled = network.Sites.Count > 0; Draw(); };
        organize.Click += (_, _) =>
        {
            var arranged = AutomaticNetworkLayout.Arrange(network, NodeHeight);
            if (arranged.Values.Any(point => point.Y > NetworkLayout.MaximumCoordinate || point.X > NetworkLayout.MaximumCoordinate))
            {
                arrangeStatus.Severity = InfoBarSeverity.Warning;
                arrangeStatus.Message = UiLanguage.Text("Ce réseau dépasse la taille prise en charge par l’organisation automatique.", "This network is too large to auto-arrange.");
                arrangeStatus.IsOpen = true;
                return;
            }
            foreach (var (site, point) in arranged)
            {
                var key = NetworkLayout.SiteKey(site);
                if (key is not null && keys.Contains(key))
                    layout.Positions[key] = point;
            }
            unsavedPositions = arranged;
            arrangeStatus.Severity = InfoBarSeverity.Informational;
            arrangeStatus.Message = UiLanguage.Text("Disposition réorganisée. Vous pouvez affiner les positions avec les poignées.", "Layout rearranged. Use the handles to fine-tune the positions.");
            arrangeStatus.IsOpen = true;
            Draw();
            persist();
        };
        Action<XElement>? selectOnBoard = null;
        selectRecord = record => selectOnBoard?.Invoke(record);
        directionFilter.SelectionChanged += (_, _) => Draw();
        filter.SelectionChanged += (_, _) => Draw();
        filter.SelectedIndex = 0;
        return surface;

        void ChangeZoom(double delta)
        {
            var zoom = Math.Clamp(layout.Zoom + delta, NetworkLayout.MinimumZoom, NetworkLayout.MaximumZoom);
            if (zoom == layout.Zoom)
                return;
            layout.Zoom = zoom;
            SizeViewport();
            persist();
        }

        void SizeViewport()
        {
            scale.ScaleX = scale.ScaleY = layout.Zoom;
            viewport.Width = board.Width * layout.Zoom;
            viewport.Height = board.Height * layout.Zoom;
            resetZoom.Content = $"{layout.Zoom:P0}";
            zoomOut.IsEnabled = layout.Zoom > NetworkLayout.MinimumZoom;
            zoomIn.IsEnabled = layout.Zoom < NetworkLayout.MaximumZoom;
        }

        void Draw()
        {
            selectOnBoard = null;
            board.Children.Clear();
            edgeLayer.Children.Clear();
            groupsLayer.Children.Clear();
            board.Children.Add(groupsLayer);
            board.Children.Add(edgeLayer);
            labelLayer.Children.Clear();
            board.Children.Add(labelLayer);
            var linking = connect.IsChecked == true;
            var allowed = !linking ? new HashSet<SupplySite>() : origin is SupplySite source
                ? network.Sites.Where(site => offer(source, site) is not null).ToHashSet()
                : network.Sites.Where(site => network.Sites.Any(target => offer(site, target) is not null)).ToHashSet();
            hint.Visibility = linking ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = origin is null
                ? allowed.Count > 0 ? UiLanguage.Text("Sélectionnez le site de départ.", "Select the origin site.") : UiLanguage.Text("Aucune liaison disponible. Vérifiez les sites, les articles et leurs stocks.", "No connection is available. Check the sites, items and their inventories.")
                : UiLanguage.Text($"Départ : {Name(origin)}. Sélectionnez une destination proposée.", $"Origin: {Name(origin)}. Select an available destination.");
            if (network.Sites.Count == 0)
            {
                board.Height = 90;
                SizeViewport();
                Place(board, new TextBlock
                {
                    Text = UiLanguage.Text("Aucun site dans l’instance. Cliquez sur Ajouter un site pour commencer.", "There are no sites in this instance. Select Add a site to get started."),
                    Foreground = Brush(31, 58, 87)
                }, 25, 28);
                return;
            }

            var positions = new Dictionary<SupplySite, Point>();
            var columnNames = new[] { UiLanguage.Text("Fournisseurs", "Suppliers"), UiLanguage.Text("Usines et entrepôts d’usine", "Plants and plant warehouses"), UiLanguage.Text("Entrepôts autonomes", "Standalone warehouses"), UiLanguage.Text("Centres de distribution", "Distribution centers") };
            var columnEnds = new double[4];
            for (var i = 0; i < columnNames.Length; i++)
            {
                columnEnds[i] = 54;
                Place(board, new TextBlock
                {
                    Text = columnNames[i], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = Brush(37, 66, 97)
                }, 26 + i * 263, 22);
            }

            foreach (var site in network.Sites)
            {
                var column = AutomaticNetworkLayout.Column(site);
                var key = NetworkLayout.SiteKey(site);
                positions[site] = key is not null && keys.Contains(key) && layout.Positions.TryGetValue(key, out var saved)
                    ? new Point(saved.X, saved.Y)
                    : unsavedPositions?.TryGetValue(site, out var arranged) == true
                        ? new Point(arranged.X, arranged.Y)
                        : new Point(26 + column * 263, columnEnds[column]);
                columnEnds[column] += 116;
            }
            const double warehouseOffset = NodeHeight + AutomaticNetworkLayout.PlantWarehouseGap;
            var warehousesByPlant = network.Flows.Where(flow => flow.Kind == FlowKind.Ownership)
                .ToDictionary(flow => flow.Origin, flow => flow.Destination);
            var warehouseSites = warehousesByPlant.Values.ToHashSet();
            foreach (var (plant, warehouse) in warehousesByPlant)
                positions[warehouse] = new Point(positions[plant].X, positions[plant].Y + warehouseOffset);

            var emptyMode = filter.SelectedIndex == emptyIndex;
            var emptyTitles = emptyMode ? emptyTrips.Where(trip => MatchesDirection(trip.Flow))
                .GroupBy(trip => trip.Flow).ToDictionary(group => group.Key, group => string.Join(" · ", group.Select(trip => trip.Title))) : [];
            var flows = emptyMode ? emptyTitles.Keys.ToArray() : network.Flows.Where(flow =>
                flow.Kind != FlowKind.Ownership &&
                (filter.SelectedIndex <= 0 || flow.Kind == visibleKinds[filter.SelectedIndex - 1]) &&
                MatchesDirection(flow)).ToArray();

            bool MatchesDirection(SupplyFlow flow) => focusedSite is null || directionFilter.SelectedIndex switch
            {
                1 => flow.Destination == focusedSite,
                2 => flow.Origin == focusedSite,
                _ => true
            };
            var baseBoardHeight = 185d;
            var highlights = new List<(SupplyFlow Flow, Action<bool, bool> Update)>();
            var cards = new Dictionary<SupplySite, Button>();

            selectOnBoard = Select;

            void Select(XElement record)
            {
                selection = record;
                var site = network.Sites.FirstOrDefault(candidate => ReferenceEquals(candidate.Record, record));
                if (site is not null && focusedSite != site)
                {
                    focusedSite = site;
                    directionFilter.IsEnabled = true;
                    directionFilter.Header = UiLanguage.Text($"Sens · {Name(site)}", $"Direction · {Name(site)}");
                    if (directionFilter.SelectedIndex > 0)
                    {
                        Draw();
                        return;
                    }
                }
                DrawEdges();
            }

            void ApplySelection()
            {
                foreach (var (flow, update) in highlights)
                {
                    var incident = IsIncident(flow, selection);
                    update(incident || ReferenceEquals(flow.Record, selection), incident);
                }

                if (linking)
                    return;
                foreach (var (site, card) in cards)
                {
                    var selected = ReferenceEquals(site.Record, selection);
                    card.Background = selected ? Brush(220, 237, 255) : Brush(255, 255, 255);
                    card.BorderBrush = selected ? Brush(15, 64, 158) : Brush(161, 190, 219);
                    card.BorderThickness = new Thickness(selected ? 2 : 1);
                }
            }

            void DrawEdges()
            {
                groupsLayer.Children.Clear();
                var groupBounds = new Dictionary<SupplySite, Rect>();
                foreach (var (plant, warehouse) in warehousesByPlant)
                    groupBounds[warehouse] = DrawPlantGroup(groupsLayer, positions[plant], positions[warehouse]);

                edgeLayer.Children.Clear();
                var transport = flows.Where(flow => !emptyMode && flow.Kind == FlowKind.TransportLane)
                    .ToLookup(flow => (flow.Origin, flow.Destination));
                var grouped = new HashSet<SupplyFlow>();
                var visible = new List<(SupplyFlow Flow, SupplyFlow[] Directions)>();
                foreach (var flow in flows)
                {
                    if (grouped.Contains(flow))
                        continue;
                    var opposite = flow.Kind == FlowKind.TransportLane
                        ? transport[(flow.Destination, flow.Origin)].Where(other => other != flow).ToArray()
                        : [];
                    if (opposite.Length == 0)
                    {
                        visible.Add((flow, []));
                        continue;
                    }
                    var pair = transport[(flow.Origin, flow.Destination)].Concat(opposite).ToArray();
                    foreach (var direction in pair)
                        grouped.Add(direction);
                    if (pair.Any(direction => ReferenceEquals(direction.Record, selection) || IsIncident(direction, selection)))
                        visible.AddRange(pair.Select(direction => (direction, Array.Empty<SupplyFlow>())));
                    else
                        visible.Add((flow, pair));
                }

                var routes = NetworkFlowRoutes.Route(visible.Select(entry => new FlowRouteInput(BoundsFor(entry.Flow.Origin),
                    BoundsFor(entry.Flow.Destination), AutomaticNetworkLayout.Column(entry.Flow.Origin),
                    AutomaticNetworkLayout.Column(entry.Flow.Destination))).ToArray());
                highlights.Clear();
                labelLayer.Children.Clear();
                var occupied = network.Sites.Select(BoundsFor).Distinct()
                    .Select(box => new Rect(box.X, box.Y, box.Width, box.Height)).ToList();
                var segments = routes.SelectMany(route => route.Zip(route.Skip(1))).Select(pair => LineBounds(pair.First, pair.Second)).ToArray();
                var labelsBottom = baseBoardHeight;
                for (var index = 0; index < visible.Count; index++)
                {
                    var (flow, directions) = visible[index];
                    var route = routes[index];
                    if (directions.Length > 0)
                    {
                        var title = $"{Name(flow.Origin)} ↔ {Name(flow.Destination)}";
                        void ChooseDirection(FrameworkElement anchor)
                        {
                            if (connect.IsChecked == true)
                                return;
                            var menu = new MenuFlyout();
                            foreach (var direction in directions)
                            {
                                var item = new MenuFlyoutItem { Text = $"{Name(direction.Origin)} → {Name(direction.Destination)}" };
                                item.Click += (_, _) => OpenFlow(direction.Record);
                                menu.Items.Add(item);
                            }
                            menu.ShowAt(anchor);
                        }

                        DrawFlow(edgeLayer, flow, route, OpenFlow, ChooseDirection, title);
                        labelsBottom = Math.Max(labelsBottom, DrawTransportBadge(labelLayer, flow, route,
                            occupied, segments, board.Width, baseBoardHeight, OpenFlow, OpenAssignment, ChooseDirection, title));
                        continue;
                    }

                    highlights.Add((flow, DrawFlow(edgeLayer, flow, route, OpenFlow,
                        title: emptyTitles.GetValueOrDefault(flow), emptyTrip: emptyMode)));
                    if (!emptyMode && flow.Kind == FlowKind.TransportLane)
                        labelsBottom = Math.Max(labelsBottom, DrawTransportBadge(labelLayer, flow, route,
                            occupied, segments, board.Width, baseBoardHeight, OpenFlow, OpenAssignment));
                }
                ApplySelection();
                board.Height = labelsBottom;
                groupsLayer.Height = edgeLayer.Height = labelLayer.Height = board.Height;
                SizeViewport();

                void OpenFlow(XElement record)
                {
                    if (connect.IsChecked == true)
                        return;
                    Select(record);
                    open(record);
                }

                void OpenAssignment(XElement lane, XElement assignment)
                {
                    if (connect.IsChecked == true)
                        return;
                    Select(lane);
                    openAssignment(lane, assignment);
                }

                NetworkBox BoundsFor(SupplySite site) => groupBounds.TryGetValue(site, out var group)
                    ? new NetworkBox(group.X, group.Y, group.Width, group.Height)
                    : new NetworkBox(positions[site].X, positions[site].Y, NodeWidth, NodeHeight);
            }

            void ResizeBoard()
            {
                board.Width = Math.Max(Width, positions.Values.Max(point => point.X) + NodeWidth + 40);
                baseBoardHeight = Math.Max(Math.Max(185, columnEnds.Max() + 18), positions.Values.Max(point => point.Y) + NodeHeight + 40);
                board.Height = baseBoardHeight;
                groupsLayer.Width = edgeLayer.Width = labelLayer.Width = board.Width;
                groupsLayer.Height = edgeLayer.Height = labelLayer.Height = board.Height;
                SizeViewport();
            }

            ResizeBoard();
            DrawEdges();

            foreach (var site in network.Sites)
            {
                var position = positions[site];
                var detail = site.Kind == SiteKind.DistributionCenter
                    ? $"{site.Demands.Count} {(site.Demands.Count == 1 ? UiLanguage.Text("série de demande", "demand series") : UiLanguage.Text("séries de demande", "demand series"))}"
                    : SiteLabel(site.Kind);
                var card = new Button
                {
                    Padding = new Thickness(10, 6, linking || warehouseSites.Contains(site) ? 9 : 27, 6), Width = NodeWidth, Height = NodeHeight,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Background = site == origin ? Brush(220, 237, 255) : Brush(255, 255, 255),
                    BorderBrush = linking && allowed.Contains(site) ? Brush(15, 133, 92) : Brush(161, 190, 219),
                    BorderThickness = new Thickness(linking && (allowed.Contains(site) || site == origin) ? 2 : 1),
                    Foreground = Brush(19, 47, 77),
                    IsEnabled = !linking || allowed.Contains(site) || site == origin
                };
                var text = new StackPanel { Spacing = 4 };
                text.Children.Add(new TextBlock
                {
                    Text = Name(site), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis
                });
                text.Children.Add(new TextBlock { Text = detail, FontSize = 12, Foreground = Brush(49, 88, 123) });
                text.VerticalAlignment = VerticalAlignment.Center;
                var content = new Grid { ColumnSpacing = 8 };
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                content.Children.Add(site.Kind == SiteKind.Supplier ? new Viewbox { Width = 46, Height = 46, Child = ImportedEditor.SupplierIcon(site.Record) } : Illustration(site.Kind));
                Grid.SetColumn(text, 1);
                content.Children.Add(text);
                card.Content = content;
                AutomationProperties.SetName(card, $"{Name(site)} · {detail}");
                card.Click += (_, _) =>
                {
                    if (!linking) { Select(site.Record); open(site.Record); return; }
                    if (site == origin) { origin = null; Draw(); return; }
                    if (origin is null) { origin = site; Draw(); return; }
                    createFlow(origin, site);
                };
                Place(board, card, position.X, position.Y);
                cards.Add(site, card);
            }
            ApplySelection();
            if (!linking)
            {
                foreach (var (site, card) in cards)
                {
                    var key = NetworkLayout.SiteKey(site);
                    if (warehouseSites.Contains(site) || key is null || !keys.Contains(key))
                        continue;

                    var warehouse = warehousesByPlant.GetValueOrDefault(site);
                    AddDragHandle(board, card, positions[site], warehouse is not null, point =>
                    {
                        positions[site] = point;
                        if (warehouse is not null)
                        {
                            var attached = new Point(point.X, point.Y + warehouseOffset);
                            positions[warehouse] = attached;
                            Canvas.SetLeft(cards[warehouse], attached.X);
                            Canvas.SetTop(cards[warehouse], attached.Y);
                        }
                        DrawEdges();
                    }, point =>
                    {
                        layout.Positions[key] = new NetworkPosition(point.X, point.Y);
                        if (warehouse is not null && NetworkLayout.SiteKey(warehouse) is string warehouseKey && keys.Contains(warehouseKey))
                        {
                            var attached = positions[warehouse];
                            layout.Positions[warehouseKey] = new NetworkPosition(attached.X, attached.Y);
                        }
                        ResizeBoard();
                        DrawEdges();
                        persist();
                    });
                }
            }

        }
    }

    private static Rect DrawPlantGroup(Canvas canvas, Point plant, Point warehouse)
    {
        const double border = 9;
        var x = Math.Max(0, plant.X - border);
        var y = Math.Max(0, plant.Y - border);
        var right = plant.X + NodeWidth + border;
        var bottom = warehouse.Y + NodeHeight + border;

        Place(canvas, new Border
        {
            Width = right - x, Height = bottom - y, CornerRadius = new CornerRadius(12),
            Background = Brush(224, 234, 251), BorderBrush = Brush(115, 143, 203),
            BorderThickness = new Thickness(1.5)
        }, x, y);
        return new Rect(x, y, right - x, bottom - y);
    }

    private static void AddDragHandle(Canvas board, Button card, Point initial, bool movesPlantGroup,
        Action<Point> move, Action<Point> commit)
    {
        const double insetX = NodeWidth - 27;
        const double insetY = 6;
        var grip = new Border
        {
            Width = 23, Height = 25, CornerRadius = new CornerRadius(4), Background = Brush(227, 239, 251),
            Child = new TextBlock
            {
                Text = "⠿", FontSize = 15, Foreground = Brush(42, 75, 112),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        var label = movesPlantGroup ? UiLanguage.Text("Déplacer l’usine et son entrepôt", "Move the plant and its warehouse") : UiLanguage.Text("Déplacer le site", "Move the site");
        ToolTipService.SetToolTip(grip, label);
        AutomationProperties.SetName(grip, label);
        var maximumY = NetworkLayout.MaximumCoordinate -
            (movesPlantGroup ? NodeHeight + AutomaticNetworkLayout.PlantWarehouseGap : 0);
        var position = initial;
        var startPosition = initial;
        var pointerStart = new Point();
        uint? captured = null;

        grip.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(board).Properties.IsLeftButtonPressed ||
                captured.HasValue || !grip.CapturePointer(args.Pointer))
                return;
            captured = args.Pointer.PointerId;
            pointerStart = args.GetCurrentPoint(board).Position;
            startPosition = position;
            grip.Background = Brush(201, 225, 251);
            args.Handled = true;
        };
        grip.PointerMoved += (_, args) =>
        {
            if (captured != args.Pointer.PointerId)
                return;
            var pointer = args.GetCurrentPoint(board).Position;
            position = new Point(
                Math.Clamp(startPosition.X + pointer.X - pointerStart.X, 0, NetworkLayout.MaximumCoordinate),
                Math.Clamp(startPosition.Y + pointer.Y - pointerStart.Y, 0, maximumY));
            Canvas.SetLeft(card, position.X);
            Canvas.SetTop(card, position.Y);
            Canvas.SetLeft(grip, position.X + insetX);
            Canvas.SetTop(grip, position.Y + insetY);
            move(position);
            args.Handled = true;
        };
        grip.PointerReleased += (_, args) =>
        {
            if (captured != args.Pointer.PointerId)
                return;
            Finish();
            grip.ReleasePointerCapture(args.Pointer);
            args.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) => Finish();
        grip.PointerCanceled += (_, _) => Finish();

        Place(board, grip, initial.X + insetX, initial.Y + insetY);

        void Finish()
        {
            if (!captured.HasValue)
                return;
            captured = null;
            grip.Background = Brush(227, 239, 251);
            if (position != startPosition)
                commit(position);
        }
    }

    private static bool IsIncident(SupplyFlow flow, XElement? record) =>
        ReferenceEquals(flow.Origin.Record, record) || ReferenceEquals(flow.Destination.Record, record);

    private static Action<bool, bool> DrawFlow(Canvas canvas, SupplyFlow flow, IReadOnlyList<NetworkPosition> route, Action<XElement> open,
        Action<FrameworkElement>? chooseDirection = null, string? title = null, bool emptyTrip = false)
    {
        var points = new PointCollection();
        foreach (var point in route)
            points.Add(new Point(point.X, point.Y));

        var end = points[^1];
        var color = emptyTrip ? Brush(109, 78, 144) : FlowColor(flow.Kind);
        var thickness = flow.Kind == FlowKind.TransportLane ? 3.1 : 2.5;

        var line = new Polyline
        {
            Points = points, Stroke = color, StrokeThickness = thickness
        };
        if (emptyTrip)
            line.StrokeDashArray = new DoubleCollection { 3, 2 };
        var penultimate = points[^2];
        var back = end.X > penultimate.X ? -8 : 8;
        var head = new Polygon { Fill = color, IsHitTestVisible = false };
        if (chooseDirection is not null)
        {
            var start = points[0];
            var tail = start.X < points[1].X ? 8 : -8;
            canvas.Children.Add(new Polygon
            {
                Fill = color, IsHitTestVisible = false,
                Points = new PointCollection { start, new(start.X + tail, start.Y - 4), new(start.X + tail, start.Y + 4) }
            });
        }
        var selectedInk = Brush(15, 64, 158);
        var selected = false;
        var hovered = false;
        var keepKindColor = false;
        canvas.Children.Add(line);
        canvas.Children.Add(head);
        line.PointerEntered += (_, _) => { hovered = true; Update(); };
        line.PointerExited += (_, _) => { hovered = false; Update(); };
        line.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(line).Properties.IsLeftButtonPressed)
                return;
            args.Handled = true;
            if (chooseDirection is null)
                open(flow.Record);
            else
                chooseDirection(line);
        };
        ToolTipService.SetToolTip(line, title ?? FlowTitle(flow));
        Update();
        return (value, preserveColor) =>
        {
            selected = value;
            keepKindColor = preserveColor;
            Update();
        };

        void Update()
        {
            line.Stroke = head.Fill = selected && !keepKindColor ? selectedInk : color;
            line.StrokeThickness = selected ? 7 : hovered ? 5 : thickness;
            var width = selected ? 7 : 4;
            var length = selected ? back * 1.5 : back;
            head.Points = new PointCollection { end, new(end.X + length, end.Y - width), new(end.X + length, end.Y + width) };
            Canvas.SetZIndex(line, selected ? 1 : 0);
            Canvas.SetZIndex(head, selected ? 1 : 0);
        }
    }


    private static double DrawTransportBadge(Canvas layer, SupplyFlow flow, IReadOnlyList<NetworkPosition> route,
        List<Rect> occupied, Rect[] segments, double boardWidth, double boardHeight, Action<XElement> open,
        Action<XElement, XElement> openAssignment, Action<FrameworkElement>? chooseDirection = null, string? title = null, bool emptyTrip = false)
    {
        var ink = FlowColor(FlowKind.TransportLane);
        var assignments = chooseDirection is null ? TransportAssignments(flow) : [];
        var badge = new StackPanel { Spacing = 3 };
        if (chooseDirection is not null)
        {
            var button = CreateButton(new TextBlock { Text = "↔", FontSize = 21 }, title!, () => { });
            button.Click += (_, _) => chooseDirection(button);
            badge.Children.Add(button);
        }
        else if (assignments.Length == 0)
            badge.Children.Add(CreateButton(FlowIcon(flow, 23), FlowTitle(flow), () => open(flow.Record)));

        foreach (var group in assignments.Chunk(4))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            foreach (var assignment in group)
            {
                var label = assignment.Record is null ? FlowTitle(flow) : $"{FlowTitle(flow)} · {assignment.Name}";
                var icon = new TextBlock { Text = assignment.Glyph, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 23 };
                row.Children.Add(CreateButton(icon, label, () =>
                {
                    if (assignment.Record is { } record)
                        openAssignment(flow.Record, record);
                    else
                        open(flow.Record);
                }));
            }
            badge.Children.Add(row);
        }

        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = badge.DesiredSize;

        Button CreateButton(FrameworkElement icon, string label, Action action)
        {
            var button = new Button
            {
                Content = icon, Width = 44, Height = 38,
                Background = Brush(247, 251, 255), BorderBrush = ink, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(0)
            };
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, label);
            button.Click += (_, _) => action();
            return button;
        }

        var anchors = route.Zip(route.Skip(1))
            .OrderByDescending(pair => Math.Abs(pair.First.X - pair.Second.X) + Math.Abs(pair.First.Y - pair.Second.Y))
            .SelectMany(pair => new[] { .5, .25, .75 }.Select(t => new Point(
                pair.First.X + (pair.Second.X - pair.First.X) * t,
                pair.First.Y + (pair.Second.Y - pair.First.Y) * t)))
            .Distinct().ToArray();
        var best = anchors[0];
        Rect? landing = null;
        foreach (var gap in new[] { 10, 24, 43, 68, 105, 145, 185 })
        {
            foreach (var anchor in anchors)
            {
                var candidates = new[]
                {
                    new Rect(anchor.X + gap, anchor.Y - size.Height / 2, size.Width, size.Height),
                    new Rect(anchor.X - gap - size.Width, anchor.Y - size.Height / 2, size.Width, size.Height),
                    new Rect(anchor.X - size.Width / 2, anchor.Y - gap - size.Height, size.Width, size.Height),
                    new Rect(anchor.X - size.Width / 2, anchor.Y + gap, size.Width, size.Height),
                    new Rect(anchor.X + gap, anchor.Y - gap - size.Height, size.Width, size.Height),
                    new Rect(anchor.X + gap, anchor.Y + gap, size.Width, size.Height),
                    new Rect(anchor.X - gap - size.Width, anchor.Y - gap - size.Height, size.Width, size.Height),
                    new Rect(anchor.X - gap - size.Width, anchor.Y + gap, size.Width, size.Height)
                };
                foreach (var candidate in candidates)
                {
                    if (candidate.Left >= 8 && candidate.Top >= 47 && candidate.Right <= boardWidth - 8 &&
                        candidate.Bottom <= boardHeight - 4 && !occupied.Any(box => Intersects(box, candidate, 5)) &&
                        !segments.Any(segment => Intersects(segment, candidate, 3)))
                    {
                        best = anchor;
                        landing = candidate;
                        break;
                    }
                }
                if (landing.HasValue)
                    break;
            }
            if (landing.HasValue)
                break;
        }

        // Dense diagrams can use the free strip below the nodes instead of covering another connection.
        if (landing is null)
        {
            var left = Math.Clamp(best.X - size.Width / 2, 8, boardWidth - size.Width - 8);
            var bottom = boardHeight - 12;
            var candidate = new Rect(left, bottom, size.Width, size.Height);
            while (occupied.Any(box => Intersects(box, candidate, 5)))
                candidate = new Rect(left, candidate.Y + size.Height + 8, size.Width, size.Height);
            landing = candidate;
        }

        var box = landing.Value;
        occupied.Add(box);
        var end = new Point(Math.Clamp(best.X, box.Left, box.Right), Math.Clamp(best.Y, box.Top, box.Bottom));
        layer.Children.Add(new Line
        {
            X1 = best.X, Y1 = best.Y, X2 = end.X, Y2 = end.Y, Stroke = ink, StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection { 2, 2 }, IsHitTestVisible = false
        });
        Place(layer, badge, box.X, box.Y);
        return Math.Max(boardHeight, box.Bottom + 10);
    }

    private static Rect LineBounds(NetworkPosition first, NetworkPosition second) =>
        new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    private static bool Intersects(Rect a, Rect b, double gap) =>
        a.Left < b.Right + gap && a.Right > b.Left - gap && a.Top < b.Bottom + gap && a.Bottom > b.Top - gap;

    private static (string Name, int? Delay, string Glyph, XElement? Record)[] TransportAssignments(SupplyFlow flow)
    {
        var chain = flow.Record.Document?.Root?.Element("supplyChain");
        if (chain is not null && ReferenceEquals(flow.Record.Parent, chain.Element("transportLanes")) &&
            GuidedSupplyNetwork.Id(flow.Record) is int laneId)
        {
            return GuidedSupplyNetwork.Records(chain, "transportAssignments")
                .Where(record => GuidedSupplyNetwork.Id(record, "laneId") == laneId)
                .Select(record =>
                {
                    var id = GuidedSupplyNetwork.Id(record, "transportResourceId");
                    var transport = GuidedSupplyNetwork.Records(chain, "transportResources")
                        .FirstOrDefault(candidate => GuidedSupplyNetwork.Id(candidate) == id);
                    var name = (string?)transport?.Attribute("name") ?? UiLanguage.Text($"Moyen {id}", $"Resource {id}");
                    return (name, GuidedSupplyNetwork.Id(record, "leadTime"), TransportVisual.Glyph(transport), (XElement?)record);
                }).ToArray();
        }

        var resource = flow.Record.Parent?.Parent;
        return resource?.Name == "transportResource"
            ? [((string?)resource.Attribute("name") ?? UiLanguage.Text("Moyen de transport", "Transport resource"), GuidedSupplyNetwork.Id(flow.Record, "leadTime"), TransportVisual.Glyph(resource), null)]
            : [];
    }

    internal static FrameworkElement FlowIcon(SupplyFlow flow, double size)
    {
        var modes = flow.Kind == FlowKind.TransportLane
            ? TransportAssignments(flow).Select(assignment => assignment.Glyph).Distinct().ToArray()
            : [];
        var glyph = flow.Kind switch
        {
            FlowKind.SupplierDelivery => "\U0001F4E6",
            FlowKind.DistributionSourcing => "\U0001F4E4",
            FlowKind.ReturnStream => "\u21A9",
            _ => modes.Length == 1 ? modes[0] : "\U0001F310"
        };
        return new TextBlock
        {
            Text = glyph, FontSize = size, Foreground = FlowColor(flow.Kind), VerticalAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Segoe UI Emoji")
        };
    }


    private static IReadOnlyList<string> TransportDetails(SupplyFlow flow)
    {
        var assignments = TransportAssignments(flow);
        return assignments.Length == 0 ? [UiLanguage.Text("Aucun moyen affecté", "No transport resource assigned")] : assignments.Select(assignment =>
            assignment.Delay is int periods
                ? UiLanguage.Text($"{assignment.Name} · {periods} période{(periods == 1 ? "" : "s")}", $"{assignment.Name} · {periods} period{(periods == 1 ? "" : "s")}")
                : UiLanguage.Text($"{assignment.Name} · Délai non renseigné", $"{assignment.Name} · Lead time missing")).ToArray();
    }


    internal static SolidColorBrush FlowColor(FlowKind kind) => kind switch
    {
        FlowKind.SupplierDelivery => Brush(21, 109, 129),
        FlowKind.DistributionSourcing => Brush(6, 122, 82),
        FlowKind.TransportLane => Brush(36, 97, 181),
        _ => Brush(148, 63, 156)
    };

    private static string FlowTitle(SupplyFlow flow)
    {
        var title = $"{Name(flow.Origin)} → {Name(flow.Destination)} · {FlowLabel(flow.Kind)}";
        var chain = flow.Record.Document?.Root?.Element("supplyChain");
        if (chain is null)
            return title;

        if (flow.Kind == FlowKind.TransportLane)
            return $"{title} · {string.Join(" ; ", TransportDetails(flow))}";

        if (GuidedSupplyNetwork.Id(flow.Record, "itemId") is int item)
            return $"{title} · {ReferenceName(chain, "items", item) ?? UiLanguage.Text($"Article {item}", $"Item {item}")}";
        return title;
    }

    private static string? ReferenceName(XElement chain, XName collection, int? id) =>
        (string?)GuidedSupplyNetwork.Records(chain, collection)
            .FirstOrDefault(record => GuidedSupplyNetwork.Id(record) == id)?.Attribute("name");

    private static Button LinkButton(string text, XElement record, Action<XElement> open)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => open(record);
        return button;
    }

    private static void Place(Canvas canvas, FrameworkElement item, double x, double y)
    {
        Canvas.SetLeft(item, x);
        Canvas.SetTop(item, y);
        canvas.Children.Add(item);
    }

    internal static FrameworkElement Illustration(SiteKind kind)
    {
        var tile = new Canvas { Width = 46, Height = 46 };
        var (ink, background) = kind switch
        {
            SiteKind.Supplier => (Brush(12, 120, 110), Brush(222, 246, 238)),
            SiteKind.Plant => (Brush(65, 82, 177), Brush(231, 237, 255)),
            SiteKind.PlantWarehouse => (Brush(39, 100, 157), Brush(224, 239, 255)),
            SiteKind.StandaloneWarehouse => (Brush(157, 93, 23), Brush(255, 240, 214)),
            _ => (Brush(104, 63, 155), Brush(241, 231, 255))
        };
        var white = Brush(255, 255, 255);
        switch (kind)
        {
            case SiteKind.Supplier:
                Poly(ink, (8, 15), (23, 8), (38, 15), (38, 32), (23, 39), (8, 32));
                Poly(white, (12, 16), (23, 21), (34, 16), (34, 18), (24, 23), (24, 34), (22, 34), (22, 23), (12, 18));
                Poly(white, (17, 13), (28, 18), (30, 17), (19, 12));
                break;
            case SiteKind.Plant:
                Poly(ink, (6, 20), (16, 14), (16, 21), (24, 15), (24, 22), (32, 17), (32, 9), (37, 9), (39, 36), (6, 36));
                for (var i = 0; i < 3; i++) Rect(white, 11 + i * 9, 26, 5, 5);
                break;
            case SiteKind.PlantWarehouse:
            case SiteKind.StandaloneWarehouse:
                Poly(ink, (5, 18), (23, 8), (41, 18), (38, 36), (8, 36));
                Rect(white, 14, 22, 18, 14);
                for (var i = 0; i < 3; i++) Rect(ink, 16, 24 + i * 4, 14, 1.5);
                break;
            default:
                Rect(ink, 7, 14, 32, 22);
                Rect(ink, 10, 10, 26, 5);
                for (var i = 0; i < 3; i++) Rect(white, 11 + i * 9, 20, 6, 10);
                Rect(ink, 5, 37, 36, 1.5);
                break;
        }
        return new Border { CornerRadius = new CornerRadius(9), Background = background, Child = tile, VerticalAlignment = VerticalAlignment.Center };

        void Poly(Brush fill, params (double X, double Y)[] values)
        {
            var points = new PointCollection();
            foreach (var value in values) points.Add(new Point(value.X, value.Y));
            tile.Children.Add(new Polygon { Fill = fill, Points = points });
        }
        void Rect(Brush fill, double x, double y, double width, double height) =>
            Place(tile, new Rectangle { Width = width, Height = height, Fill = fill }, x, y);
    }

    internal static string FlowLabel(FlowKind kind) => UiLanguage.English ? kind switch
    {
        FlowKind.Ownership => "Plant and warehouse",
        FlowKind.SupplierDelivery => "Supplier delivery",
        FlowKind.DistributionSourcing => "Distribution sourcing",
        FlowKind.TransportLane => "Transport lane",
        FlowKind.ReturnStream => "Return flow",
        _ => GuidedSupplyNetwork.FlowLabel(kind)
    } : GuidedSupplyNetwork.FlowLabel(kind);

    internal static string Name(SupplySite site)
    {
        var name = (string?)site.Record.Attribute("name");
        if (string.IsNullOrWhiteSpace(name) && site.Kind == SiteKind.PlantWarehouse)
            name = UiLanguage.Text($"Entrepôt · {(string?)site.Owner.Attribute("name") ?? (string?)site.Owner.Attribute("id")}", $"Warehouse · {(string?)site.Owner.Attribute("name") ?? (string?)site.Owner.Attribute("id")}");
        return string.IsNullOrWhiteSpace(name) ? $"{SiteLabel(site.Kind)} {(string?)site.Owner.Attribute("id")}" : name;
    }

    internal static string SiteLabel(SiteKind kind) => kind switch
    {
        SiteKind.Supplier => UiLanguage.Text("Fournisseur", "Supplier"),
        SiteKind.Plant => UiLanguage.Text("Usine", "Plant"),
        SiteKind.PlantWarehouse => UiLanguage.Text("Entrepôt d’usine", "Plant warehouse"),
        SiteKind.StandaloneWarehouse => UiLanguage.Text("Entrepôt autonome", "Standalone warehouse"),
        _ => UiLanguage.Text("Centre de distribution", "Distribution center")
    };

    private static SolidColorBrush Brush(byte red, byte green, byte blue) =>
        new(Windows.UI.Color.FromArgb(255, red, green, blue));
}













