using System.Xml.Linq;
using System.Xml;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;

namespace LotSizing.Desktop;

internal static class MathematicalPageView
{
    internal static StackPanel Render(string markup)
    {
        var document = XElement.Parse("<page>" + markup + "</page>", LoadOptions.PreserveWhitespace);
        var page = new StackPanel { Spacing = 12, Padding = new Thickness(4, 8, 18, 18) };
        AddBlocks(page, document);
        return page;
    }

    private static void AddBlocks(StackPanel host, XElement parent)
    {
        foreach (var node in parent.Elements())
        {
            switch (node.Name.LocalName)
            {
                case "article":
                    var section = new StackPanel { Spacing = 8, Padding = new Thickness(16, 12, 16, 12) };
                    AddBlocks(section, node);
                    host.Children.Add(new Border
                    {
                        Child = section, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                        Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                        BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"]
                    });
                    break;
                case "div":
                case "dl":
                case "ul":
                    AddBlocks(host, node);
                    break;
                case "details":
                    var code = node.Element("code");
                    if (code is not null)
                        host.Children.Add(new Expander
                        {
                            Header = node.Element("summary")?.Value, Content = Text(code),
                            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
                        });
                    break;
                default:
                    if (node.Name.LocalName == "math" || (string?)node.Attribute("class") == "business-formula")
                        host.Children.Add(Formula(node));
                    else
                        host.Children.Add(Text(node));
                    break;
            }
        }
    }

    private static FrameworkElement Formula(XElement node)
    {
        if ((string?)node.Attribute("data-latex") is not { Length: > 0 } latex)
            return new MathematicalFormulaView(node);

        var number = Regex.Match(node.Value, @"\((\d+\.\d+)\)$").Groups[1].Value;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(latex + "\n" + number))).ToLowerInvariant();
        var filename = key + ".svg";
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Formulas", filename);
        if (!File.Exists(path))
            return new MathematicalFormulaView(node);

        double width;
        double height;
        try
        {
            using var svg = XmlReader.Create(path);
            svg.MoveToContent();
            if (!double.TryParse(svg.GetAttribute("width"), NumberStyles.None, CultureInfo.InvariantCulture, out width)
                || !double.TryParse(svg.GetAttribute("height"), NumberStyles.None, CultureInfo.InvariantCulture, out height)
                || width is <= 0 or > 4096 || height is <= 0 or > 1024)
                return new MathematicalFormulaView(node);
        }
        catch (Exception error) when (error is IOException or XmlException or UnauthorizedAccessException)
        {
            return new MathematicalFormulaView(node);
        }

        var image = new Image
        {
            Source = new SvgImageSource(new Uri($"ms-appx:///Assets/Formulas/{filename}"))
            {
                RasterizePixelWidth = width * 2,
                RasterizePixelHeight = height * 2
            },
            Width = width,
            Height = height,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(image, latex);
        var surface = new ScrollViewer
        {
            Padding = new Thickness(12, 8, 12, 8),
            HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = image
        };
        image.ImageFailed += (_, _) => surface.Content = new MathematicalFormulaView(node);
        return new Border { Background = new SolidColorBrush(ColorHelper.FromArgb(255, 247, 249, 253)),
            CornerRadius = new CornerRadius(6), Child = surface };
    }

    private static TextBlock Text(XElement node)
    {
        var kind = node.Name.LocalName;
        bool math = kind == "math" || (string?)node.Attribute("class") == "business-formula";
        var text = new TextBlock
        {
            IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap,
            FontSize = kind == "h2" ? 22 : kind is "h3" or "h4" || math ? 18 : 14,
            FontWeight = kind is "h2" or "h3" or "h4" or "dt" or "strong" ? FontWeights.SemiBold : FontWeights.Normal,
            FontFamily = new FontFamily(math || kind == "dt" ? "Cambria Math" : kind is "pre" or "code" ? "Consolas" : "Segoe UI"),
            Margin = kind == "dd" ? new Thickness(12, 0, 0, 2) : new Thickness(0)
        };
        if (kind == "li")
            text.Inlines.Add(new Run { Text = "• " });
        Append(text, node.Nodes(), preserveLines: kind is "pre" or "code");
        return text;
    }

    private static void Append(TextBlock text, IEnumerable<XNode> nodes, FontVariants variant = FontVariants.Normal, bool preserveLines = false)
    {
        foreach (var node in nodes)
        {
            if (node is XText literal)
            {
                if (!preserveLines && string.IsNullOrWhiteSpace(literal.Value) && literal.Value.Contains('\n'))
                    continue;
                var run = new Run { Text = literal.Value };
                if (variant != FontVariants.Normal)
                    Typography.SetVariants(run, variant);
                text.Inlines.Add(run);
                continue;
            }

            if (node is not XElement element)
                continue;
            switch (element.Name.LocalName)
            {
                case "sub":
                    Append(text, element.Nodes(), FontVariants.Subscript);
                    break;
                case "sup":
                    Append(text, element.Nodes(), FontVariants.Superscript);
                    break;
                case "msub":
                case "msubsup":
                case "munder":
                    var parts = element.Elements().ToArray();
                    Append(text, parts[0].Nodes(), variant);
                    Append(text, parts[1].Nodes(), FontVariants.Subscript);
                    if (parts.Length > 2)
                        Append(text, parts[2].Nodes(), FontVariants.Superscript);
                    break;
                case "mo":
                    Append(text, [new XText(" " + element.Value + " ")], variant);
                    break;
                case "mspace":
                    Append(text, [new XText(" ")], variant);
                    break;
                case "span":
                    var run = new Run { Text = element.Value };
                    var color = (string?)element.Attribute("class") switch
                    {
                        "comment" => Colors.SeaGreen,
                        "keyword" => Colors.RoyalBlue,
                        "number" => Colors.MediumVioletRed,
                        "line" => Colors.SlateGray,
                        _ => (Windows.UI.Color?)null
                    };
                    if (color is { } foreground)
                        run.Foreground = new SolidColorBrush(foreground);
                    text.Inlines.Add(run);
                    break;
                default:
                    Append(text, element.Nodes(), variant, preserveLines);
                    break;
            }
        }
    }
}

