using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace LotSizing.Desktop;

internal sealed class MathematicalFormulaView : Panel
{
    private static readonly FontFamily MathFont = new("ms-appx:///Assets/Fonts/STIXTwoMath-Regular.otf#STIX Two Math");

    private sealed record Term(string Body, string? Lower = null, string? Upper = null);

    internal MathematicalFormulaView(XElement formula)
    {
        var terms = Read(formula);
        AutomationProperties.SetName(this, string.Join(" ", terms.Select(term =>
            term.Body + (term.Lower is null ? "" : $"_({term.Lower})") + (term.Upper is null ? "" : $"^({term.Upper})"))));
        foreach (var term in terms.Where(term => !string.IsNullOrWhiteSpace(term.Body)))
        {
            var isSum = term.Body == "∑";
            var symbol = Glyph(term.Body, isSum ? 29 : 23);
            var atom = new Grid { Height = 50, Margin = new Thickness(0, 0, IsOperator(term.Body) ? 8 : 3, 0) };
            atom.Children.Add(symbol);
            if (isSum)
            {
                if (term.Lower is not null)
                {
                    atom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(31) });
                    atom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(19) });
                    var limit = Glyph(term.Lower, 12);
                    Grid.SetRow(limit, 1);
                    atom.Children.Add(limit);
                }
            }
            else if (term.Lower is not null || term.Upper is not null)
            {
                atom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                atom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                atom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
                atom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
                atom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
                Grid.SetRowSpan(symbol, 3);
                AddScript(term.Upper, 0);
                AddScript(term.Lower, 2);
            }
            Children.Add(atom);

            void AddScript(string? script, int row)
            {
                if (script is null)
                    return;
                var text = Glyph(script, 13);
                Grid.SetRow(text, row);
                Grid.SetColumn(text, 1);
                atom.Children.Add(text);
            }
        }
    }

    private static bool IsOperator(string value) => value is "+" or "−" or "=" or "≤" or "≥" or "⇒";

    private static TextBlock Glyph(string value, double size, VerticalAlignment alignment = VerticalAlignment.Center) =>
        new()
        {
            Text = value, FontSize = size, FontFamily = MathFont,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = alignment,
            LineHeight = Math.Ceiling(size * 1.15), LineStackingStrategy = LineStackingStrategy.BlockLineHeight
        };

    private static List<Term> Read(XElement formula)
    {
        var terms = new List<Term>();
        ReadNodes(formula.Nodes());
        return terms;

        void ReadNodes(IEnumerable<XNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node is XText literal)
                {
                    foreach (Match match in Regex.Matches(literal.Value, @"\(\d+\.\d+\)|[\p{L}\p{M}\d]+|[^\s]"))
                        terms.Add(new Term(match.Value));
                    continue;
                }
                if (node is not XElement element)
                    continue;
                var parts = element.Elements().ToArray();
                var kind = element.Name.LocalName;
                if ((kind is "sub" or "sup") && terms.Count > 0)
                    terms[^1] = kind == "sub" ? terms[^1] with { Lower = element.Value } : terms[^1] with { Upper = element.Value };
                else if (kind is "msub" or "msubsup" or "munder" && parts.Length >= 2)
                    terms.Add(new Term(parts[0].Value, parts[1].Value, parts.Length == 3 ? parts[2].Value : null));
                else
                    ReadNodes(element.Nodes());
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return ArrangeTerms(availableSize.Width, false);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        ArrangeTerms(finalSize.Width, true);
        return finalSize;
    }

    private Size ArrangeTerms(double width, bool arrange)
    {
        const double line = 50;
        double x = 0, y = 0, widest = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > width)
            {
                y += line;
                x = 0;
            }
            if (arrange)
                child.Arrange(new Rect(x, y, size.Width, line));
            x += size.Width;
            widest = Math.Max(widest, x);
        }
        return new Size(widest, y + line);
    }
}

