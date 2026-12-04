using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task CreateSupplierDelivery(XElement collection)
    {
        if (busy || document is not { } instance || current != collection)
            return;

        var network = GuidedSupplyNetwork.From(instance.Root);
        var warehouses = network.Sites.Where(site => site.Kind is SiteKind.PlantWarehouse or SiteKind.StandaloneWarehouse)
            .OrderBy(NetworkDiagram.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var suppliers = network.Sites.Where(site => site.Kind == SiteKind.Supplier)
            .Where(origin => warehouses.Any(destination => GuidedNetworkEdits.Offer(instance.Root, origin, destination) is not null))
            .OrderBy(NetworkDiagram.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        var supplier = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Fournisseur", "Supplier");
        var warehouse = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Entrepôt de destination", "Destination warehouse");
        var article = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Article", "Item");
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap,
            Text = suppliers.Length == 0 ? UiLanguage.Text("Aucune livraison disponible. Vérifiez les fournisseurs et les articles stockés.", "No delivery is available. Check the suppliers and stocked items.") : "" };
        SupplySite[] destinations = [];
        XElement[] articles = [];
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiLanguage.Text("Déclarer une livraison fournisseur", "Declare a supplier delivery"),
            Content = new StackPanel { Spacing = 8, MinWidth = 310, Children = { supplier, warehouse, article, summary } },
            PrimaryButtonText = UiLanguage.Text("Déclarer", "Declare"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), IsPrimaryButtonEnabled = false
        };

        supplier.SelectionChanged += (_, _) =>
        {
            destinations = supplier.SelectedIndex < 0 ? [] : warehouses
                .Where(candidate => GuidedNetworkEdits.Offer(instance.Root, suppliers[supplier.SelectedIndex], candidate) is not null)
                .ToArray();
            FillSites(warehouse, destinations);
            FillArticles();
        };
        warehouse.SelectionChanged += (_, _) => FillArticles();
        article.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = article.SelectedIndex >= 0;
        FillSites(supplier, suppliers);
        FillSites(warehouse, []);
        FillArticles();

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
            current != collection || supplier.SelectedIndex < 0 || warehouse.SelectedIndex < 0 || article.SelectedIndex < 0)
            return;

        var origin = suppliers[supplier.SelectedIndex];
        var destination = destinations[warehouse.SelectedIndex];
        var item = articles[article.SelectedIndex];
        if (GuidedNetworkEdits.Offer(instance.Root, origin, destination)?.Articles.Contains(item) != true)
            return;
        var delivery = GuidedNetworkEdits.AddFlow(instance, origin, destination, item);
        Changed(UiTransportPurchasingObjectiveCatalog.Format("Livraison fournisseur · {0}", "Supplier delivery · {0}", ProductName(item)));
        Open(delivery);

        void FillArticles()
        {
            articles = supplier.SelectedIndex >= 0 && warehouse.SelectedIndex >= 0
                ? GuidedNetworkEdits.Offer(instance.Root, suppliers[supplier.SelectedIndex], destinations[warehouse.SelectedIndex])?
                    .Articles.OrderBy(ProductName, StringComparer.CurrentCultureIgnoreCase).ToArray() ?? []
                : [];
            article.SelectedIndex = -1;
            article.Items.Clear();
            foreach (var item in articles)
                AddOption(article, ProductName(item), BomIllustration(item, 20));
            article.IsEnabled = articles.Length > 0;
        }

        static void FillSites(ComboBox picker, SupplySite[] sites)
        {
            picker.SelectedIndex = -1;
            picker.Items.Clear();
            foreach (var site in sites)
                AddOption(picker, NetworkDiagram.Name(site), site.Kind == SiteKind.Supplier ? SupplierIcon(site.Record) : new Viewbox
                {
                    Width = 20, Height = 20, Child = NetworkDiagram.Illustration(site.Kind)
                });
            picker.IsEnabled = sites.Length > 0;
        }

        static void AddOption(ComboBox picker, string name, FrameworkElement icon)
        {
            var option = new ComboBoxItem
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { icon, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } }
                }
            };
            AutomationProperties.SetName(option, name);
            picker.Items.Add(option);
        }
    }
    private const string SupplierIconTarget = "lotsizing-supplier-icon";
    private static (string Key, string Label, Symbol Symbol)[] SupplierIcons =>
    [
        ("general", UiLanguage.Text("Fournisseur généraliste", "General supplier"), Symbol.Shop),
        ("industrial", UiLanguage.Text("Fournisseur industriel", "Industrial supplier"), Symbol.Setting),
        ("components", UiLanguage.Text("Composants et pièces", "Components and parts"), Symbol.Repair),
        ("materials", UiLanguage.Text("Matières premières", "Raw materials"), Symbol.Library),
        ("services", UiLanguage.Text("Prestataire de services", "Service provider"), Symbol.People),
        ("distribution", UiLanguage.Text("Grossiste / distributeur", "Wholesaler / distributor"), Symbol.Send)
    ];

    private static int SupplierIconIndex(XElement supplier) =>
        Math.Max(0, Array.FindIndex(SupplierIcons, icon => icon.Key == SupplierIconMetadata(supplier)?.Data));

    private static XProcessingInstruction? SupplierIconMetadata(XElement supplier) =>
        supplier.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(node => node.Target == SupplierIconTarget);

    internal static SymbolIcon SupplierIcon(XElement supplier) =>
        new(SupplierIcons[SupplierIconIndex(supplier)].Symbol) { Foreground = Brush(12, 120, 110) };

    private void RenderSuppliers(XElement collection)
    {
        Fields.Children.Add(PlanningBanner(Symbol.People, UiLanguage.Text("Fournisseurs", "Suppliers"), UiLanguage.Text("Recherchez un fournisseur, ouvrez sa fiche ou créez-en un nouveau.", "Find a supplier, open its record, or add a new supplier.")));
        var add = new Button { Content = SupplierCommand(Symbol.Add, UiLanguage.Text("Ajouter un fournisseur", "Add a supplier")),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        add.Click += async (_, _) => await ConfigureSupplier(collection, null);
        Fields.Children.Add(add);

        var suppliers = collection.Elements("supplier").OrderBy(SiteName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var search = UiLanguage.Attach(new TextBox { MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left }, TextBox.PlaceholderTextProperty, "Rechercher un fournisseur", "Search suppliers");
        AutomationProperties.SetName(search, UiLanguage.Text("Rechercher un fournisseur", "Search suppliers"));
        var list = new StackPanel { Spacing = 6 };
        Fields.Children.Add(search);
        Fields.Children.Add(list);
        search.TextChanged += (_, _) => Refresh();
        Refresh();

        void Refresh()
        {
            list.Children.Clear();
            foreach (var supplier in suppliers.Where(row => SiteName(row).Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                var links = SupplierReferences(supplier).Length;
                var entry = PlanningRow(SupplierIcon(supplier), SiteName(supplier),
                    SupplierIcons[SupplierIconIndex(supplier)].Label, links == 1 ? UiLanguage.Text("1 référence", "1 reference") : UiBusinessLanguageCatalog.Format("{0} références", "{0} references", links));
                entry.Click += (_, _) => Open(supplier);
                var edit = UiLanguage.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Setting) }, MenuFlyoutItem.TextProperty, "Modifier le nom ou l’icône", "Edit name or icon");
                edit.Click += async (_, _) => await ConfigureSupplier(collection, supplier);
                var remove = UiLanguage.Attach(new MenuFlyoutItem { Icon = new SymbolIcon(Symbol.Delete) }, MenuFlyoutItem.TextProperty, "Retirer le fournisseur…", "Remove supplier…");
                remove.Click += async (_, _) => await RemoveSupplier(collection, supplier);
                entry.ContextFlyout = new MenuFlyout { Items = { edit, remove } };
                list.Children.Add(entry);
            }
            if (list.Children.Count == 0)
                list.Children.Add(new TextBlock { Text = suppliers.Length == 0 ? UiLanguage.Text("Aucun fournisseur déclaré.", "No suppliers recorded.") : UiLanguage.Text("Aucun fournisseur trouvé.", "No matching suppliers.") });
        }
    }

    private void RenderSupplier(XElement supplier, XElement collection)
    {
        Fields.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10,
            Children = { SupplierIcon(supplier), new TextBlock { Text = SiteName(supplier), FontSize = 22 } }
        });
        var edit = new Button { Content = SupplierCommand(Symbol.Setting, UiLanguage.Text("Modifier le nom ou l’icône", "Edit name or icon")) };
        edit.Click += async (_, _) => await ConfigureSupplier(collection, supplier);
        var remove = new Button { Content = SupplierCommand(Symbol.Delete, UiLanguage.Text("Retirer le fournisseur…", "Remove supplier…")) };
        remove.Click += async (_, _) => await RemoveSupplier(collection, supplier);
        Fields.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { edit, remove } });
        var deliveries = SupplierReferences(supplier).Where(reference => reference.Name == "supplierDelivery").ToArray();
        Fields.Children.Add(new TextBlock { Text = UiLanguage.Text("Livraisons fournisseur", "Supplier deliveries"), FontSize = 18 });
        foreach (var delivery in deliveries)
            AddRecordLink(NodeTitle(delivery), delivery);
        if (deliveries.Length == 0)
            Fields.Children.Add(new TextBlock { Text = UiLanguage.Text("Aucune livraison déclarée.", "No deliveries recorded.") });
    }

    private XElement[] SupplierReferences(XElement supplier) =>
        GuidedSupplyNetwork.Id(supplier) is int id && document is { } instance
            ? instance.Root.Descendants().Where(element => GuidedSupplyNetwork.Id(element, "supplierId") == id).ToArray()
            : [];

    private async Task ConfigureSupplier(XElement collection, XElement? supplier)
    {
        if (busy || document is not { } instance || (supplier is not null && supplier.Parent != collection))
            return;
        var name = UiLanguage.Attach(new TextBox { Text = (string?)supplier?.Attribute("name") ?? "" }, TextBox.HeaderProperty, "Nom du fournisseur", "Supplier name");
        var icons = new ComboBox { Header = UiLanguage.Text("Icône sur les fiches et le schéma", "Icon on records and the diagram"), HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var choice in SupplierIcons)
        {
            var option = new ComboBoxItem { Content = SupplierCommand(choice.Symbol, choice.Label) };
            AutomationProperties.SetName(option, choice.Label);
            icons.Items.Add(option);
        }
        icons.SelectedIndex = supplier is null ? 0 : SupplierIconIndex(supplier);
        var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = supplier is null ? UiLanguage.Text("Ajouter un fournisseur", "Add a supplier") : UiLanguage.Text("Configurer le fournisseur", "Configure supplier"),
            Content = new StackPanel { MinWidth = 300, Spacing = 10, Children = { name, icons, feedback } },
            PrimaryButtonText = supplier is null ? UiLanguage.Text("Ajouter", "Add") : UiLanguage.Text("Appliquer", "Apply"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel")
        };
        name.TextChanged += (_, _) => ValidateName();
        ValidateName();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance || !ValidateName() ||
            (supplier is not null && supplier.Parent != collection))
            return;

        var added = supplier is null;
        supplier ??= GuidedNetworkEdits.AddSite(instance, SiteKind.Supplier, name.Text, null, null);
        supplier.SetAttributeValue("name", name.Text.Trim());
        SupplierIconMetadata(supplier)?.Remove();
        if (icons.SelectedIndex > 0)
            supplier.AddFirst(new XProcessingInstruction(SupplierIconTarget, SupplierIcons[icons.SelectedIndex].Key));
        Changed(added ? UiTransportPurchasingObjectiveCatalog.Format("Ajouter le fournisseur {0}", "Add supplier {0}", SiteName(supplier)) : UiTransportPurchasingObjectiveCatalog.Format("Configurer le fournisseur {0}", "Configure supplier {0}", SiteName(supplier)), anchor: supplier);
        if (diagramOpen)
        {
            RenderDiagram();
            selectOnDiagram?.Invoke(supplier);
            OpenDiagramRecord(supplier);
        }
        else
            Open(supplier);

        bool ValidateName()
        {
            var duplicate = collection.Elements("supplier").Any(other => other != supplier &&
                string.Equals((string?)other.Attribute("name"), name.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            feedback.Text = duplicate ? UiLanguage.Text("Ce nom est déjà utilisé par un fournisseur.", "A supplier already uses this name.") : "";
            return dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text) && !duplicate;
        }
    }

    private async Task RemoveSupplier(XElement collection, XElement supplier)
    {
        if (busy || document is not { } instance || supplier.Parent != collection)
            return;
        var links = SupplierReferences(supplier).Length;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiBusinessLanguageCatalog.Format("Retirer {0} ?", "Remove {0}?", SiteName(supplier)),
            Content = links == 0
                ? UiLanguage.Text("Le fournisseur sera retiré de cette copie. Vous pourrez annuler le retrait dans l’historique.", "The supplier will be removed from this copy. You can undo the removal in the history.")
                : UiTransportPurchasingObjectiveCatalog.Format("Ce fournisseur est utilisé par {0} référence(s). Retirez ou réaffectez les livraisons et les autres références avant de le retirer.", "This supplier is used by {0} reference(s). Remove or reassign deliveries and other references before removing it.", links),
            PrimaryButtonText = links == 0 ? UiLanguage.Text("Retirer", "Remove") : "",
            CloseButtonText = links == 0 ? UiLanguage.Text("Annuler", "Cancel") : UiLanguage.Text("Fermer", "Close")
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || document != instance ||
            supplier.Parent != collection || SupplierReferences(supplier).Length != 0)
            return;
        var name = SiteName(supplier);
        supplier.Remove();
        Changed(UiTransportPurchasingObjectiveCatalog.Format("Retirer le fournisseur {0}", "Remove supplier {0}", name), anchor: collection);
        if (diagramOpen)
            RenderDiagram();
        else
            Open(collection);
    }

    private static StackPanel SupplierCommand(Symbol icon, string label) => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 8,
        Children = { new SymbolIcon(icon), UiCaptions.Attach(new TextBlock(), TextBlock.TextProperty, label) }
    };

}
