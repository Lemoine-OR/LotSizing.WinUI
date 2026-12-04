using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private const string TransportDelayTarget = "lotsizing-default-transport-delay";

    private static bool TryTransportDelay(string text, out int delay) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out delay);

    private static XProcessingInstruction? TransportDelayMetadata(XElement resource) =>
        resource.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(node => node.Target == TransportDelayTarget);

    private static int TransportDefaultDelay(XElement resource) =>
        TryTransportDelay(TransportDelayMetadata(resource)?.Data ?? "", out var delay) ? delay : 0;

    private static void SetTransportDefaultDelay(XElement resource, int delay)
    {
        var data = delay.ToString(CultureInfo.InvariantCulture);
        if (TransportDelayMetadata(resource) is { } metadata)
            metadata.Data = data;
        else
            resource.AddFirst(new XProcessingInstruction(TransportDelayTarget, data));
    }

    private static TextBlock TransportNameErrorText() => new()
    {
        Foreground = Brush(178, 29, 29),
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed
    };

    private static bool ValidateTransportName(TextBox name, ComboBox type, TextBlock error)
    {
        error.Text = TransportVisual.NameError(name.Text, type.SelectedIndex);
        error.Visibility = error.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetHelpText(name, error.Text);
        return type.SelectedIndex >= 0 && !string.IsNullOrWhiteSpace(name.Text) && error.Text.Length == 0;
    }

    private void RenderTransportPool(XElement chain, XElement? selected = null)
    {
        if (document is not { } instance)
            return;
        current = null;
        fields.Clear();
        Fields.Children.Clear();
        Location.Text = UiLanguage.Text("Transport / Moyens de transport", "Transport / Transport resources");
        var back = new Button { Content = UiLanguage.Text("← Liaisons", "← Lanes") };
        back.Click += (_, _) => OpenSheet(4);
        Fields.Children.Add(back);

        var split = new Grid { ColumnSpacing = 12 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var list = new ListView { MaxHeight = 430 };
        var add = new Button { Content = UiLanguage.Text("+ Ajouter un moyen de transport", "+ Add a transport resource") };
        var detail = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Put(split, 0, InspectorCard(new StackPanel { Spacing = 8, Children =
            { SiteSectionTitle(UiLanguage.Text("Moyens de transport", "Transport resources"), Symbol.Send), add, list } }));
        Put(split, 1, detail);
        Fields.Children.Add(split);
        split.Loaded += (_, _) =>
        {
            Resize(null, null);
            FieldsScroll.SizeChanged += Resize;
        };
        split.Unloaded += (_, _) => FieldsScroll.SizeChanged -= Resize;

        foreach (var resource in GuidedSupplyNetwork.Records(chain, "transportResources")
            .OrderBy(SiteName, StringComparer.CurrentCultureIgnoreCase))
        {
            var row = TableAppearance.Row(false);
            row.Children.Add(TransportResourceLabel(resource));
            var entry = new ListViewItem { Tag = resource, Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = row };
            AutomationProperties.SetName(entry, SiteName(resource));
            list.Items.Add(entry);
            if (resource == selected)
                list.SelectedItem = entry;
        }
        list.SelectionChanged += (_, _) => Show((list.SelectedItem as ListViewItem)?.Tag as XElement);
        if (list.SelectedIndex < 0 && list.Items.Count > 0)
            list.SelectedIndex = 0;
        else
            Show((list.SelectedItem as ListViewItem)?.Tag as XElement);

        add.Click += async (_, _) =>
        {
            var type = TransportVisual.TypePicker(-1);
            var name = UiLanguage.Attach(new TextBox { IsEnabled = false }, TextBox.HeaderProperty, "Nom du moyen", "Resource name");
            var nameError = TransportNameErrorText();
            var delay = UiLanguage.Attach(new TextBox { Text = "0" }, TextBox.HeaderProperty, "Délai par défaut (périodes)", "Default lead time (periods)");
            NumericInput.Filter(delay, NumericInput.NumberKind.Integer);
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = UiLanguage.Text("Ajouter un moyen de transport", "Add a transport resource"),
                Content = new StackPanel { Spacing = 8, Children = { type, name, nameError, delay } },
                PrimaryButtonText = UiLanguage.Text("Créer", "Create"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false };
            void Update()
            {
                name.IsEnabled = type.SelectedIndex >= 0;
                dialog.IsPrimaryButtonEnabled = ValidateTransportName(name, type, nameError)
                    && TryTransportDelay(delay.Text, out _);
            }
            type.SelectionChanged += (_, _) => Update();
            name.TextChanged += (_, _) => Update();
            delay.TextChanged += (_, _) => Update();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
                !IsWithin(split, Fields) || !ValidateTransportName(name, type, nameError) || !TryTransportDelay(delay.Text, out var value))
                return;
            var maximum = GuidedSupplyNetwork.Records(chain, "transportResources")
                .Select(resource => GuidedSupplyNetwork.Id(resource) ?? 0).DefaultIfEmpty(0).Max();
            if (maximum == int.MaxValue)
            {
                SetResult(UiLanguage.Text("Aucune nouvelle référence de moyen disponible.", "No new transport resource identifier is available."), InfoBarSeverity.Error);
                return;
            }
            var resource = new XElement("transportResource", new XAttribute("id", Math.Max(0, maximum) + 1),
                new XAttribute("name", name.Text.Trim()));
            TransportVisual.SetType(resource, type.SelectedIndex);
            SetTransportDefaultDelay(resource, value);
            TransportCollection(chain, "transportResources").Add(resource);
            Changed(UiTransportPurchasingObjectiveCatalog.Format("Ajout du moyen · {0}", "Resource added · {0}", SiteName(resource)));
            RenderTransportPool(chain, resource);
        };

        void Resize(object? sender, SizeChangedEventArgs? args)
        {
            if (FieldsScroll.ActualWidth > 32)
                split.MaxWidth = FieldsScroll.ActualWidth - 32;
        }

        void Show(XElement? resource)
        {
            if (detail.Content is DependencyObject previous)
                fields.RemoveAll(field => IsWithin(field.Input, previous));
            if (resource is null)
            {
                detail.Content = InspectorCard(CapacityText(UiLanguage.Text("Ajoutez un moyen pour définir ses paramètres.", "Add a resource to configure its settings.")));
                return;
            }
            var panel = new StackPanel { Spacing = 8 };
            var identity = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children =
            {
                TransportVisual.Icon(resource, 28),
                new StackPanel { Spacing = 3, Children =
                {
                    new TextBlock { Text = SiteName(resource), FontSize = 23, Foreground = Brush(255, 255, 255) },
                    new TextBlock { Text = $"{TransportVisual.Types[TransportVisual.TypeIndex(resource)].Label} · {UiLanguage.Text("Réf.", "ID")} {SiteReference(resource)}",
                        Foreground = Brush(168, 212, 245) }
                } }
            } };
            panel.Children.Add(new Border { Background = Brush(19, 39, 70), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14), Child = identity });
            var defaultDelay = UiLanguage.Attach(new TextBox { Width = 175,
                HorizontalAlignment = HorizontalAlignment.Left, Text = TransportDefaultDelay(resource).ToString(CultureInfo.InvariantCulture) }, TextBox.HeaderProperty, "Délai par défaut (périodes)", "Default lead time (periods)");
            NumericInput.Filter(defaultDelay, NumericInput.NumberKind.Integer);
            var originalType = TransportVisual.TypeIndex(resource);
            var type = TransportVisual.TypePicker(originalType);
            var originalName = resource.Attribute("name")?.Value ?? "";
            var name = UiLanguage.Attach(new TextBox { Text = originalName }, TextBox.HeaderProperty, "Nom du moyen", "Resource name");
            var nameError = TransportNameErrorText();
            var save = UiLanguage.Attach(new Button { IsEnabled = false, VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Appliquer", "Apply");
            void Update()
            {
                save.IsEnabled = ValidateTransportName(name, type, nameError)
                    && TryTransportDelay(defaultDelay.Text, out var value)
                    && (value != TransportDefaultDelay(resource) || type.SelectedIndex != originalType
                        || name.Text != originalName);
            }
            name.TextChanged += (_, _) => Update();
            defaultDelay.TextChanged += (_, _) => Update();
            type.SelectionChanged += (_, _) => Update();
            save.Click += (_, _) =>
            {
                if (busy || document != instance || resource.Document != chain.Document || !ValidateTransportName(name, type, nameError) ||
                    !TryTransportDelay(defaultDelay.Text, out var delay))
                    return;
                SetTransportDefaultDelay(resource, delay);
                if (name.Text != originalName)
                    resource.SetAttributeValue("name", name.Text.Trim());
                if (type.SelectedIndex != originalType || name.Text != originalName)
                    TransportVisual.SetType(resource, type.SelectedIndex);
                Changed(UiTransportPurchasingObjectiveCatalog.Format("Configuration du moyen · {0}", "Resource settings · {0}", SiteName(resource)));
                RenderTransportPool(chain, resource);
                SetResult(UiLanguage.Text("Configuration du moyen appliquée.", "Resource settings applied."), InfoBarSeverity.Success);
            };
            Update();
            panel.Children.Add(InspectorCard(new StackPanel { Spacing = 6, Children =
            {
                SiteSectionTitle(UiLanguage.Text("Configuration", "Settings"), Symbol.Setting),
                name, nameError,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { type, defaultDelay, save } },
                CapacityText(UiLanguage.Text("Le délai par défaut est proposé pour les nouvelles affectations.", "New assignments use the default lead time as a starting value."))
            } }));
            var uses = new StackPanel { Spacing = 4 };
            uses.Children.Add(SiteSectionTitle(UiLanguage.Text("Liaisons desservies", "Served lanes"), Symbol.World));
            var id = GuidedSupplyNetwork.Id(resource);
            var assignments = GuidedSupplyNetwork.Records(chain, "transportAssignments")
                .Where(record => GuidedSupplyNetwork.Id(record, "transportResourceId") == id).ToArray();
            var flows = GuidedSupplyNetwork.From(instance.Root).Flows.Where(flow => flow.Kind == FlowKind.TransportLane).ToArray();
            if (assignments.Length > 0)
                uses.Children.Add(TransportRow(true, CapacityText(UiLanguage.Text("Origine", "Origin")), CapacityText(UiLanguage.Text("Destination", "Destination")), CapacityText(UiLanguage.Text("Délai", "Lead time"))));
            foreach (var assignment in assignments)
            {
                var flow = flows.FirstOrDefault(entry => GuidedSupplyNetwork.Id(entry.Record) == GuidedSupplyNetwork.Id(assignment, "laneId"));
                var origin = flow is null ? UiTransportPurchasingObjectiveCatalog.Format("Liaison {0} à vérifier", "Check lane {0}", GuidedSupplyNetwork.Id(assignment, "laneId")) : NetworkDiagram.Name(flow.Origin);
                var destination = flow is null ? "—" : NetworkDiagram.Name(flow.Destination);
                var link = new HyperlinkButton { Content = TransportSiteLabel(origin, flow?.Origin), Padding = new Thickness(0) };
                AutomationProperties.SetName(link, $"{origin} → {destination}");
                link.Click += (_, _) => { if (!busy) Open(flow?.Record ?? assignment); };
                uses.Children.Add(TransportRow(false, link, TransportSiteLabel(destination, flow?.Destination), CapacityText(
                    GuidedSupplyNetwork.Id(assignment, "leadTime") is int delay ? UiBusinessLanguageCatalog.Format("{0} p.", "{0} periods", delay) : "—")));
            }
            if (assignments.Length == 0)
                uses.Children.Add(CapacityText(UiLanguage.Text("Aucune liaison affectée.", "No lanes assigned.")));
            else
                uses.Children.Add(CapacityText(UiLanguage.Text("Toutes ces liaisons partagent la capacité de ce moyen.", "All these lanes share the capacity of this resource.")));
            panel.Children.Add(InspectorCard(uses));
            panel.Children.Add(RenderFleet(chain, resource, () => Show(resource)));
            panel.Children.Add(TransportSeries(chain, resource, panel));
            if (id is > 0 && GuidedSupplyNetwork.Records(chain, "transportResources").Count(r => GuidedSupplyNetwork.Id(r) == id) == 1)
                panel.Children.Add(TransportArticles(chain, resource, panel, () => Show(resource)));
            detail.Content = InspectorCard(panel);
        }
    }
}
