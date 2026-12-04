using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LotSizing.Validation;

namespace LotSizing.CrossPlatform;

internal sealed partial class InstanceWindow : Window
{
    private readonly TextBlock instanceName = new() { Foreground = Brushes.White };
    private readonly ComboBox demands = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox periods = new() { Width = 120 };
    private readonly TextBox quantity = new() { Width = 155 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel diagnostics = new() { Spacing = 6 };
    private readonly Button apply = new() { Content = "Appliquer la quantité" };
    private readonly Button validate = new() { Content = "Vérifier" };
    private readonly Button save = new() { Content = "Enregistrer une copie" };
    private GuidedInstanceDocument? document;
    private string? sourcePath;
    private string? validatedSnapshot;
    private bool changed;

    public InstanceWindow()
    {
        Title = "LotSizing • Bureau";
        Width = 1020;
        Height = 680;
        MinWidth = 540;
        MinHeight = 430;
        var open = new Button { Content = "Ouvrir une instance XML" };
        open.Click += async (_, _) => await Open();
        validate.Click += (_, _) => Validate();
        save.Click += async (_, _) => await Save();
        apply.Click += (_, _) => ApplyQuantity();
        demands.SelectionChanged += (_, _) =>
        {
            periods.ItemsSource = demands.SelectedItem is Demand demand ? Enumerable.Range(1, demand.Cells.Length).ToArray() : [];
            periods.SelectedIndex = periods.ItemCount > 0 ? 0 : -1;
            SelectPeriod();
        };
        periods.SelectionChanged += (_, _) => SelectPeriod();
        quantity.TextChanged += (_, _) => UpdateCommands();
        AutomationProperties.SetName(demands, "Dépôt et article");
        AutomationProperties.SetName(periods, "Période");
        AutomationProperties.SetName(quantity, "Quantité demandée");

        var header = new Border
        {
            Padding = new Thickness(22), CornerRadius = new CornerRadius(14),
            Background = new LinearGradientBrush
            {
                GradientStops = [new(Color.Parse("#172D5D"), 0), new(Color.Parse("#0C5D5B"), 1)]
            },
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { new TextBlock { Text = "LotSizing", FontSize = 28, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }, instanceName }
            }
        };
        var editor = new Border
        {
            Padding = new Thickness(16), CornerRadius = new CornerRadius(12),
            BorderBrush = Brush.Parse("#708398"), BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "Demandes de distribution", FontSize = 20, FontWeight = FontWeight.SemiBold },
                    Field("Dépôt et article", demands),
                    new WrapPanel { Children = { Field("Période", periods), Field("Quantité demandée", quantity) } },
                    apply
                }
            }
        };
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 14,
                Children = { header, new WrapPanel { Children = { open, validate, save } }, editor, status, diagnostics }
            }
        };
        instanceName.Text = "Ouvrez une instance pour modifier ses demandes.";
        UpdateCommands();
    }

    private static StackPanel Field(string title, Control control) =>
        new() { Spacing = 4, Margin = new Thickness(0, 0, 12, 0), Children = { new TextBlock { Text = title }, control } };

    private async Task Open()
    {
        if (changed)
        {
            status.Text = "Enregistrez la copie avant d’ouvrir une autre instance.";
            return;
        }

        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Ouvrir une instance LotSizing",
                AllowMultiple = false, FileTypeFilter = [new("Instances XML") { Patterns = ["*.xml"] }]
            });
            if (files.Count == 0)
                return;
            if (files[0].TryGetLocalPath() is not { } path)
                throw new IOException("Sélectionnez un fichier XML local.");
            LoadInstance(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException or InvalidOperationException)
        {
            status.Text = error.Message;
        }
    }

    private void LoadInstance(string path)
    {
        var next = GuidedInstanceDocument.Load(path).CreateEditableCopy();
        var chain = next.Root.Element("supplyChain") ?? throw new InvalidDataException("La chaîne logistique est absente.");
        var items = Names(chain, "items", "item");
        var centres = Names(chain, "distributionCenters", "distributionCenter");
        var entries = chain.Element("demands")?.Elements("demand") ?? [];
        var rows = entries.Select(entry => new Demand(
            $"{Label(centres, (string?)entry.Attribute("distributionCenterId"))} · {Label(items, (string?)entry.Attribute("itemId"))}",
            entry.Elements("quantities").ToArray())).ToArray();
        document = next;
        sourcePath = path;
        validatedSnapshot = null;
        instanceName.Text = (string?)next.Root.Attribute("name") ?? Path.GetFileName(path);
        demands.ItemsSource = rows;
        demands.SelectedIndex = rows.Length > 0 ? 0 : -1;
        diagnostics.Children.Clear();
        status.Text = rows.Length == 0 ? "Cette instance ne contient aucune série de demande." : "Choisissez une demande et une période.";
        UpdateCommands();
    }

    private static Dictionary<string, string> Names(XElement chain, string collection, string element) =>
        (chain.Element(collection)?.Elements(element) ?? []).Where(row => row.Attribute("id") is not null)
        .GroupBy(row => row.Attribute("id")!.Value)
        .ToDictionary(group => group.Key, group => (string?)group.First().Attribute("name") ?? group.Key);

    private static string Label(Dictionary<string, string> names, string? id) =>
        id is null ? "Référence manquante" : names.GetValueOrDefault(id, id);

    private XElement? SelectedCell => demands.SelectedItem is Demand demand &&
        periods.SelectedIndex >= 0 && periods.SelectedIndex < demand.Cells.Length ? demand.Cells[periods.SelectedIndex] : null;

    private void SelectPeriod()
    {
        quantity.Text = SelectedCell?.Value ?? "";
        UpdateCommands();
    }

    private void ApplyQuantity()
    {
        if (SelectedCell is not { } cell)
            return;
        var input = quantity.Text?.Trim() ?? "";
        if (!double.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) &&
            !double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            !double.IsFinite(value) || value < 0)
        {
            status.Text = "Saisissez une quantité finie, positive ou nulle.";
            return;
        }
        cell.Value = XmlConvert.ToString(value);
        changed = true;
        validatedSnapshot = null;
        diagnostics.Children.Clear();
        status.Text = $"Quantité appliquée à la période {periods.SelectedIndex + 1}. Vérifiez la copie.";
        SelectPeriod();
    }

    private void Validate()
    {
        if (document is null)
            return;
        var snapshot = document.Snapshot();
        var result = InstanceXmlValidation.Validate(snapshot);
        diagnostics.Children.Clear();
        var errors = result.Messages.Count(message => message.IsBlocking);
        var valid = result.IsValid;
        validatedSnapshot = valid ? snapshot : null;
        status.Text = result.InputError ?? (valid ? $"Instance cohérente · {result.Messages.Count} remarque(s)." :
            $"{errors} erreur(s) bloquante(s). Corrigez la copie.");
        foreach (var message in result.Messages)
            diagnostics.Children.Add(new TextBlock
            {
                Text = $"{message.Code} · {message.Message}\n{message.Path}",
                TextWrapping = TextWrapping.Wrap
            });
        UpdateCommands();
    }

    private async Task Save()
    {
        if (validatedSnapshot is not { } snapshot || sourcePath is null)
            return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Dossier de la copie" });
            if (folders.Count == 0)
                return;
            if (folders[0].TryGetLocalPath() is not { } directory)
                throw new IOException("Sélectionnez un dossier local.");
            var saved = SaveCopy(directory);
            changed = false;
            status.Text = $"Copie enregistrée : {saved}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = error.Message;
        }
    }

    private string SaveCopy(string directory) =>
        GuidedInstanceDocument.SaveNewCopy(validatedSnapshot ?? throw new InvalidOperationException("Vérifiez la copie."),
            directory, sourcePath ?? throw new InvalidOperationException("Ouvrez une instance."));
    private void UpdateCommands()
    {
        var pending = SelectedCell is { } cell && quantity.Text != cell.Value;
        quantity.IsEnabled = SelectedCell is not null;
        apply.IsEnabled = pending;
        validate.IsEnabled = document is not null && !pending;
        save.IsEnabled = validatedSnapshot is not null && !pending;
    }

    private sealed record Demand(string Label, XElement[] Cells)
    {
        public override string ToString() => Label;
    }
}
