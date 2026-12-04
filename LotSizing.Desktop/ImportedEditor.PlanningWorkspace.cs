using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private void RenderPlanningWorkspace(XElement chain, bool purchasing)
    {
        var subtitle = purchasing
            ? "Gérez les fournisseurs et leurs livraisons vers vos entrepôts."
            : "Définissez les critères d’optimisation et les contraintes financières du plan.";
        Fields.Children.Add(PlanningBanner(purchasing ? Symbol.Shop : Symbol.Calculator,
            purchasing ? "Achats" : "Objectifs et analyses", subtitle,
            purchasing ? "Manage suppliers and their deliveries to your warehouses." : "Set the optimisation criteria and financial constraints for the plan.",
            purchasing ? "Purchasing" : "Objectives and analysis"));
        var instance = document!;
        var definitions = purchasing
            ? new[]
            {
                ("suppliers", "Fournisseurs", "Rechercher un fournisseur, créer sa fiche ou personnaliser son pictogramme.", Symbol.People,
                    $"{GuidedSupplyNetwork.Records(chain, "suppliers").Count()} fournisseur(s)", "Suppliers",
                    "Find a supplier, create a supplier record or customise its icon.", $"{GuidedSupplyNetwork.Records(chain, "suppliers").Count()} suppliers"),
                ("supplierDeliveries", "Livraisons fournisseurs", "Associer un article stocké à un fournisseur et à son entrepôt de destination.", Symbol.Send,
                    $"{GuidedSupplyNetwork.Records(chain, "supplierDeliveries").Count()} livraison(s)", "Supplier deliveries",
                    "Link a stocked item to a supplier and a destination warehouse.", $"{GuidedSupplyNetwork.Records(chain, "supplierDeliveries").Count()} deliveries")
            }
            : new[]
            {
                ("objectivePolicy", "Politique d’optimisation", "Choisir les critères et régler leurs poids ou leurs priorités.", Symbol.Setting,
                    (string?)chain.Element("objectivePolicy")?.Attribute("aggregationMode") switch
                    { "WeightedSum" => "Somme pondérée", "Lexicographic" => "Ordre de priorité", _ => "Objectif unique" },
                    "Optimisation policy", "Select criteria and set their weights or priorities.",
                    (string?)chain.Element("objectivePolicy")?.Attribute("aggregationMode") switch
                    { "WeightedSum" => "Weighted sum", "Lexicographic" => "Priority order", _ => "Single objective" }),
                ("periodicOperatingExpenditureBudget", "Budget d’exploitation", "Définir le plafond des dépenses pour chaque période.", Symbol.Calculator,
                    $"{chain.Element("periodicOperatingExpenditureBudget")?.Elements("values").Count() ?? 0} période(s) renseignée(s)",
                    "Operating expenditure budget", "Set an expenditure limit for each period.",
                    $"{chain.Element("periodicOperatingExpenditureBudget")?.Elements("values").Count() ?? 0} periods entered"),
                ("cashFlowPolicy", "Trésorerie", "Régler les délais de paiement, les flux fixes et le solde minimal.", Symbol.Calendar,
                    chain.Element("cashFlowPolicy") is null ? "" : "Politique configurée",
                    "Cash flow", "Set payment delays, fixed cash flows and the minimum balance.",
                    chain.Element("cashFlowPolicy") is null ? "" : "Policy configured")
            };
        var cards = definitions.Select(definition =>
        {
            var (key, title, description, icon, state, titleEn, descriptionEn, stateEn) = definition;
            var existing = chain.Element(key);
            var tile = PlanningCard(title, description, existing is null ? "À configurer" : state, icon,
                descriptionEn, existing is null ? "To configure" : stateEn, titleEn,
                localizedState: existing is null ? null : key switch
                {
                    "periodicOperatingExpenditureBudget" => () => UiLanguage.Format("{0} période(s) renseignée(s)", "{0} periods entered", existing.Elements("values").Count()),
                    "suppliers" => () => UiLanguage.Format("{0} fournisseur(s)", "{0} suppliers", GuidedSupplyNetwork.Records(chain, key).Count()),
                    "supplierDeliveries" => () => UiLanguage.Format("{0} livraison(s)", "{0} deliveries", GuidedSupplyNetwork.Records(chain, key).Count()),
                    _ => null
                });
            UiLanguage.AttachDynamic(tile, AutomationProperties.NameProperty, () => existing is null
                ? UiLanguage.Format("Configurer · {0}", "Configure · {0}", UiLanguage.Text(title, titleEn))
                : UiLanguage.Text(title, titleEn));
            tile.Click += (_, _) =>
            {
                if (busy || document != instance)
                    return;
                var record = chain.Element(key);
                if (record is null && instance.Members(chain).FirstOrDefault(member => member.Name == key) is { } declaration)
                {
                    record = instance.AddChild(chain, declaration);
                    Changed(anchor: record, localizedLabel: () => UiLanguage.Format("Configurer · {0}", "Configure · {0}", UiLanguage.Text(title, titleEn)));
                }
                if (record is not null)
                    Open(record);
            };
            return (FrameworkElement)tile;
        }).ToArray();
        Fields.Children.Add(PlanningColumns(cards));
    }

    private void RenderPurchasingDeliveries(XElement collection)
    {
        var instance = document!;
        var deliveries = collection.Elements("supplierDelivery").Select(delivery =>
        {
            var links = GuidedModelLinks.From(instance.Root, delivery);
            var supplier = links.FirstOrDefault(link => link.Label == "Fournisseur")?.Destination;
            var item = links.FirstOrDefault(link => link.Label == "Article")?.Destination;
            var warehouse = links.FirstOrDefault(link => link.Label == "Entrepôt")?.Destination;
            return (Delivery: delivery, Supplier: supplier, Item: item,
                SupplierName: supplier is null ? "Fournisseur à vérifier" : SiteName(supplier),
                ArticleName: item is null ? "Article à vérifier" : ProductName(item),
                WarehouseName: warehouse is null ? "Entrepôt à vérifier" : SiteName(warehouse));
        }).ToArray();
        Fields.Children.Add(PlanningBanner(Symbol.Send, "Livraisons fournisseurs",
            $"{deliveries.Length} livraison(s) · Sélectionnez une ligne pour modifier son délai et ses paramètres."));
        var add = new Button { Content = SupplierCommand(Symbol.Add, "Déclarer une livraison fournisseur"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        add.Click += async (_, _) => await CreateSupplierDelivery(collection);
        var search = new TextBox { PlaceholderText = "Fournisseur, article ou entrepôt", Width = 290, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(search, "Rechercher une livraison");
        var gridEdit = new Button { Content = SupplierCommand(Symbol.Edit, "Modifier en grille") };
        gridEdit.Click += (_, _) => { if (!busy && current == collection) Render(usePlantSheet: false); };
        Fields.Children.Add(PlanningColumns(add, gridEdit));
        Fields.Children.Add(search);
        var list = new StackPanel { Spacing = 6 };
        Fields.Children.Add(list);
        search.TextChanged += (_, _) => Refresh();
        Refresh();

        void Refresh()
        {
            list.Children.Clear();
            var query = search.Text.Trim();
            foreach (var row in deliveries.Where(row => new[] { row.SupplierName, row.ArticleName, row.WarehouseName }
                .Any(value => value.Contains(query, StringComparison.CurrentCultureIgnoreCase))))
            {
                var delay = (string?)row.Delivery.Attribute("leadTime");
                var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
                    Children = { row.Supplier is null ? new SymbolIcon(Symbol.Important) : SupplierIcon(row.Supplier),
                        row.Item is null ? new SymbolIcon(Symbol.Important) : BomIllustration(row.Item, 24) } };
                var button = PlanningRow(icons, row.ArticleName, $"{row.SupplierName} → {row.WarehouseName}", delay is null ? "" : $"{delay} période(s)");
                button.Click += (_, _) => { if (!busy) Open(row.Delivery); };
                list.Children.Add(button);
            }
            if (list.Children.Count == 0)
                list.Children.Add(CapacityText(deliveries.Length == 0 ? "Aucune livraison déclarée." : "Aucune livraison trouvée."));
        }
    }

    private static Border PlanningBanner(Symbol symbol, string title, string subtitle, string? subtitleEn = null, string? titleEn = null, Func<string>? localizedSubtitle = null)
    {
        var heading = new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.SemiBold,
            Foreground = Brush(255, 255, 255), TextWrapping = TextWrapping.Wrap };
        if (titleEn is not null)
            UiLanguage.Attach(heading, TextBlock.TextProperty, title, titleEn);
        var description = CapacityText(subtitle);
        if (localizedSubtitle is not null)
            UiLanguage.AttachDynamic(description, TextBlock.TextProperty, localizedSubtitle);
        else if (subtitleEn is not null)
            UiLanguage.Attach(description, TextBlock.TextProperty, subtitle, subtitleEn);
        description.Foreground = Brush(201, 222, 242);
        return new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(24, 19, 24, 19),
            Background = new Microsoft.UI.Xaml.Media.LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 0.65),
                GradientStops =
                {
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = Brush(23, 45, 93).Color, Offset = 0 },
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = Brush(24, 75, 120).Color, Offset = 0.55 },
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = Brush(12, 93, 91).Color, Offset = 1 }
                }
            },
            Child = new StackPanel { Spacing = 5, Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children =
                {
                    new SymbolIcon(symbol) { Foreground = Brush(140, 225, 215) },
                    heading
                } },
                description
            } }
        };
    }

    private static Button PlanningCard(string title, string description, string state, Symbol symbol,
        string? descriptionEn = null, string? stateEn = null, string? titleEn = null, Func<string>? localizedState = null)
    {
        var info = CapacityText(description);
        if (descriptionEn is not null)
            UiLanguage.Attach(info, TextBlock.TextProperty, description, descriptionEn);
        var (red, green, blue) = symbol switch
        {
            Symbol.List => (48, 86, 175),
            Symbol.Calendar => (0, 112, 106),
            Symbol.MapPin => (111, 63, 168),
            Symbol.World => (0, 101, 148),
            Symbol.Shop => (150, 73, 24),
            Symbol.Setting or Symbol.Calculator => (151, 51, 101),
            Symbol.Contact => (47, 105, 71),
            Symbol.Tag => (78, 70, 159),
            _ => (39, 90, 150)
        };
        var accent = Brush((byte)red, (byte)green, (byte)blue);
        var icon = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(13),
            HorizontalAlignment = HorizontalAlignment.Left, Background = accent,
            Child = new SymbolIcon(symbol) { Foreground = Brush(255, 255, 255) }
        };
        var badge = new TextBlock { Text = state, FontWeight = FontWeights.SemiBold,
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
        if (localizedState is not null)
            UiLanguage.AttachDynamic(badge, TextBlock.TextProperty, localizedState);
        else if (stateEn is not null)
            UiLanguage.Attach(badge, TextBlock.TextProperty, state, stateEn);
        var tail = new Grid();
        tail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tail.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Put(tail, 0, badge);
        Put(tail, 1, new SymbolIcon(Symbol.Forward) { Opacity = 0.75 });
        var heading = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        if (titleEn is not null)
            UiLanguage.Attach(heading, TextBlock.TextProperty, title, titleEn);
        else
            UiCaptions.Attach(heading, TextBlock.TextProperty, title);
        return new Button { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(14), Padding = new Thickness(17), Content = new StackPanel { Spacing = 9, Children =
            {
                icon, heading,
                info, tail
            } } };
    }

    private static Grid PlanningColumns(params FrameworkElement[] cards)
    {
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 8 };
        var previous = 0;
        grid.SizeChanged += (_, args) => Arrange(Math.Clamp((int)(args.NewSize.Width / 250), 1, Math.Min(cards.Length, 3)));
        Arrange(1);
        return grid;

        void Arrange(int columns)
        {
            if (columns == previous)
                return;
            previous = columns;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            for (var index = 0; index < columns; index++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var row = 0; row < (cards.Length + columns - 1) / columns; row++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var index = 0; index < cards.Length; index++)
            {
                Grid.SetRow(cards[index], index / columns);
                Grid.SetColumn(cards[index], index % columns);
                if (!grid.Children.Contains(cards[index]))
                    grid.Children.Add(cards[index]);
            }
        }
    }

    private static Button PlanningRow(FrameworkElement icon, string title, string description, string trailing)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Put(row, 0, new Border { Background = Brush(231, 243, 250), CornerRadius = new CornerRadius(8),
            MinWidth = 42, Height = 42, Padding = new Thickness(5, 0, 5, 0), Child = icon });
        Put(row, 1, new StackPanel { Spacing = 3, Children =
        {
            new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, CapacityText(description)
        } });
        Put(row, 2, new TextBlock { Text = trailing, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(13, 102, 90) });
        Put(row, 3, new SymbolIcon(Symbol.Forward) { Foreground = Brush(0, 90, 158) });
        var entry = new Button { Content = row, Padding = new Thickness(12, 8, 12, 8), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(entry, $"{title} · {description}");
        return entry;
    }
}
