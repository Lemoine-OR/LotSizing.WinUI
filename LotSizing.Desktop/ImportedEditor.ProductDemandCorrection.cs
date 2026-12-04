using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private async Task CorrectMissingProductDemand(XElement article, IReadOnlyDictionary<int, XElement> centers, int? fixedPeriod = null)
    {
        var instance = document;
        if (busy || instance?.Root.Element("supplyChain") is not XElement chain ||
            GuidedSupplyNetwork.Id(article) is not > 0 ||
            GuidedSupplyNetwork.Id(chain, "planningHorizon") is not (> 0 and <= 10_000) ||
            article.Document != chain.Document)
            return;

        var articleId = GuidedSupplyNetwork.Id(article)!.Value;
        var horizon = GuidedSupplyNetwork.Id(chain, "planningHorizon")!.Value;
        if (fixedPeriod is int requested && (requested < 0 || requested >= horizon))
            return;
        var initialSnapshot = instance.Snapshot();
        var articleDemands = GuidedSupplyNetwork.Records(chain, "demands")
            .Where(row => GuidedSupplyNetwork.Id(row, "itemId") == articleId)
            .ToLookup(row => GuidedSupplyNetwork.Id(row, "distributionCenterId"));
        var options = centers.Select(pair =>
        {
            var rows = articleDemands[pair.Key].Take(2).ToArray();
            var eligible = fixedPeriod.HasValue ? rows.Length == 0 : rows.Length <= 1;
            var route = eligible ? CenterArticleOptions(instance, pair.Value, includeRequested: !fixedPeriod.HasValue)
                .FirstOrDefault(option => ReferenceEquals(option.Article, article)) : null;
            return (Center: pair.Value, Existing: rows.Length == 1 ? rows[0] : null, Route: route);
        }).Where(option => option.Route is not null)
            .OrderBy(option => NodeTitle(option.Center), StringComparer.CurrentCultureIgnoreCase).ToArray();

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = fixedPeriod.HasValue ? ProductName(article) : $"{ProductName(article)} est un article de niveau 0. Aucune quantité positive n’est déclarée dans un centre de distribution.",
            TextWrapping = TextWrapping.Wrap
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = fixedPeriod is int displayed ? $"Ajouter une demande · Période {displayed + 1}" : "Demande à renseigner", Content = panel, CloseButtonText = UiLanguage.Text("Fermer", "Close"),
            DefaultButton = ContentDialogButton.Close
        };
        if (options.Length == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = fixedPeriod.HasValue ? "Aucun dépôt supplémentaire ne peut recevoir une demande pour cet article. Vérifiez les approvisionnements dans le schéma logistique." : "Pour ajouter une demande, référencez d’abord l’article dans un entrepôt qui peut approvisionner un dépôt.",
                TextWrapping = TextWrapping.Wrap
            });
            await dialog.ShowAsync();
            return;
        }

        var destination = new ComboBox
        {
            Header = UiLanguage.Text("Centre de distribution", "Distribution centre"), ItemsSource = options.Select(option =>
                $"{(string?)option.Center.Attribute("name") ?? NodeTitle(option.Center)} · Réf. {GuidedSupplyNetwork.Id(option.Center)}").ToArray(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var warehouse = UiLanguage.Attach(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, ComboBox.HeaderProperty, "Entrepôt d’approvisionnement", "Supplying warehouse");
        var period = UiLanguage.Attach(new TextBox { Text = (fixedPeriod.GetValueOrDefault() + 1).ToString(CultureInfo.CurrentCulture) },
            TextBox.HeaderProperty, $"Période (1 à {horizon})", $"Period (1 to {horizon})");
        var quantity = UiLanguage.Attach(new TextBox { PlaceholderText = "Ex. 12" }, TextBox.HeaderProperty, "Quantité demandée", "Demand quantity");
        NumericInput.Filter(period, NumericInput.NumberKind.Integer);
        NumericInput.Filter(quantity, NumericInput.NumberKind.Decimal, scientific: true);
        panel.Children.Add(destination);
        panel.Children.Add(warehouse);
        if (!fixedPeriod.HasValue)
            panel.Children.Add(period);
        panel.Children.Add(quantity);
        dialog.PrimaryButtonText = UiLanguage.Text("Ajouter la demande", "Add demand");
        dialog.IsPrimaryButtonEnabled = false;

        void RefreshWarehouses()
        {
            var sources = destination.SelectedIndex >= 0 ? options[destination.SelectedIndex].Route?.Warehouses : null;
            warehouse.ItemsSource = sources?.Select(site =>
                $"{NetworkDiagram.Name(site)} · {(site.Kind == SiteKind.PlantWarehouse ? "Usine" : "Entrepôt")} {GuidedSupplyNetwork.Id(site.Owner)}").ToArray();
            warehouse.Visibility = sources is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            warehouse.SelectedIndex = sources?.Length == 1 ? 0 : -1;
            UpdateConfirmation();
        }

        bool CanApply(out int targetPeriod, out double amount)
        {
            var validPeriod = int.TryParse(period.Text, out targetPeriod) && targetPeriod >= 1 && targetPeriod <= horizon;
            var validAmount = TryDemandQuantity(quantity.Text, out amount) && amount > 0;
            return destination.SelectedIndex >= 0 && validPeriod && validAmount &&
                (warehouse.Visibility == Visibility.Collapsed || warehouse.SelectedIndex >= 0);
        }

        void UpdateConfirmation() => dialog.IsPrimaryButtonEnabled = CanApply(out _, out _);

        destination.SelectionChanged += (_, _) => RefreshWarehouses();
        warehouse.SelectionChanged += (_, _) => UpdateConfirmation();
        period.TextChanged += (_, _) => UpdateConfirmation();
        quantity.TextChanged += (_, _) => UpdateConfirmation();
        destination.SelectedIndex = options.Length == 1 ? 0 : -1;
        RefreshWarehouses();

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || !ReferenceEquals(document, instance) ||
            instance.Snapshot() != initialSnapshot || !CanApply(out var targetPeriod, out var amount))
            return;

        var selected = options[destination.SelectedIndex];
        try
        {
            var demand = selected.Existing;
            var route = selected.Route!;
            var source = warehouse.SelectedIndex >= 0 ? route.Warehouses[warehouse.SelectedIndex] : null;
            if (demand is null)
            {
                AddCenterArticle(instance, selected.Center, article, source);
                demand = GuidedSupplyNetwork.Records(chain, "demands").Single(row =>
                    GuidedSupplyNetwork.Id(row, "itemId") == articleId &&
                    GuidedSupplyNetwork.Id(row, "distributionCenterId") == GuidedSupplyNetwork.Id(selected.Center));
            }

            else if (source is not null)
                GuidedNetworkEdits.AddFlow(instance, source, route.Destination, article);

            EnsureDemandPeriods(demand, horizon)[targetPeriod - 1].Value = amount.ToString("R", CultureInfo.InvariantCulture);
            Changed($"Ajout d’une demande · {ProductName(article)}", anchor: selected.Center);
            if (fixedPeriod is int origin)
            {
                productDemandPeriod = (articleId, origin);
                OpenSheet(1);
                DiagramHistoryButton.Focus(FocusState.Programmatic);
            }
            else
            {
                OpenSheet(2);
                Open(selected.Center);
            }
            SetResult("La demande a été renseignée. Ctrl+Z annule cette modification.", InfoBarSeverity.Success);
        }
        catch (InvalidOperationException error)
        {
            SetResult(error.Message, InfoBarSeverity.Error);
        }
    }
}
