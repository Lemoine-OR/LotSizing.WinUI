using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private static FontIcon ProductDemandWarning()
    {
        var icon = new FontIcon { Glyph = "\uE7BA", FontSize = 16, Foreground = Brush(155, 73, 5), VerticalAlignment = VerticalAlignment.Center };
        UiLanguage.Attach(icon, AutomationProperties.NameProperty, "Attention : aucune demande positive", "Warning: no positive demand");
        UiLanguage.Attach(icon, ToolTipService.ToolTipProperty, "Article de niveau 0 sans demande positive.", "Level 0 item without positive demand.");
        return icon;
    }

    private Button ProductDemandAction(XElement article, IReadOnlyDictionary<int, XElement> centers, bool showLabel = false)
    {
        var button = new Button
        {
            Content = showLabel
                ? new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 5,
                    Children = { ProductDemandWarning(), UiLanguage.Attach(new TextBlock { FontSize = 11 }, TextBlock.TextProperty, "Demande à renseigner", "Demand required") }
                }
                : ProductDemandWarning(),
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(4, 1, 4, 1),
            VerticalAlignment = VerticalAlignment.Center
        };
        UiLanguage.Attach(button, AutomationProperties.NameProperty,
            $"Examiner l’anomalie de {ProductName(article)} : aucune demande positive",
            $"Review issue for {ProductName(article)}: no positive demand");
        UiLanguage.Attach(button, ToolTipService.ToolTipProperty, "Voir l’anomalie et ajouter une demande", "View the issue and add demand");
        button.Click += async (_, _) => await CorrectMissingProductDemand(article, centers);
        return button;
    }

    private Border ProductDemandCard(XElement article, IReadOnlyDictionary<int, XElement> centers, IEnumerable<XElement> demands,
        int horizon, bool hasDemand, bool isRootProduct)
    {
        const int pageSize = 10;
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(UiLanguage.Attach(new TextBlock { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
            TextBlock.TextProperty, "Demande en distribution", "Distribution demand"));

        if (horizon is not (> 0 and <= 10_000))
        {
            body.Children.Add(UiLanguage.Attach(new TextBlock(), TextBlock.TextProperty, "Renseignez un horizon valide pour calculer les demandes.", "Set a valid planning horizon to calculate demand."));
            return InspectorCard(body);
        }

        var series = demands.GroupBy(demand => GuidedSupplyNetwork.Id(demand, "distributionCenterId")!.Value)
            .Select(group =>
            {
                var center = centers[group.Key];
                var name = (string?)center.Attribute("name") ?? $"Centre {group.Key}";
                var byPeriod = new double[horizon];
                var records = group.Take(2).ToArray();
                var ambiguous = records.Length > 1;
                var incomplete = ambiguous;
                if (!ambiguous)
                {
                    var quantities = records[0].Elements("quantities").Take(horizon + 1).ToArray();
                    incomplete |= quantities.Length != horizon;
                    for (var period = 0; period < Math.Min(horizon, quantities.Length); period++)
                    {
                        var amount = ReadDemandValue(quantities[period]);
                        incomplete |= !amount.HasValue;
                        byPeriod[period] = amount ?? 0;
                    }
                }
                return (Center: center, Name: name, Values: byPeriod, Incomplete: incomplete, Ambiguous: ambiguous);
            }).OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var requestingCenters = series.Count(row => row.Values.Any(value => value > 0));
        var partial = series.Any(row => row.Incomplete);

        var reason = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        if (isRootProduct && !hasDemand)
            reason.Children.Add(ProductDemandAction(article, centers));
        var (reasonFrench, reasonEnglish) = (hasDemand, requestingCenters, partial, isRootProduct) switch
        {
            (true, 0, _, _) => ("Article fini · quantités à vérifier", "Finished item · check quantities"),
            (true, _, true, _) => ($"Article fini · au moins {requestingCenters:N0} dépôt{(requestingCenters == 1 ? "" : "s")} demandeur{(requestingCenters == 1 ? "" : "s")}", $"Finished item · at least {requestingCenters:N0} requesting depot(s)"),
            (true, _, false, _) => ($"Article fini · {requestingCenters:N0} dépôt{(requestingCenters == 1 ? "" : "s")} demandeur{(requestingCenters == 1 ? "" : "s")}", $"Finished item · {requestingCenters:N0} requesting depot(s)"),
            (false, _, _, true) => ("Niveau 0 · demande à renseigner", "Level 0 · demand required"),
            _ => ("Aucune demande positive en distribution", "No positive distribution demand")
        };
        reason.Children.Add(UiLanguage.Attach(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        }, TextBlock.TextProperty, reasonFrench, reasonEnglish));
        body.Children.Add(reason);
        if (series.Length == 0)
            return InspectorCard(body);

        if (partial)
            body.Children.Add(new TextBlock
            {
                Text = UiLanguage.Text("Les séries en double et les valeurs invalides ou hors horizon sont exclues du graphique.", "Duplicate series and invalid or out-of-horizon values are excluded from the chart."),
                TextWrapping = TextWrapping.Wrap
            });

        var legend = new StackPanel { Spacing = 4, Orientation = Orientation.Horizontal };
        var lines = series.Select((row, index) => (row.Name, Color: DemandSeriesColor(index), row.Values)).ToArray();
        var toggles = new CheckBox[series.Length];
        for (var index = 0; index < series.Length; index++)
        {
            var row = series[index];
            var caption = row.Ambiguous ? $"{row.Name} · quantité à vérifier" : row.Name;
            var toggle = new CheckBox
            {
                IsChecked = true, MinWidth = 0, Padding = new Thickness(4, 3, 5, 3),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new Border { Width = 9, Height = 9, Background = lines[index].Color, CornerRadius = new CornerRadius(2),
                            VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = caption }
                    }
                }
            };
            AutomationProperties.SetName(toggle, $"Afficher {caption}");
            toggles[index] = toggle;
            var button = new Button { Content = new SymbolIcon(Symbol.Forward), Padding = new Thickness(5, 3, 5, 3) };
            AutomationProperties.SetName(button, $"Ouvrir {caption}");
            ToolTipService.SetToolTip(button, $"Ouvrir la fiche de {row.Name}");
            button.Click += (_, _) =>
            {
                if (busy || row.Center.Document != document?.Root.Document)
                    return;
                OpenSheet(2);
                Open(row.Center);
            };
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 3, Children = { toggle, button }
            });
        }
        body.Children.Add(new ScrollViewer
        {
            Content = legend, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });

        var viewMode = new ComboBox
        {
            ItemsSource = new[]
            {
                UiLanguage.Attach(new ComboBoxItem(), ContentControl.ContentProperty, "Par période", "By period"),
                UiLanguage.Attach(new ComboBoxItem(), ContentControl.ContentProperty, "Cumul par période", "Total by period")
            },
            SelectedIndex = 0
        };
        UiLanguage.Attach(viewMode, AutomationProperties.NameProperty, "Vue des demandes de l’article", "Item demand view");
        var viewHint = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { viewMode, viewHint } });
        var cumulative = new CheckBox
        {
            Content = UiLanguage.Attach(new TextBlock { Foreground = DemandCumulativeColor() }, TextBlock.TextProperty,
                "Courbe de cumul depuis la période 1", "Cumulative line from period 1")
        };
        UiLanguage.Attach(cumulative, AutomationProperties.NameProperty, "Afficher la courbe de cumul depuis la période 1", "Show the cumulative line from period 1");
        var cumulativeLabels = UiLanguage.Attach(new CheckBox { IsEnabled = false }, ContentControl.ContentProperty, "Afficher les valeurs sur la courbe", "Show values on the line");
        body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children = { cumulative, cumulativeLabels }
        });
        var plot = new Canvas { Height = 240 };
        var plotStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var page = 0;
        var previous = new Button { Content = "‹" };
        var next = new Button { Content = "›" };
        var range = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        UiLanguage.Attach(previous, AutomationProperties.NameProperty, "Périodes précédentes", "Previous periods");
        UiLanguage.Attach(next, AutomationProperties.NameProperty, "Périodes suivantes", "Next periods");
        if (horizon > pageSize)
            body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { previous, range, next } });
        body.Children.Add(plotStatus);
        body.Children.Add(plot);
        foreach (var toggle in toggles)
            toggle.Click += (_, _) => Draw();
        viewMode.SelectionChanged += (_, _) => Draw();
        cumulative.Click += (_, _) => Draw();
        cumulativeLabels.Click += (_, _) => Draw();
        previous.Click += (_, _) => { page--; Draw(); };
        next.Click += (_, _) => { page++; Draw(); };
        plot.SizeChanged += (_, _) => Draw();
        Draw();

        void Draw()
        {
            var first = page * pageSize;
            var count = Math.Min(pageSize, horizon - first);
            UiLanguage.Attach(range, TextBlock.TextProperty, $"Périodes {first + 1} à {first + count} sur {horizon}",
                $"Periods {first + 1} to {first + count} of {horizon}");
            previous.IsEnabled = first > 0;
            next.IsEnabled = first + count < horizon;
            cumulativeLabels.IsEnabled = cumulative.IsChecked == true;
            var stacked = viewMode.SelectedIndex == 1;
            UiLanguage.Attach(viewHint, TextBlock.TextProperty,
                stacked ? "Total des dépôts pour chaque période" : "Quantité de chaque dépôt pour chaque période",
                stacked ? "Depot total for each period" : "Each depot’s quantity for each period");
            UiLanguage.Attach(plot, AutomationProperties.NameProperty,
                stacked ? "Total de la demande par période" : "Demande par période et par dépôt",
                stacked ? "Total demand by period" : "Demand by period and depot");
            var selectedLines = lines.Where((_, index) => toggles[index].IsChecked == true).ToArray();
            if (selectedLines.Length == 0)
            {
                plot.Visibility = Visibility.Collapsed;
                plotStatus.Visibility = Visibility.Visible;
                UiLanguage.Attach(plotStatus, TextBlock.TextProperty, "Cochez au moins un dépôt pour afficher ses demandes.", "Select at least one depot to show its demand.");
                return;
            }

            var visible = selectedLines.Select(line => (line.Name, line.Color, line.Values[first..(first + count)])).ToArray();
            var maximum = Enumerable.Range(0, count).Max(index => visible.Sum(line => line.Item3[index]));
            var canRender = !stacked || double.IsFinite(maximum);
            double[]? runningTotals = null;
            double? runningAxisMaximum = null;
            if (cumulative.IsChecked == true && canRender)
            {
                var sums = new double[count];
                var total = 0d;
                for (var period = 0; period < horizon; period++)
                {
                    foreach (var line in selectedLines)
                        total += line.Values[period];
                    if (period >= first && period < first + count)
                        sums[period - first] = total;
                }
                if (double.IsFinite(sums[^1]))
                    runningTotals = sums;
                if (double.IsFinite(total))
                    runningAxisMaximum = total;
            }

            plot.Visibility = canRender ? Visibility.Visible : Visibility.Collapsed;
            var cumulativeOverflow = cumulative.IsChecked == true && runningTotals is null;
            UiLanguage.Attach(plotStatus, TextBlock.TextProperty,
                !canRender ? "Le total d’au moins une période dépasse la plage du graphique."
                    : cumulativeOverflow ? "Le cumul depuis la période 1 dépasse la plage du graphique." : "",
                !canRender ? "At least one period total is outside the chart range."
                    : cumulativeOverflow ? "The cumulative total from period 1 is outside the chart range." : "");
            plotStatus.Visibility = plotStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (canRender)
                RenderDemandChart(plot, first, count, visible, grouped: true, showLabels: true, stacked: stacked,
                    axisTitle: "Demande de la période (unités)", scaleMaximum: double.IsFinite(maximum) ? maximum : null,
                    runningTotals: runningTotals, runningAxisMaximum: runningAxisMaximum, showRunningLabels: cumulativeLabels.IsChecked == true);
        }
        return InspectorCard(body);
    }
}
