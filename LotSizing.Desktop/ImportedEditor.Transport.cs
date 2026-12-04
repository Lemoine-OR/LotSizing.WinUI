using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void RenderTransport(XElement chain, int initialTab = 0)
    {
        if (document is not { } instance)
            return;

        var network = GuidedSupplyNetwork.From(instance.Root);
        var lanes = GuidedSupplyNetwork.Records(chain, "transportLanes").ToArray();
        var header = new Border
        {
            Background = Brush(19, 39, 70), CornerRadius = new CornerRadius(8), Padding = new Thickness(16),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children =
            {
                new SymbolIcon(Symbol.World) { Foreground = Brush(255, 255, 255) },
                UiLanguage.Attach(new TextBlock { Foreground = Brush(255, 255, 255), FontSize = 25 }, TextBlock.TextProperty, "Transport", "Transport")
            } }
        };
        var split = new Grid { ColumnSpacing = 12 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var list = new ListView { MaxHeight = 470 };
        var delayLabels = new Dictionary<XElement, TextBlock>();
        var drawing = false;
        var search = UiLanguage.Attach(new TextBox(), TextBox.PlaceholderTextProperty, "Rechercher un site ou une liaison", "Search for a site or lane");
        AutomationProperties.SetName(search, UiLanguage.Text("Rechercher une liaison de transport", "Search for a transport lane"));
        var add = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "+ Ajouter une liaison", "+ Add a lane");
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add } };
        var pool = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Moyens de transport", "Transport resources");
        pool.Click += (_, _) => RenderTransportPool(chain);
        tools.Children.Add(pool);
        var articleSettings = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Paramètres par article", "Item settings");
        articleSettings.Click += (_, _) => OpenTransportCollection(chain, "transportCharacteristics");
        tools.Children.Add(articleSettings);

        var headings = TransportRow(true, UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Origine", "Origin"), UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Destination", "Destination"), UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Délai", "Lead time"));
        var detail = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Put(split, 0, InspectorCard(new StackPanel { Spacing = 8, Children =
            { SiteSectionTitle("Liaisons", Symbol.World, "Lanes"), tools, search, headings, list } }));
        Put(split, 1, detail);
        Fields.Children.Add(header);
        Fields.Children.Add(split);
        split.Loaded += (_, _) =>
        {
            ResizeSplit(null, null);
            FieldsScroll.SizeChanged += ResizeSplit;
        };
        split.Unloaded += (_, _) => FieldsScroll.SizeChanged -= ResizeSplit;

        void ResizeSplit(object? sender, SizeChangedEventArgs? args)
        {
            if (FieldsScroll.ActualWidth > 32)
                split.MaxWidth = FieldsScroll.ActualWidth - 32;
        }

        void Show(XElement? lane, int? tab = null)
        {
            if (detail.Content is DependencyObject previous)
                fields.RemoveAll(field => IsWithin(field.Input, previous));
            detail.Content = InspectorCard(lane is null ? CapacityText(UiLanguage.Text("Sélectionnez une liaison pour afficher ses paramètres.", "Select a lane to view its settings.")) :
                CreateTransportInspector(chain, lane, embedded: true, refreshDelay: () => delayLabels[lane].Text = TransportDelay(chain, lane),
                    initialTab: tab ?? initialTab));
            PresentFieldIssues();
        }

        void Draw()
        {
            drawing = true;
            list.Items.Clear();
            delayLabels.Clear();
            var query = search.Text.Trim();
            foreach (var lane in lanes)
            {
                var flow = network.Flows.FirstOrDefault(candidate => ReferenceEquals(candidate.Record, lane));
                var origin = flow is null ? UiLanguage.Text("Origine à vérifier", "Check the origin") : NetworkDiagram.Name(flow.Origin);
                var destination = flow is null ? UiLanguage.Text("Destination à vérifier", "Check the destination") : NetworkDiagram.Name(flow.Destination);
                var title = $"{origin} → {destination}";
                if (!title.Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                    !SiteName(lane).Contains(query, StringComparison.CurrentCultureIgnoreCase))
                    continue;
                var delay = UiLanguage.AttachDynamic(new TextBlock { VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty, () => TransportDelay(chain, lane));
                delayLabels.Add(lane, delay);
                var row = new ListViewItem { Tag = lane, Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = TransportRow(false, TransportSiteLabel(origin, flow?.Origin), TransportSiteLabel(destination, flow?.Destination),
                        delay) };
                row.ContextFlyout = CreateSheetContextMenu(title,
                    ("Ouvrir la fiche", Symbol.OpenFile, () => OpenLaneTab(0)),
                    ("Affectations", Symbol.Link, () => OpenLaneTab(1)),
                    ("Paramètres par article", Symbol.Tag, () => OpenLaneTab(2)));

                void OpenLaneTab(int tab)
                {
                    drawing = true;
                    list.SelectedItem = row;
                    drawing = false;
                    Show(lane, tab);
                }

                AutomationProperties.SetName(row, title);
                list.Items.Add(row);
            }
            if (list.SelectedIndex < 0 && list.Items.Count > 0)
                list.SelectedIndex = 0;
            drawing = false;
            Show((list.SelectedItem as ListViewItem)?.Tag as XElement);
        }

        search.TextChanged += (_, _) => Draw();
        list.SelectionChanged += (_, _) => { if (!drawing) Show((list.SelectedItem as ListViewItem)?.Tag as XElement); };
        add.Click += async (_, _) =>
        {
            var origin = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Origine", "Origin");
            var destination = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Destination", "Destination");
            var pairs = network.Sites.SelectMany(from => network.Sites.Select(to => (From: from, To: to)))
                .Where(pair => GuidedNetworkEdits.Offer(instance.Root, pair.From, pair.To)?.Kind == FlowKind.TransportLane).ToLookup(pair => pair.From, pair => pair.To);
            var origins = pairs.Select(group => group.Key).ToArray();
            FillWarehouseOptions(origin, origins);
            SupplySite[] destinations = [];
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiLanguage.Text("Ajouter une liaison", "Add a lane"),
                PrimaryButtonText = UiLanguage.Text("Créer la liaison", "Create lane"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false,
                Content = new StackPanel { Spacing = 8, Children = { origin, destination } } };
            origin.SelectionChanged += (_, _) =>
            {
                destinations = origin.SelectedIndex >= 0 ? pairs[origins[origin.SelectedIndex]].ToArray() : [];
                FillWarehouseOptions(destination, destinations);
            };
            destination.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = destination.SelectedIndex >= 0;
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                origin.SelectedIndex < 0 || destination.SelectedIndex < 0)
                return;
            try
            {
                var lane = GuidedNetworkEdits.AddFlow(instance, origins[origin.SelectedIndex], destinations[destination.SelectedIndex], null);
                Changed(UiLanguage.Text("Ajout d’une liaison de transport", "Transport lane added"));
                Open(lane);
            }
            catch (InvalidOperationException error) { SetResult(error.Message, InfoBarSeverity.Error); }
        };
        Draw();
    }

    private FrameworkElement CreateTransportInspector(XElement chain, XElement lane, bool embedded = false, Action? refreshDelay = null, int initialTab = 0)
    {
        var instance = document!;
        var flow = GuidedSupplyNetwork.From(instance.Root).Flows.FirstOrDefault(candidate => ReferenceEquals(candidate.Record, lane));
        var title = flow is null ? SiteName(lane) : $"{NetworkDiagram.Name(flow.Origin)} → {NetworkDiagram.Name(flow.Destination)}";
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(SiteSectionTitle(title, Symbol.World));
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(navigation);
        var section = new StackPanel { Spacing = 8 };
        content.Children.Add(section);
        var tabs = new[] { ("Liaison", "Lane"), ("Affectations", "Assignments"), ("Paramètres par article", "Item settings") }
            .Select(label => UiLanguage.Attach(new ToggleButton(), ContentControl.ContentProperty, label.Item1, label.Item2)).ToArray();
        for (var index = 0; index < tabs.Length; index++)
        {
            var tab = index;
            navigation.Children.Add(tabs[index]);
            tabs[index].Click += (_, _) => Draw(tab);
        }

        void Draw(int tab)
        {
            fields.RemoveAll(field => IsWithin(field.Input, section));
            section.Children.Clear();
            for (var index = 0; index < tabs.Length; index++)
                tabs[index].IsChecked = index == tab;
            var assignments = TransportAssignments(chain, lane);
            var resourceIds = assignments.Select(record => GuidedSupplyNetwork.Id(record, "transportResourceId")).ToHashSet();
            var resources = GuidedSupplyNetwork.Records(chain, "transportResources")
                .Where(record => GuidedSupplyNetwork.Id(record) is > 0)
                .GroupBy(record => GuidedSupplyNetwork.Id(record)).Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key!.Value, group => group.First());
            if (tab == 0)
            {
                if (lane.Attribute("name") is { } name)
                    AddInput(UiLanguage.Text("Nom de la liaison", "Lane name"), name.Value, value => name.Value = value, name, null, host: section, showHeader: true);
                section.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Le délai de transport est défini pour chaque moyen affecté à cette liaison.", "Lead time is set for each resource assigned to this lane."));
            }
            if (tab == 2)
            {
                section.Children.Add(CapacityText(UiLanguage.Text("Un article est associé à un moyen de transport. Ses paramètres s’appliquent aux liaisons utilisant ce moyen.", "Item settings are defined for a transport resource and apply to the lanes that use it.")));
                foreach (var resourceId in resourceIds.OfType<int>().Where(resources.ContainsKey))
                    section.Children.Add(TransportArticles(chain, resources[resourceId], section, () => Draw(2)));
                if (!resourceIds.OfType<int>().Any(resources.ContainsKey))
                    section.Children.Add(CapacityText(UiLanguage.Text("Affectez un moyen à cette liaison pour y accéder aux articles.", "Assign a resource to this lane to view its items.")));
                PresentFieldIssues();
                return;
            }

            section.Children.Add(SiteSectionTitle("Moyens affectés", Symbol.Send, "Assigned resources"));
            foreach (var assignment in assignments)
            {
                var card = new StackPanel { Spacing = 6 };
                if (GuidedSupplyNetwork.Id(assignment, "transportResourceId") is int key && resources.TryGetValue(key, out var visualResource))
                    card.Children.Add(TransportResourceLabel(visualResource));
                else
                    card.Children.Add(SiteSectionTitle(ResourceName(assignment), Symbol.Send));
                if (assignment.Attribute("leadTime") is { } delay)
                    AddInput(UiLanguage.Text("Délai de transport (périodes)", "Transport lead time (periods)"), delay.Value, value => { delay.Value = value; refreshDelay?.Invoke(); }, delay, null, host: card, showHeader: true);
                if (GuidedSupplyNetwork.Id(assignment, "transportResourceId") is int assignedId &&
                    resources.TryGetValue(assignedId, out var assignedResource))
                    card.Children.Add(UiLanguage.AttachDynamic(CapacityText(""), TextBlock.TextProperty, () => UiBusinessLanguageCatalog.Format("Délai par défaut du moyen · {0} période(s).", "Default resource lead time · {0} period(s).", TransportDefaultDelay(assignedResource))));
                if (tab == 1 && GuidedSupplyNetwork.Id(assignment, "transportResourceId") is int resourceId &&
                    resources.TryGetValue(resourceId, out var resource))
                {
                    card.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Les capacités et coûts du moyen sont partagés entre toutes ses liaisons.", "All lanes using this resource share its capacities and costs."));
                    card.Children.Add(TransportSeries(chain, resource, section));
                }
                AddLink(assignment, "Paramètres de l’affectation", "Assignment settings", card);
                section.Children.Add(InspectorCard(card));
            }
            if (assignments.Length == 0)
                section.Children.Add(UiLanguage.Attach(CapacityText(""), TextBlock.TextProperty, "Aucun moyen affecté à cette liaison.", "No resource assigned to this lane."));
            var available = resources.Where(pair => !resourceIds.Contains(pair.Key)).ToArray();
            var add = UiLanguage.Attach(new Button { IsEnabled = available.Length > 0 }, ContentControl.ContentProperty, "+ Affecter un moyen", "+ Assign a resource");
            add.Click += async (_, _) =>
            {
                var choice = new ComboBox { Header = UiLanguage.Text("Moyen de transport", "Transport resource"), ItemsSource = available.Select(pair => SiteName(pair.Value)).ToArray() };
                var delay = UiLanguage.Attach(new TextBox { IsEnabled = false }, TextBox.HeaderProperty, "Délai sur cette liaison (périodes)", "Lead time on this lane (periods)");
                NumericInput.Filter(delay, NumericInput.NumberKind.Integer);
                var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiLanguage.Text("Affecter un moyen", "Assign a resource"),
                    Content = new StackPanel { Spacing = 8, Children = { choice, delay } },
                    PrimaryButtonText = UiLanguage.Text("Affecter", "Assign"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false };
                void UpdateApply() => dialog.IsPrimaryButtonEnabled = choice.SelectedIndex >= 0 && TryTransportDelay(delay.Text, out _);
                choice.SelectionChanged += (_, _) =>
                {
                    delay.IsEnabled = choice.SelectedIndex >= 0;
                    delay.Text = delay.IsEnabled ? TransportDefaultDelay(available[choice.SelectedIndex].Value).ToString() : "";
                    UpdateApply();
                };
                delay.TextChanged += (_, _) => UpdateApply();
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                    lane.Document != instance.Root.Document || choice.SelectedIndex < 0 || GuidedSupplyNetwork.Id(lane) is not int id ||
                    !TryTransportDelay(delay.Text, out var leadTime))
                    return;
                var resource = available[choice.SelectedIndex];
                if (resource.Value.Document != lane.Document ||
                    TransportAssignments(chain, lane).Any(r => GuidedSupplyNetwork.Id(r, "transportResourceId") == resource.Key))
                    return;
                TransportCollection(chain, "transportAssignments").Add(new XElement("transportAssignment",
                    new XAttribute("laneId", id), new XAttribute("transportResourceId", resource.Key), new XAttribute("leadTime", leadTime)));
                Changed(UiTransportPurchasingObjectiveCatalog.Format("Affectation · {0}", "Assignment · {0}", SiteName(resource.Value)));
                refreshDelay?.Invoke();
                Draw(tab);
            };
            section.Children.Add(add);
            PresentFieldIssues();

            string ResourceName(XElement record) => GuidedSupplyNetwork.Id(record, "transportResourceId") is int id &&
                resources.TryGetValue(id, out var resource) ? SiteName(resource) : UiLanguage.Text("Moyen à vérifier", "Check the transport resource");
        }

        void AddLink(XElement record, string label, string english, Panel? host = null)
        {
            var button = UiLanguage.Attach(new HyperlinkButton(), ContentControl.ContentProperty, label, english);
            button.Click += (_, _) => { if (!busy) Open(record); };
            (host ?? section).Children.Add(button);
        }

        if (!embedded && !diagramOpen)
        {
            var back = new Button { Content = UiLanguage.Text("← Toutes les liaisons", "← All lanes") };
            back.Click += (_, _) => OpenSheet(4);
            content.Children.Insert(0, back);
        }
        Draw(initialTab);
        return content;
    }

    private static string TransportDelay(XElement chain, XElement lane)
    {
        var delays = TransportAssignments(chain, lane).Select(record => GuidedSupplyNetwork.Id(record, "leadTime")).Distinct().ToArray();
        return delays is [int value] ? UiBusinessLanguageCatalog.Format("{0} p.", "{0} periods", value) : delays.Length > 1 ? UiLanguage.Text("Variable", "Varies") : "—";
    }

    private static XElement[] TransportAssignments(XElement chain, XElement lane) =>
        GuidedSupplyNetwork.Id(lane) is int id ? GuidedSupplyNetwork.Records(chain, "transportAssignments")
            .Where(record => GuidedSupplyNetwork.Id(record, "laneId") == id).ToArray() : [];

    private XElement TransportCollection(XElement chain, string name) => chain.Element(name) ??
        document!.AddChild(chain, document.Members(chain).Single(member => member.Name == name && !member.IsAttribute));

    private void OpenTransportCollection(XElement chain, string name)
    {
        if (busy || document is null)
            return;
        if (chain.Element(name) is not { } collection)
        {
            collection = TransportCollection(chain, name);
            Changed(UiTransportPurchasingObjectiveCatalog.Format("Ajout · {0}", "Added · {0}", Label(name)));
        }
        Open(collection);
    }

    private static string TransportArticleName(XElement chain, XElement record) =>
        GuidedSupplyNetwork.Records(chain, "items").FirstOrDefault(article =>
            GuidedSupplyNetwork.Id(article) == GuidedSupplyNetwork.Id(record, "itemId")) is { } item ? ProductName(item) : UiLanguage.Text("Article à vérifier", "Check the item");

    private static StackPanel TransportResourceLabel(XElement resource) =>
        new() { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { TransportVisual.Icon(resource), new TextBlock { Text = SiteName(resource),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap } } };

    private static Grid TransportRow(bool heading, params FrameworkElement[] cells)
    {
        var row = TableAppearance.Row(heading);
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(78) })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        for (var index = 0; index < cells.Length; index++)
            Put(row, index, cells[index]);
        return row;
    }

    private static FrameworkElement TransportSiteLabel(string text, SupplySite? site)
    {
        var label = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (site is null)
            return label;
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Put(row, 0, new Viewbox { Width = 22, Height = 22, Child = NetworkDiagram.Illustration(site.Kind) });
        Put(row, 1, label);
        return row;
    }
}
