using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private (int? Article, int? Center, int Period, bool Anomalies) demandControlFilter;
    private (XElement Demand, int Period)? demandControlTarget;

    private async Task CorrectDemandSourcing(XElement chain, XElement center, int articleId, string title)
    {
        var instance = document;
        if (busy || instance is null || chain.Document != instance.Root.Document)
            return;

        var route = CenterArticleOptions(instance, center, includeRequested: true)
            .FirstOrDefault(option => GuidedSupplyNetwork.Id(option.Article) == articleId);
        var choices = route?.Warehouses ?? [];
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(new TextBlock
        {
            Text = $"{title} · {NodeTitle(center)}",
            TextWrapping = TextWrapping.Wrap
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = UiLanguage.Text("Approvisionnement de la demande", "Demand sourcing"), Content = content, CloseButtonText = UiLanguage.Text("Fermer", "Close"),
            DefaultButton = ContentDialogButton.Close
        };
        if (choices.Length == 0)
        {
            content.Children.Add(MetadataText(
                "Aucun entrepôt compatible ne référence cet article. Référencez-le dans le stock d’un entrepôt, puis revenez au contrôle.",
                "This item is not listed at any compatible warehouse. Add it to the inventory of an eligible warehouse, then return to the review."));
            await dialog.ShowAsync();
            return;
        }

        var source = new ComboBox
        {
            Header = UiLanguage.Text("Entrepôt qui approvisionne le dépôt", "Warehouse supplying the depot"),
            ItemsSource = choices.Select(site => $"{NetworkDiagram.Name(site)} · {(site.Kind == SiteKind.PlantWarehouse ? UiLanguage.Text("Usine", "Plant") : UiLanguage.Text("Entrepôt", "Warehouse"))} {GuidedSupplyNetwork.Id(site.Owner)}").ToArray(),
            SelectedIndex = choices.Length == 1 ? 0 : -1
        };
        content.Children.Add(source);
        dialog.PrimaryButtonText = UiLanguage.Text("Créer l’approvisionnement", "Create supply link");
        dialog.IsPrimaryButtonEnabled = source.SelectedIndex >= 0;
        source.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = source.SelectedIndex >= 0;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || !ReferenceEquals(document, instance) ||
            source.SelectedIndex < 0 || route is null)
            return;

        try
        {
            GuidedNetworkEdits.AddFlow(instance, choices[source.SelectedIndex], route.Destination, route.Article);
            Changed(UiLanguage.Text($"Approvisionnement · {title}", $"Supply link · {title}"), anchor: center);
            Open(center);
            SetResult(UiLanguage.Text("Approvisionnement créé. Ctrl+Z permet de l’annuler.", "Supply link created. Press Ctrl+Z to undo."), InfoBarSeverity.Success);
        }
        catch (InvalidOperationException error)
        {
            var message = error.Message == "Cette liaison ou cet article n’est plus disponible."
                ? UiLanguage.Text(error.Message, "This link or item is no longer available.") : error.Message;
            SetResult(message, InfoBarSeverity.Error);
        }
    }

    private (int ArticleId, int CenterId, int Period)? productDemandReturn;
    private (int ArticleId, int Period)? productDemandPeriod;

    private void OpenDemandCell(XElement center, XElement demand, int period, int? productId = null)
    {
        if (busy || document is null || center.Document != document.Root.Document || demand.Document != document.Root.Document)
            return;

        if (selectedSheet != 2 || diagramOpen)
            OpenSheet(2);
        productDemandReturn = productId is int articleId && GuidedSupplyNetwork.Id(center) is int centerId
            ? (articleId, centerId, period) : null;
        demandControlTarget = (demand, period);
        Open(center);
    }

    private void ShowDemandControl(XElement chain)
    {
        productDemandReturn = null;
        current = null;
        fields.Clear();
        Fields.Children.Clear();
        RecordLinks.Visibility = Visibility.Collapsed;
        BackButton.IsEnabled = false;
        UpdateHistoryButtons();
        UiLanguage.Attach(Location, TextBlock.TextProperty, "Distribution / Contrôle multi-dépôts", "Distribution / Cross-depot review");

        var content = new StackPanel { Spacing = 10 };
        var back = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "← Centres de distribution", "← Distribution centres");
        back.Click += (_, _) => OpenSheet(2);
        content.Children.Add(back);
        content.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
            TextBlock.TextProperty, "Contrôle des demandes multi-dépôts", "Cross-depot demand review"));
        Fields.Children.Add(InspectorCard(content));
        FieldsScroll.ChangeView(0, 0, null, true);

        if (GuidedSupplyNetwork.Id(chain, "planningHorizon") is not int horizon || horizon is < 1 or > 10_000)
        {
            content.Children.Add(MetadataText("Renseignez un horizon valide pour contrôler les demandes.", "Set a valid planning horizon to review demand."));
            return;
        }

        var centers = GuidedSupplyNetwork.Records(chain, "distributionCenters").GroupBy(center => GuidedSupplyNetwork.Id(center))
            .Where(group => group.Key is > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key!.Value, group => group.Single());
        var articles = GuidedSupplyNetwork.Records(chain, "items").GroupBy(article => GuidedSupplyNetwork.Id(article))
            .Where(group => group.Key is > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key!.Value, group => ProductName(group.Single()));
        var series = GuidedSupplyNetwork.Records(chain, "demands")
            .Select(record => (Record: record, Center: GuidedSupplyNetwork.Id(record, "distributionCenterId"),
                Article: GuidedSupplyNetwork.Id(record, "itemId")))
            .Where(row => row.Center.HasValue && centers.ContainsKey(row.Center.Value))
            .Select(row => (row.Record, Center: row.Center!.Value, row.Article,
                Values: row.Record.Elements("quantities").Take(horizon).ToArray()))
            .OrderBy(row => NodeTitle(centers[row.Center])).ThenBy(row => row.Article).ToArray();

        var supplied = document is null ? [] : GuidedSupplyNetwork.From(document.Root).Flows
            .Where(flow => flow.Kind == FlowKind.DistributionSourcing)
            .Select(flow => (GuidedSupplyNetwork.Id(flow.Destination.Record), GuidedSupplyNetwork.Id(flow.Record, "itemId"))).ToHashSet();
        var demandedArticles = series.Select(row => row.Article).ToHashSet();
        var articleOptions = articles.Where(pair => demandedArticles.Contains(pair.Key)).OrderBy(pair => pair.Value).ToArray();
        var centerOptions = centers.OrderBy(pair => NodeTitle(pair.Value)).ToArray();
        var articlePicker = new ComboBox
        {
            ItemsSource = Options("Tous les articles", "All items",
                articleOptions.Select(item => $"{item.Value} · #{item.Key}")),
            SelectedIndex = Array.FindIndex(articleOptions, option => option.Key == demandControlFilter.Article) + 1
        };
        var centerPicker = new ComboBox
        {
            ItemsSource = Options("Tous les dépôts", "All depots",
                centerOptions.Select(item => $"{CenterName(item.Key)} · #{item.Key}")),
            SelectedIndex = Array.FindIndex(centerOptions, option => option.Key == demandControlFilter.Center) + 1
        };
        UiLanguage.Attach(articlePicker, ComboBox.HeaderProperty, "Article", "Item");
        UiLanguage.Attach(articlePicker, AutomationProperties.NameProperty, "Filtre Article", "Item filter");
        UiLanguage.Attach(centerPicker, ComboBox.HeaderProperty, "Dépôt", "Depot");
        UiLanguage.Attach(centerPicker, AutomationProperties.NameProperty, "Filtre Dépôt", "Depot filter");
        var periodPicker = new ComboBox
        {
            ItemsSource = Options("Toutes les périodes", "All periods", Enumerable.Range(1, horizon).Select(period => period.ToString())),
            SelectedIndex = Math.Clamp(demandControlFilter.Period, 0, horizon)
        };
        UiLanguage.Attach(periodPicker, ComboBox.HeaderProperty, "Période", "Period");
        UiLanguage.Attach(periodPicker, AutomationProperties.NameProperty, "Filtre Période", "Period filter");
        var anomalies = UiLanguage.Attach(new CheckBox { IsChecked = demandControlFilter.Anomalies, VerticalAlignment = VerticalAlignment.Bottom }, ContentControl.ContentProperty, "Anomalies uniquement", "Issues only");
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Children = { articlePicker, centerPicker, periodPicker, anomalies }
        });

        var header = MakeRow(heading: true);
        Put(header, 0, Text("Article", "Item", heading: true));
        Put(header, 1, Text("Dépôt", "Depot", heading: true));
        Put(header, 2, Text("Période", "Period", heading: true));
        Put(header, 3, Text("Quantité", "Quantity", heading: true));
        Put(header, 4, Text("État", "Status", heading: true));
        content.Children.Add(header);
        var results = new StackPanel { Spacing = 3 };
        content.Children.Add(results);
        var previous = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Précédent", "Previous");
        var next = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Suivant", "Next");
        var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal,
            Children = { previous, next, summary } });

        var page = 0;
        const int pageSize = 30;
        articlePicker.SelectionChanged += (_, _) => Reset();
        centerPicker.SelectionChanged += (_, _) => Reset();
        periodPicker.SelectionChanged += (_, _) => Reset();
        anomalies.Click += (_, _) => Reset();
        previous.Click += (_, _) => { page--; Draw(); };
        next.Click += (_, _) => { page++; Draw(); };
        Draw();

        void Reset()
        {
            page = 0;
            Draw();
        }

        void Draw()
        {
            var articleId = articlePicker.SelectedIndex > 0 ? articleOptions[articlePicker.SelectedIndex - 1].Key : (int?)null;
            var centerId = centerPicker.SelectedIndex > 0 ? centerOptions[centerPicker.SelectedIndex - 1].Key : (int?)null;
            var period = Math.Max(0, periodPicker.SelectedIndex);
            var onlyAnomalies = anomalies.IsChecked == true;
            demandControlFilter = (articleId, centerId, period, onlyAnomalies);
            var rows = series.Where(row => (!articleId.HasValue || row.Article == articleId) &&
                    (!centerId.HasValue || row.Center == centerId))
                .SelectMany(row => (period == 0 ? Enumerable.Range(0, horizon) : [period - 1]).Select(index =>
                {
                    var node = row.Values.ElementAtOrDefault(index);
                    var missing = string.IsNullOrWhiteSpace(node?.Value);
                    var quantity = node is null ? null : ReadDemandValue(node);
                    var noSource = quantity is > 0 && row.Article is int article && articles.ContainsKey(article)
                        && !supplied.Contains((row.Center, row.Article));
                    return (row.Record, row.Center, row.Article, Period: index, Missing: missing, Quantity: quantity, Raw: node?.Value, NoSource: noSource);
                }))
                .Where(row => !onlyAnomalies || !row.Quantity.HasValue || row.NoSource)
                .Skip(page * pageSize).Take(pageSize + 1).ToArray();

            results.Children.Clear();
            previous.IsEnabled = page > 0;
            next.IsEnabled = rows.Length > pageSize;
            UiLanguage.Attach(summary, TextBlock.TextProperty, rows.Length == 0 ? "Aucun résultat" : $"Page {page + 1}",
                rows.Length == 0 ? "No results" : $"Page {page + 1}");
            foreach (var row in rows.Take(pageSize))
            {
                var line = MakeRow();
                var itemName = row.Article is int id ? articles.GetValueOrDefault(id) : null;
                var title = itemName ?? "Article à vérifier";
                var englishTitle = itemName ?? "Check item";
                var centerName = CenterName(row.Center);
                var englishCentre = centerName;
                Put(line, 0, Text(title, englishTitle));
                Put(line, 1, Text(centerName, englishCentre));
                Put(line, 2, Text((row.Period + 1).ToString(CultureInfo.CurrentCulture)));
                Put(line, 3, Text(row.Quantity?.ToString("G", CultureInfo.CurrentCulture) ?? (row.Missing ? "—" : row.Raw ?? "—")));
                var (state, englishState) = row.Missing ? ("Manquante", "Missing") : row.Quantity is null ? ("Invalide", "Invalid")
                    : row.Quantity == 0 ? ("Zéro saisi", "Zero entered") : ("Renseignée", "Entered");
                if (row.NoSource && row.Article is int sourcingArticle)
                {
                    var correct = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, "Approvisionnement manquant", "Supply link missing");
                    UiLanguage.Attach(correct, AutomationProperties.NameProperty,
                        $"Corriger l’approvisionnement de {title} à {centerName}", $"Correct sourcing for {englishTitle} at {englishCentre}");
                    correct.Click += async (_, _) => await CorrectDemandSourcing(chain, centers[row.Center], sourcingArticle, UiLanguage.Text(title, englishTitle));
                    Put(line, 4, correct);
                }
                else if (row.Quantity is null)
                {
                    var correct = UiLanguage.Attach(new Button(), ContentControl.ContentProperty, $"{state} · Corriger", $"{englishState} · Correct");
                    UiLanguage.Attach(correct, AutomationProperties.NameProperty,
                        $"Corriger {title}, {centerName}, période {row.Period + 1}, quantité {state.ToLowerInvariant()}",
                        $"Correct {englishTitle}, {englishCentre}, period {row.Period + 1}, {englishState.ToLowerInvariant()} quantity");
                    correct.Click += (_, _) =>
                    {
                        OpenDemandCell(centers[row.Center], row.Record, row.Period);
                    };
                    Put(line, 4, correct);
                }
                else
                    Put(line, 4, Text(state, englishState));
                results.Children.Add(new Border { Child = line,
                    BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
                    BorderThickness = new Thickness(0, 0, 0, 1) });
            }
        }

        string CenterName(int id) => (string?)centers[id].Attribute("name") ?? $"Centre {id}";

        static object[] Options(string french, string english, IEnumerable<string> values) =>
            new object[] { UiLanguage.Attach(new ComboBoxItem(), ContentControl.ContentProperty, french, english) }
                .Concat(values).ToArray();

        static Grid MakeRow(bool heading = false)
        {
            var row = TableAppearance.Row(heading, spacing: 10, horizontalInset: 8);
            foreach (var weight in new[] { 2.2, 1.7, .8, 1.0, 1.8 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            return row;
        }

        static TextBlock Text(string value, string? english = null, bool heading = false) =>
            UiLanguage.Attach(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = heading ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal
            }, TextBlock.TextProperty, value, english ?? value);
    }
}
