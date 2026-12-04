using System.Xml.Linq;
using Windows.Foundation;
using LotSizing.Validation;
using LotSizingDataModel.Instance.Scientific;
using LotSizingDataModel.Instance.Notation;
using LotSizingDataModel.Instance.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private bool jumpToInstanceNotation;

    private FrameworkElement InstanceNotationCard(GuidedInstanceDocument source, bool bringIntoView)
    {
        var snapshot = source.Snapshot();
        var body = new StackPanel { Spacing = 10 };
        var status = NotationText("Analyse de l’instance…", "Analysing instance…");
        body.Children.Add(status);
        var card = MetadataCard("Notation de l’instance", Symbol.Tag, [body], "Instance notation");
        _ = PopulateAsync();
        return card;

        async Task PopulateAsync()
        {
            ScientificClassificationResult? classification;
            var details = NotationDetails(source.Root).ToArray();
            try
            {
                classification = await Task.Run(() =>
                {
                    var instance = LotSizingInstanceXmlSerializer.DeserializeFromString(snapshot, false, false);
                    return new ScientificClassificationEngine().Analyze(instance,
                        new ScientificClassificationRequest { NotationSchemeVersion = UniversalNotationScheme.StructuredVersion });
                });
            }
            catch (Exception)
            {
                classification = null;
            }

            body.Children.Clear();
            var beta = new HashSet<string>(StringComparer.Ordinal);
            if (classification?.DetectedNotation is not { } notation)
                body.Children.Add(NotationText("Notation indisponible. Vérifiez la cohérence de l’instance.",
                    "Notation unavailable. Check the instance for data issues."));
            else
            {
                var legacy = new UniversalLotSizingNotation(notation.Alpha, notation.Beta, notation.Gamma,
                    UniversalNotationScheme.ExtendedVersion).Render();
                var legacyFields = legacy.Split('|', StringSplitOptions.TrimEntries);
                var structured = notation.Render();
                body.Children.Add(new TextBlock
                {
                    Text = structured,
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true
                });

                var actions = NotationChips();
                actions.Children.Add(CopyButton("Copier la notation v3", "Copy notation v3", structured));
                actions.Children.Add(CopyButton("Copier la notation v2", "Copy notation v2", legacy));
                body.Children.Add(actions);
                body.Children.Add(NotationText("α · Structure", "α · Structure"));
                body.Children.Add(CodeChips(legacyFields[0].Split(',', StringSplitOptions.TrimEntries)));
                body.Children.Add(NotationText("β · Caractéristiques par rubrique", "β · Features by category"));

                foreach (var group in UniversalNotationRenderer.GroupBeta(notation.Beta))
                {
                    beta.UnionWith(group.Tokens);
                    var title = NotationGroupTitle(group.Key);
                    var header = new StackPanel { Spacing = 3 };
                    var heading = NotationText(title.Fr, title.En);
                    heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    header.Children.Add(heading);
                    var codes = string.Join(" · ", group.Tokens);
                    header.Children.Add(NotationText(codes, codes));

                    var definitions = new StackPanel { Spacing = 6 };
                    foreach (var token in group.Tokens)
                    {
                        var meaning = ExplainNotation(token);
                        var definition = new Grid { ColumnSpacing = 8 };
                        definition.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                        definition.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        definition.Children.Add(NotationText(token, token));
                        var explanation = NotationText(meaning.Fr, meaning.En);
                        Grid.SetColumn(explanation, 1);
                        definition.Children.Add(explanation);
                        definitions.Children.Add(definition);
                    }
                    body.Children.Add(new Expander
                    {
                        Header = header,
                        Content = definitions,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch
                    });
                }

                if (beta.Count == 0)
                    body.Children.Add(NotationText("Aucune caractéristique détectée.", "No features detected."));
                body.Children.Add(NotationText("γ · Objectif", "γ · Objective"));
                body.Children.Add(CodeChips(legacyFields[2].Split(',', StringSplitOptions.TrimEntries)));
            }

            if (classification?.NotationComparison is { HasDeclaredNotation: true } comparison)
            {
                var message = comparison.Kind switch
                {
                    ScientificNotationComparisonKind.Exact => ("Correspondance exacte", "Exact match"),
                    ScientificNotationComparisonKind.Compatible => ("Notation compatible", "Compatible notation"),
                    ScientificNotationComparisonKind.Incomplete => ("Notation incomplète", "Incomplete notation"),
                    ScientificNotationComparisonKind.Contradiction => ("Contradiction avec les données", "Conflicts with the instance data"),
                    ScientificNotationComparisonKind.InvalidDeclaredNotation => ("Notation invalide", "Invalid notation"),
                    _ => ("Comparaison indisponible", "Comparison unavailable")
                };
                var declaration = new StackPanel { Spacing = 6 };
                declaration.Children.Add(NotationText(comparison.DeclaredText, comparison.DeclaredText));
                declaration.Children.Add(NotationText(message.Item1, message.Item2));
                body.Children.Add(new Expander
                {
                    Header = NotationText("Notation déclarée dans l’instance", "Notation declared in the instance"),
                    Content = declaration,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                });
            }

            var unrepresented = details.Where(detail => !beta.Contains(detail.Code)).ToArray();
            if (unrepresented.Length > 0)
            {
                body.Children.Add(NotationText("Caractéristiques repérées dans les données",
                    "Features found in the instance data"));
                var chips = NotationChips();
                foreach (var detail in unrepresented)
                    chips.Children.Add(NotationChip(detail.LabelFr, detail.LabelEn, detail.Fr, detail.En));
                body.Children.Add(chips);
            }

            if (bringIntoView && card.IsLoaded && Fields.Children.Contains(card))
            {
                Fields.UpdateLayout();
                card.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
            }
        }
    }

    private Button CopyButton(string fr, string en, string notation)
    {
        var button = new Button { Content = NotationText(fr, en), Margin = new Thickness(0, 0, 8, 0) };
        button.Click += (_, _) =>
        {
            try
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(notation);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                SetResult(UiLanguage.Text("Notation copiée.", "Notation copied."), InfoBarSeverity.Success);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                SetResult(UiLanguage.Text("Le presse-papiers est indisponible.", "The clipboard is unavailable."), InfoBarSeverity.Warning);
            }
        };
        return button;
    }

    private static NotationWrapPanel CodeChips(IEnumerable<string> tokens)
    {
        var chips = NotationChips();
        foreach (var token in tokens.Where(token => token.Length > 0))
        {
            var explanation = ExplainNotation(token);
            chips.Children.Add(NotationChip(token, token, explanation.Fr, explanation.En));
        }
        return chips;
    }

    private static (string Fr, string En) NotationGroupTitle(string key) => key switch
    {
        "Demand" => ("Demande", "Demand"),
        "Production" => ("Fabrication et réglages", "Production and setups"),
        "Inventory" => ("Stocks et entrepôts", "Inventory and warehousing"),
        "Purchasing" => ("Achats", "Purchasing"),
        "Transport" => ("Transport, flotte et retours", "Transport, fleet and returns"),
        "Finance" => ("Budget et trésorerie", "Budget and cash flow"),
        "Capacity" => ("Capacités partagées", "Shared capacities"),
        "Scheduling" => ("Ordre des opérations", "Operation sequencing"),
        "Distribution" => ("Distribution", "Distribution"),
        "Network" => ("Réseau", "Network"),
        "Economics" => ("Coûts et tarification", "Costs and pricing"),
        _ => (key, key)
    };

    private static NotationWrapPanel NotationChips() => new();

    private sealed class NotationWrapPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children)
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            return Layout(availableSize.Width, arrange: false);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Layout(finalSize.Width, arrange: true);
            return finalSize;
        }

        private Size Layout(double width, bool arrange)
        {
            double x = 0, y = 0, lineHeight = 0, widest = 0;
            foreach (var child in Children)
            {
                var size = child.DesiredSize;
                if (x > 0 && x + size.Width > width)
                {
                    x = 0;
                    y += lineHeight;
                    lineHeight = 0;
                }
                if (arrange)
                    child.Arrange(new Rect(x, y, size.Width, size.Height));
                x += size.Width;
                widest = Math.Max(widest, x);
                lineHeight = Math.Max(lineHeight, size.Height);
            }
            return new Size(widest, y + lineHeight);
        }
    }

    private static TextBlock NotationText(string fr, string en, double width = double.NaN)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = double.IsNaN(width) ? double.PositiveInfinity : width };
        UiLanguage.Attach(text, TextBlock.TextProperty, fr, en);
        return text;
    }

    private static Button NotationChip(string labelFr, string labelEn, string fr, string en)
    {
        var button = new Button
        {
            Content = NotationText(labelFr, labelEn),
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(8, 3, 8, 3),
            CornerRadius = new CornerRadius(8)
        };
        var flyoutText = NotationText(fr, en, 320);
        var flyout = new Flyout { Content = flyoutText };
        flyout.Opening += (_, _) => flyoutText.Text = UiLanguage.Text(fr, en);
        button.Flyout = flyout;

        var tooltipText = NotationText(fr, en, 320);
        var tooltip = new ToolTip { Content = tooltipText };
        tooltip.Opened += (_, _) => tooltipText.Text = UiLanguage.Text(fr, en);
        ToolTipService.SetToolTip(button, tooltip);
        UiLanguage.Attach(button, AutomationProperties.HelpTextProperty, fr, en);
        return button;
    }

    private static IEnumerable<(string Code, string LabelFr, string LabelEn, string Fr, string En)> NotationDetails(XElement? root)
    {
        if (root?.Element("supplyChain") is not { } chain)
            yield break;

        if (root.Element("closedLoopReturnStreams")?.Elements("closedLoopReturnStream").Any() == true)
            yield return ("Returns", "Collecte et récupération", "Collection and recovery",
                "Des retours d’articles sont définis avec un entrepôt de récupération, un rendement et des coûts éventuels.",
                "Item returns are defined with a recovery warehouse, a yield and optional costs.");
        if (chain.Descendants("capacityConstraint").Any(capacity =>
            capacity.Elements("values").Any(value => value.Value == "INF") &&
            capacity.Elements("values").Any(value => value.Value != "INF")))
            yield return ("Cap:Mix", "Plafonds mixtes par période", "Mixed capacity limits by period",
                "Au moins une série contient à la fois des périodes plafonnées et des périodes sans plafond. Zéro signifie fermé.",
                "At least one series combines capped and uncapped periods. Zero means closed.");

        var fleets = GuidedSupplyNetwork.Records(chain, "transportResources")
            .Select(resource => resource.Element("physicalFleet"))
            .OfType<XElement>().ToArray();
        if (fleets.Length > 0)
            yield return ("Fleet", "Flotte physique", "Physical fleet",
                "Nombre de véhicules, capacité par véhicule et répartition initiale par site. Les véhicules sont suivis par site et par période.",
                "Vehicle count, capacity per vehicle and initial allocation by site. Vehicles are tracked by site and period.");
        if (fleets.Any(fleet => fleet.Element("emptyMovements")?.Elements("movement").Any() == true))
            yield return ("Fleet:Empty", "Trajets à vide", "Empty movements",
                "Les repositionnements à vide ont une durée et un coût facultatif propres à chaque sens.",
                "Empty repositioning has a direction-specific duration and optional cost.");
        if (chain.Element("cashFlowPolicy") is not null)
            yield return ("Cash", "Trésorerie", "Cash flow",
                "Politique de trésorerie avec solde initial, délais de paiement, flux fixes et, si activé, contrainte de solde minimal.",
                "Cash flow policy with an initial balance, payment delays, fixed flows and an optional minimum balance constraint.");
        if (GuidedSupplyNetwork.Records(chain, "productionRoutings")
            .Any(route => (string?)route.Attribute("operationOrderConfirmed") is "true" or "1" &&
                          (route.Element("workCenters")?.Elements().Skip(1).Any() ?? false)))
            yield return ("Route:Seq", "Ordre des opérations", "Operation order",
                "Ordre confirmé des opérations d’une gamme. La planification utilise le délai global de la gamme.",
                "Confirmed operation order on a routing. Planning uses the routing’s overall lead time.");
    }

    private static (string Fr, string En) ExplainNotation(string token)
    {
        if (NotationExplanations.TryGetValue(token, out var explanation))
            return explanation;
        if (token.StartsWith("Net:", StringComparison.Ordinal))
        {
            var codes = token[4..].Split([':', '(', ')', ';'], StringSplitOptions.RemoveEmptyEntries);
            var labels = codes.Select(code => code switch
            {
                "CL" => ("Boucle fermée", "Closed loop"),
                "F" => ("Flux directs", "Forward flows"),
                "R" => ("Flux inverses", "Reverse flows"),
                "SER" => ("Réseau en série", "Serial network"),
                "CONV" => ("Réseau convergent", "Converging network"),
                "DIV" => ("Réseau divergent", "Diverging network"),
                "TREE" => ("Réseau arborescent", "Tree network"),
                "GEN" => ("Réseau général", "General network"),
                "IND" => ("Sites indépendants", "Independent sites"),
                "UNK" => ("Topologie indéterminée", "Undetermined topology"),
                "CY" => ("Cycles", "Cycles"),
                "MS" => ("Sources multiples", "Multiple sources"),
                "TS" => ("Transbordement", "Transshipment"),
                _ when code.StartsWith("E", StringComparison.Ordinal) && int.TryParse(code.AsSpan(1), out var count)
                    => ($"{count} échelon(s)", $"{count} echelon(s)"),
                _ => (code, code)
            }).ToArray();
            return (string.Join(" · ", labels.Select(label => label.Item1)), string.Join(" · ", labels.Select(label => label.Item2)));
        }
        if (token.StartsWith("TP:", StringComparison.Ordinal) && token[3..].Split('=') is [var family, var pattern])
        {
            var (fr, en) = family switch
            {
                "Dem" => ("Demande", "Demand"),
                "SC" => ("Coût de réglage", "Setup cost"),
                "HC" => ("Coût de stockage", "Holding cost"),
                "PC" => ("Coût de production", "Production cost"),
                "CapP" => ("Capacité de production", "Production capacity"),
                "MinLot" => ("Taille minimale des lots", "Minimum lot size"),
                "SUT" => ("Temps de démarrage", "Start-up time"),
                "MaxLot" => ("Taille maximale des lots", "Maximum lot size"),
                "CapS" => ("Capacité fournisseur", "Supplier capacity"),
                _ => (family, family)
            };
            var (patternFr, patternEn) = pattern switch
            {
                "Z" => ("nul sur l’horizon", "zero throughout the horizon"),
                "C" => ("constant sur l’horizon", "constant throughout the horizon"),
                "NI" => ("non croissant", "non-increasing"),
                "ND" => ("non décroissant", "non-decreasing"),
                "G" => ("variable", "general time pattern"),
                _ => (pattern, pattern)
            };
            return ($"{fr} · Profil {patternFr}", $"{en} · {patternEn}");
        }
        return ("Code de la notation officielle. Explication indisponible.", "Official notation code. Explanation unavailable.");
    }

    private static readonly IReadOnlyDictionary<string, (string Fr, string En)> NotationExplanations =
        new Dictionary<string, (string Fr, string En)>(StringComparer.Ordinal)
        {
            ["1"] = ("Un seul article", "Single item"),
            ["m"] = ("Plusieurs articles", "Multiple items"),
            ["?"] = ("Nombre d’articles indéterminé", "Undetermined item count"),
            ["SL"] = ("Nomenclature à un niveau", "Single-level item structure"),
            ["ML:IND"] = ("Articles indépendants", "Independent items"),
            ["ML:SER"] = ("Nomenclature en série", "Serial item structure"),
            ["ML:ASM"] = ("Nomenclature d’assemblage", "Assembly item structure"),
            ["ML:ARB"] = ("Nomenclature arborescente", "Arborescent item structure"),
            ["ML:GEN"] = ("Nomenclature générale", "General item structure"),
            ["ML:?"] = ("Structure multiniveau indéterminée", "Undetermined multilevel item structure"),
            ["Level:?"] = ("Nombre de niveaux indéterminé", "Undetermined number of levels"),
            ["None"] = ("Aucune caractéristique détectée", "No features detected"),
            ["Dem"] = ("Demande", "Demand"),
            ["Det"] = ("Demande déterministe", "Deterministic demand"),
            ["DVar"] = ("Demande variable selon la période", "Time-varying demand"),
            ["Prod"] = ("Production", "Production"),
            ["Uncap:P"] = ("Production sans plafond", "Uncapacitated production"),
            ["Cap:P"] = ("Capacité de production", "Production capacity"),
            ["Cap:Shared"] = ("Capacité de production partagée", "Shared production capacity"),
            ["Cap:Var"] = ("Capacité de production variable par période", "Time-varying production capacity"),
            ["Cap:S"] = ("Capacité fournisseur", "Supplier capacity"),
            ["Cap:T"] = ("Capacité de transport", "Transport capacity"),
            ["Cap:W"] = ("Capacité de stockage", "Warehouse capacity"),
            ["SC"] = ("Coût de réglage", "Setup cost"),
            ["ST"] = ("Temps de réglage", "Setup time"),
            ["SU"] = ("Coût de démarrage", "Start-up cost"),
            ["LT:P"] = ("Délai de fabrication", "Production lead time"),
            ["SUT"] = ("Temps de démarrage", "Start-up time"),
            ["MinLot"] = ("Taille minimale des lots", "Minimum lot size"),
            ["MaxLot"] = ("Taille maximale des lots", "Maximum lot size"),
            ["LotMult"] = ("Multiple de taille de lot", "Lot size multiple"),
            ["AddCap:P"] = ("Capacité supplémentaire de production", "Additional production capacity"),
            ["AddCap:W"] = ("Capacité supplémentaire de stockage", "Additional warehouse capacity"),
            ["AddCap:T"] = ("Capacité supplémentaire de transport", "Additional transport capacity"),
            ["InitInv"] = ("Stock initial", "Initial inventory"),
            ["SS"] = ("Stock de sécurité", "Safety stock"),
            ["BL"] = ("Demande reportée", "Backlogging"),
            ["LS"] = ("Ventes perdues", "Lost sales"),
            ["Buy"] = ("Achats", "Purchasing"),
            ["LT:S"] = ("Délai fournisseur", "Supplier lead time"),
            ["Tr"] = ("Transport", "Transportation"),
            ["LT:T"] = ("Délai de transport", "Transport lead time"),
            ["Dist"] = ("Distribution", "Distribution"),
            ["Fleet"] = ("Flotte physique partagée entre les liaisons affectées", "Physical fleet shared by assigned lanes"),
            ["Fleet:Empty"] = ("Trajets à vide orientés avec leur propre durée", "Directional empty trips with their own travel time"),
            ["Fleet:EmptyCost"] = ("Coût par véhicule déclaré pour un trajet à vide", "Per-vehicle cost specified for an empty trip"),
            ["Cash"] = ("Politique de trésorerie avec délais de paiement", "Cash flow policy including payment delays"),
            ["Cash:Min"] = ("Contrôle du solde minimal de trésorerie activé", "Minimum cash balance enforcement enabled"),
            ["Returns"] = ("Collecte et récupération des retours", "Return collection and recovery"),
            ["Cap:Mix"] = ("Série de capacité avec périodes plafonnées et sans plafond", "Capacity series with capped and uncapped periods"),
            ["Route:Seq"] = ("Ordre confirmé sur au moins une gamme à plusieurs opérations", "Confirmed order on at least one multi-operation routing"),
            ["Fin"] = ("Budget périodique des dépenses d’exploitation", "Periodic operating expenditure budget"),
            ["Sched"] = ("Ordonnancement intégré", "Integrated scheduling"),
            ["Bucket:BB"] = ("Ordonnancement en grandes périodes", "Big-bucket scheduling"),
            ["Bucket:SB"] = ("Ordonnancement en petites périodes", "Small-bucket scheduling"),
            ["Bucket:MM"] = ("Ordonnancement en macropériodes et micropériodes", "Macro–micro scheduling"),
            ["InitSetup"] = ("État initial du réglage", "Initial setup state"),
            ["SCO"] = ("Réglage conservé entre périodes", "Setup carryover"),
            ["SDCT"] = ("Temps de changement dépendant de la séquence", "Sequence-dependent changeover time"),
            ["SDCC"] = ("Coût de changement dépendant de la séquence", "Sequence-dependent changeover cost"),
            ["MaxSetup"] = ("Nombre maximal de réglages", "Maximum setup count"),
            ["SchedRes:1"] = ("Ressource unique d’ordonnancement", "Single scheduling resource"),
            ["SBProd:0F"] = ("Petite période sans production ou utilisée à pleine capacité", "Small-bucket all-or-nothing production"),
            ["SBProd:Cont"] = ("Production continue en petite période", "Small-bucket continuous production"),
            ["BucketItems:1"] = ("Au plus un article produit par période", "At most one produced item per bucket"),
            ["BucketItems:2"] = ("Au plus deux articles produits par période", "At most two produced items per bucket"),
            ["SetupTrans:1"] = ("Au plus un changement de réglage par période", "At most one setup transition per bucket"),
            ["MicroGrid"] = ("Grille explicite de micropériodes", "Explicit microperiod grid"),
            ["MicroLen:Var"] = ("Durée variable des micropériodes", "Variable-length microperiods"),
            ["MicroLen:Fix"] = ("Durée fixe des micropériodes", "Fixed-length microperiods"),
            ["MicroItem:1"] = ("Un article par micropériode", "One item per microperiod"),
            ["MicroItem:N"] = ("Plusieurs articles par micropériode", "Multiple items per microperiod"),
            ["MicroN:Var"] = ("Nombre variable de micropériodes", "Variable microperiod count"),
            ["SCO:0"] = ("Report du réglage interdit", "Setup carryover forbidden"),
            ["Group"] = ("Contrainte de regroupement", "Grouping constraint"),
            ["SetupFam"] = ("Familles de réglage", "Production setup families"),
            ["SetupFamT"] = ("Temps de réglage par famille", "Production setup family times"),
            ["Cost:NS"] = ("Coûts de production et de stockage non spéculatifs", "Non-speculative production and holding costs"),
            ["ProdMode:0F"] = ("Production nulle ou à pleine capacité", "Zero-or-full-capacity production"),
            ["Obj:Econ"] = ("Objectif économique", "Economic objective"),
            ["Obj:Multi"] = ("Plusieurs objectifs", "Multiple objectives"),
            ["Obj:Fin"] = ("Objectif financier", "Financial objective"),
            ["Obj:Sust"] = ("Objectif de durabilité", "Sustainability objective"),
            ["Obj:Service"] = ("Objectif de niveau de service", "Service-level objective"),
            ["Obj:?"] = ("Objectif indéterminé", "Undetermined objective"),
        };
}

