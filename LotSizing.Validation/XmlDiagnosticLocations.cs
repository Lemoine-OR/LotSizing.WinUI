using System.Xml;
using System.Xml.Linq;

namespace LotSizing.Validation;

public readonly record struct XmlDiagnosticRange(int Start, int End, int Line);

/// <summary>Locates diagnostics in the original editor text, before migration or formatting.</summary>
public sealed class XmlDiagnosticLocations
{
    private readonly string text;
    private readonly List<int> lines = [0];
    private readonly XElement? root;

    public XmlDiagnosticLocations(string xml)
    {
        text = NormalizeLineEndings(xml);
        for (var offset = 0; offset < text.Length; offset++)
        {
            if (text[offset] == '\n')
                lines.Add(offset + 1);
        }

        try
        {
            using var input = new StringReader(text);
            using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace).Root;
        }
        catch (XmlException error)
        {
            if (Offset(error.LineNumber, error.LinePosition) is int start)
                SyntaxError = new(start, Math.Min(start + 1, text.Length), error.LineNumber);
        }
    }

    public XmlDiagnosticRange? SyntaxError { get; }

    public static string NormalizeLineEndings(string xml) => xml.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    public XmlDiagnosticRange? Find(string path)
    {
        var target = root is null ? null : GuidedDiagnosticTarget.Resolve(root, path);
        if (target is not IXmlLineInfo info || !info.HasLineInfo() ||
            Offset(info.LineNumber, info.LinePosition) is not int start)
            return null;

        if (target is XAttribute)
        {
            var end = ValueStart(start, '=');
            if (end < text.Length && text[end] is '"' or '\'')
            {
                var close = text.IndexOf(text[end], end + 1);
                if (close >= 0)
                    return new(end + 1, close, info.LineNumber);
            }
        }
        else if (target is XElement element && element.Name.LocalName == path.Split('.').Last().Split('[')[0] &&
                 !element.HasElements &&
                 element.FirstNode is XText value && value is not XCData &&
                 value is IXmlLineInfo valueInfo && valueInfo.HasLineInfo() &&
                 Offset(valueInfo.LineNumber, valueInfo.LinePosition) is int valueStart)
        {
            var end = text.IndexOf('<', valueStart);
            if (end >= valueStart)
                return new(valueStart, end, valueInfo.LineNumber);
        }
        return new(start, start, info.LineNumber);
    }

    private int ValueStart(int offset, char separator)
    {
        while (offset < text.Length && !char.IsWhiteSpace(text[offset]) && text[offset] != separator)
            offset++;
        while (offset < text.Length && char.IsWhiteSpace(text[offset]))
            offset++;
        if (offset >= text.Length || text[offset] != separator)
            return text.Length;
        do { offset++; } while (offset < text.Length && char.IsWhiteSpace(text[offset]));
        return offset;
    }

    private int? Offset(int line, int column)
    {
        if (line <= 0 || line > lines.Count || column <= 0)
            return null;
        return Math.Min(lines[line - 1] + column - 1, text.Length);
    }
}
