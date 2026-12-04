using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace LotSizing.Desktop;

public sealed partial class MainWindow
{
    private sealed record Guide(string Key, string Title, Symbol Icon, string Intro, string Tags, string[] Steps, string? Action = null);
    private static readonly Guide[] FrenchGuides =
    [
        new("start", "Créer ma première instance", Symbol.Play, "Suivez Kit Atlas du catalogue à la réouverture de l’instance.", "débuter tutoriel exemple démonstration horizon",
            ["Donnez un nom à l’instance et choisissez l’horizon dans Identité et horizon.",
             "Ajoutez Kit Atlas au catalogue, puis déclarez sa fabrication à Usine Lille. Stockez l’article à Stock Lille et à Hub Centre.",
             "Créez Dépôt Paris et l’approvisionnement Hub Centre → Dépôt Paris. Saisissez 24 unités en période 1.",
             "Déclarez la livraison Métal Nord → Hub Centre, vérifiez l’instance, enregistrez-la, puis rouvrez le XML."]),
        new("articles", "Articles et nomenclatures", Symbol.List, "Déclarez le catalogue avant de composer les nomenclatures.", "produit fini niveau composant demande échelon graphe",
            ["Ajoutez les articles. Sur la fiche du parent, choisissez Ajouter un composant puis indiquez la quantité par parent.",
             "Utilisez la vue à plat pour totaliser un composant partagé entre plusieurs branches.",
             "Un article affiche le badge Article fini quand il a une demande positive. Niveau 0 décrit sa position dans la nomenclature."], "Ouvrir les articles"),
        new("sites", "Stocks, sites et capacités", Symbol.MapPin, "Préparez les sites et les articles qu’ils peuvent stocker.", "entrepôt usine poste de charge zéro infini sans plafond coût stock initial",
            ["Ouvrez l’entrepôt et utilisez Gérer les articles stockés pour y ajouter Kit Atlas.",
             "La capacité de l’article limite son occupation. Le plafond de l’entrepôt limite l’occupation totale.",
             "Dans une grille de capacité, utilisez le menu du clic droit. Sans plafond vaut ∞ et Fermé vaut 0."], "Ouvrir les sites"),
        new("production", "Configurer une gamme de fabrication", Symbol.Setting, "Kit Atlas est fabriqué à Usine Lille sur Assemblage final.", "production usine opérations poste travail capacité gamme",
            ["Dans Usine Lille, déclarez Kit Atlas dans Articles fabriqués.",
             "Ajoutez une gamme d’un délai d’une période et affectez le poste Assemblage final à son opération.",
             "Renseignez une consommation unitaire de 2 et ouvrez Assemblage final pour consulter sa capacité par période."], "Ouvrir la fiche usine"),
        new("distribution", "Saisir une demande par période", Symbol.Calendar, "Une demande se renseigne dans la fiche d’un centre de distribution.", "dépôt paris demande excel grille distribution article indisponible",
            ["Stockez d’abord l’article à Hub Centre et créez l’approvisionnement vers Dépôt Paris.",
             "Ouvrez Dépôt Paris, puis Ajouter un article au centre. La liste propose les articles déjà approvisionnés. Avec un entrepôt éligible, vous pouvez aussi créer l’approvisionnement en ajoutant l’article.",
             "Dans la grille de Kit Atlas, saisissez 24 en période 1. Le graphique reprend cette quantité."], "Ouvrir Distribution"),
        new("network", "Créer un flux dans le schéma", Symbol.Link, "Ouvrez les paramètres d’un site ou d’un flux sans quitter le schéma.", "liaison approvisionnement schéma flux transport flèche",
            ["Ouvrez Hub Centre sur le schéma, puis sélectionnez Ajouter une sortie.",
             "Choisissez Dépôt Paris et Kit Atlas, puis Créer le flux. Seules les associations autorisées sont proposées.",
             "Resélectionnez Hub Centre pour retrouver les flux entrants et sortants dans son volet."], "Ouvrir le schéma"),
        new("transport", "Moyens et liaisons de transport", Symbol.Send, "Déclarez les moyens avant de les affecter à une liaison.", "camion train délai capacité coût flotte distancier",
            ["Dans Transport, créez un moyen du type voulu avec son délai par défaut.",
             "Ouvrez une liaison et affectez un moyen existant. Vous pouvez ajuster le délai de cette affectation.",
             "Sélectionnez le moyen sur le schéma pour consulter ses paramètres sur cette liaison."], "Ouvrir Transport"),
        new("purchasing", "Déclarer une livraison fournisseur", Symbol.Shop, "La livraison relie un fournisseur, un entrepôt et un article stocké.", "achats métal nord ajouter un fournisseur prix délai livraison",
            ["Déclarez Métal Nord et vérifiez que Kit Atlas est stocké à Hub Centre.",
             "Dans Achats, ouvrez Livraisons fournisseurs, puis Déclarer une livraison fournisseur.",
             "Choisissez Métal Nord, Hub Centre puis Kit Atlas. Ouvrez la ligne créée pour régler le délai et les paramètres d’achat."], "Ouvrir Achats"),
        new("objectives", "Objectifs, budget et trésorerie", Symbol.Setting, "Renseignez les critères et les limites financières utiles à l’instance.", "budget période trésorerie coût critères objectifs",
            ["Dans Objectifs et analyses, ouvrez la politique d’objectifs pour choisir les critères.",
             "Ouvrez Budget ou Trésorerie et saisissez les valeurs requises par période.",
             "En cas d’erreur, sélectionnez le diagnostic pour rejoindre la cellule concernée."], "Ouvrir les objectifs"),
        new("checks", "Comprendre un diagnostic", Symbol.Accept, "Vérifiez l’instance avant de l’enregistrer.", "cohérence anomalie erreur avertissement enregistrer sauvegarde",
            ["Sélectionnez Vérifier. Une erreur bloquante empêche l’enregistrement. Une remarque signale une donnée à examiner.",
             "Dans le diagnostic, sélectionnez Aller au champ pour ouvrir la donnée concernée lorsque la destination est disponible.",
             "Après correction, relancez Vérifier, enregistrez le XML, puis rouvrez-le depuis Instance importée."], "Vérifier cette instance"),
        new("xml", "Modifier et vérifier le XML", Symbol.Document, "L’éditeur XML reflète l’instance de travail.", "rouge diagnostic ligne appliquer xml",
            ["Ouvrez Éditeur XML puis activez la modification de l’instance.",
             "Cliquez sur un diagnostic pour rejoindre la ligne concernée. Les erreurs se mettent à jour pendant la saisie.",
             "Sélectionnez Vérifier et appliquer pour reporter le XML cohérent dans les fiches."]),
        new("math", "Lire la formulation et le code OPL", Symbol.Calculator, "Les vues sont générées à partir de l’instance active.", "latex contraintes mathématique opl mod dat",
            ["Consultez les ensembles et les paramètres, puis choisissez une famille dans Contraintes.",
             "Ouvrez le détail d’une équation ou copiez le LaTeX de la famille.",
             "Utilisez le modèle OPL .mod avec les données .dat de la même instance."])
    ];

    private ImportedEditor? VisibleWorkbook =>
        DraftView.Visibility == Visibility.Visible ? DraftView :
        CopyEditor.Visibility == Visibility.Visible ? CopyEditor :
        HelpDemoView.Visibility == Visibility.Visible ? HelpDemoView : null;

    private void OnHelpKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenContextHelp(VisibleWorkbook?.HelpTopic ??
            (Navigation.SelectedItem as NavigationViewItem)?.Tag as string ?? "start");
    }

    private void UpdateHelpNavigation(string? page)
    {
        HelpCenter.Visibility = page == "help" ? Visibility.Visible : Visibility.Collapsed;
        HelpDemoView.Visibility = page == "demo" ? Visibility.Visible : Visibility.Collapsed;
        if (page == "help")
        {
            CloseHelpPane();
            DrawHelpResults();
        }
        else if (HelpPane.Visibility == Visibility.Visible)
            OpenContextHelp(VisibleWorkbook?.HelpTopic ?? page ?? "start", moveFocus: false);
    }

    private string? paneGuideKey;
    private string? articleGuideKey;

    private void OpenContextHelp(string key, bool moveFocus = true)
    {
        var guide = Guides.FirstOrDefault(topic => topic.Key == key) ?? Guides[0];
        if (HelpCenter.Visibility == Visibility.Visible)
        {
            ShowHelpArticle(guide);
            return;
        }
        paneGuideKey = guide.Key;
        PositionHelpPane(new Windows.Foundation.Size(Workspace.ActualWidth, Workspace.ActualHeight));
        HelpPane.Visibility = Visibility.Visible;
        HelpPaneContent.Content = BuildGuide(guide, onPane: true);
        if (moveFocus)
            HelpClose.Focus(FocusState.Programmatic);
    }

    private void OnHelpLayout(object sender, SizeChangedEventArgs args)
    {
        if (HelpPane.Visibility == Visibility.Visible)
            PositionHelpPane(args.NewSize);
    }

    private void PositionHelpPane(Windows.Foundation.Size size)
    {
        var docked = size.Width >= 1120;
        HelpRail.Width = new GridLength(docked ? 355 : 0);
        HelpShelf.Height = new GridLength(docked ? 0 : Math.Min(280, size.Height * 0.36));
        Grid.SetColumn(HelpPane, docked ? 1 : 0);
        Grid.SetRow(HelpPane, docked ? 0 : 1);
        HelpPane.BorderThickness = docked ? new Thickness(1, 0, 0, 0) : new Thickness(0, 1, 0, 0);
    }

    private void CloseHelpPane()
    {
        HelpPane.Visibility = Visibility.Collapsed;
        HelpRail.Width = HelpShelf.Height = new GridLength(0);
    }

    private void HideHelpPane(object sender, RoutedEventArgs args) => CloseHelpPane();
    private void OpenHelpCenter(object sender, RoutedEventArgs args) => Navigation.SelectedItem = HelpItem;
    private void SearchHelp(object sender, TextChangedEventArgs args)
    {
        if (HelpArticle is not null)
            HelpArticle.Content = null;
        DrawHelpResults();
    }

    private int helpColumns;

    private void OnHelpCenterSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (HelpCenter.Visibility == Visibility.Visible && helpColumns != (args.NewSize.Width >= 690 ? 2 : 1))
            DrawHelpResults();
    }

    private static string HelpSearchText(string key) =>
        string.Join(" ", FrenchGuides.Concat(EnglishGuides).Concat(Guides).Where(guide => guide.Key == key)
            .Select(guide => $"{guide.Title} {guide.Tags} {guide.Intro} {string.Join(" ", guide.Steps)}"));

    private void DrawHelpResults()
    {
        if (HelpResults is null || HelpSearch is null)
            return;
        HelpResults.Children.Clear();
        HelpResults.RowDefinitions.Clear();
        HelpResults.ColumnDefinitions.Clear();
        helpColumns = HelpCenter.ActualWidth >= 690 ? 2 : 1;
        for (var index = 0; index < helpColumns; index++)
            HelpResults.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var query = HelpSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var guide in Guides.Where(guide => query.All(word =>
            System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                HelpSearchText(guide.Key), word,
                System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0)))
        {
            var card = new Button
            {
                Content = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new SymbolIcon(guide.Icon) { HorizontalAlignment = HorizontalAlignment.Left },
                        new TextBlock { Text = guide.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = guide.Intro, TextWrapping = TextWrapping.Wrap }
                    }
                },
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14), MinHeight = 100
            };
            AutomationProperties.SetName(card, guide.Title);
            card.Click += (_, _) => ShowHelpArticle(guide);
            var position = HelpResults.Children.Count;
            if (position % helpColumns == 0)
                HelpResults.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(card, position / helpColumns);
            Grid.SetColumn(card, position % helpColumns);
            HelpResults.Children.Add(card);
        }
        if (HelpResults.Children.Count == 0)
            HelpResults.Children.Add(new TextBlock { Text = T("Aucun résultat. Essayez un nom de fiche ou une action.", "No results. Try a page name or task."), TextWrapping = TextWrapping.Wrap });
    }

    private void ShowIssueHelp(ImportedEditor editor, ImportedEditor.WorkbookIssue issue)
    {
        OpenContextHelp("checks");
        var layout = new StackPanel { Spacing = 12 };
        layout.Children.Add(new InfoBar
        {
            IsOpen = true, IsClosable = false, Title = issue.Title, Message = issue.Description,
            Severity = issue.Message.IsBlocking ? InfoBarSeverity.Error : InfoBarSeverity.Warning
        });
        if (issue.Action.Length > 0)
        {
            var correction = new Button { Content = issue.Action };
            correction.Click += (_, _) => { CloseHelpPane(); editor.OpenWorkbookIssue(issue); };
            layout.Children.Add(correction);
        }
        layout.Children.Add(BuildGuide(Guides.Single(guide => guide.Key == "checks"), onPane: true));
        HelpPaneContent.Content = layout;
    }

    private void ShowHelpArticle(Guide guide)
    {
        articleGuideKey = guide.Key;
        HelpArticle.Content = BuildGuide(guide, onPane: false);
        HelpArticle.StartBringIntoView();
    }

    private FrameworkElement BuildGuide(Guide guide, bool onPane)
    {
        var panel = new StackPanel { Spacing = 10 };
        var intro = new StackPanel
        {
            Spacing = 7,
            Children =
            {
                new SymbolIcon(guide.Icon) { HorizontalAlignment = HorizontalAlignment.Left },
                new TextBlock { Text = guide.Title, FontSize = 21, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = guide.Intro, TextWrapping = TextWrapping.Wrap }
            }
        };
        panel.Children.Add(new Border
        {
            Padding = new Thickness(14), CornerRadius = new CornerRadius(8),
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
            Child = intro
        });
        foreach (var (step, index) in guide.Steps.Select((step, index) => (step, index + 1)))
            panel.Children.Add(new TextBlock { Text = $"{index}.  {step}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5, 2, 5, 2) });
        if (guide.Action is not null && VisibleWorkbook is { } editor)
            AddAction(guide.Action, () => { CloseHelpPane(); editor.OpenHelpDestination(guide.Key, demo: ReferenceEquals(editor, HelpDemoView)); });
        if (guide.Key == "start")
        {
            AddAction(T("Ouvrir la démonstration Kit Atlas", "Open the Kit Atlas demo"), OpenHelpDemo);
            AddAction(T("Ouvrir mon brouillon", "Open my draft"), () => Navigation.SelectedItem = DraftItem);
        }
        if (ReferenceEquals(VisibleWorkbook, HelpDemoView))
        {
            foreach (var key in new[] { "sites", "production", "network", "distribution", "purchasing", "checks" })
            {
                var next = Guides.Single(topic => topic.Key == key);
                if (key != guide.Key)
                    AddAction(next.Title, () => { HelpDemoView.OpenHelpDestination(key, demo: true); OpenContextHelp(key); });
            }
        }
        if (onPane)
            AddAction(T("Rechercher dans toute l’aide", "Search all help"), () => Navigation.SelectedItem = HelpItem);
        return panel;

        void AddAction(string label, Action action)
        {
            var button = new Button { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } };
            button.Click += (_, _) => action();
            panel.Children.Add(button);
        }
    }

    private bool demoLoaded;

    private void ShowHelpDemoPage()
    {
        Navigation.SelectedItem = null;
        ShowPage("demo");
    }

    private void OpenHelpDemo()
    {
        try
        {
            if (!demoLoaded)
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Help", "Kit Atlas.xml");
                HelpDemoView.LoadHelpExample(GuidedInstanceDocument.Load(path).CreateEditableCopy());
                demoLoaded = true;
            }
            ShowHelpDemoPage();
            HelpDemoView.OpenHelpDestination("network", demo: true);
            OpenContextHelp("start");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            var message = new TextBlock { Text = $"Démonstration indisponible. {error.Message}", TextWrapping = TextWrapping.Wrap };
            if (HelpPane.Visibility == Visibility.Visible)
                HelpPaneContent.Content = message;
            else
                HelpArticle.Content = message;
        }
    }
}

