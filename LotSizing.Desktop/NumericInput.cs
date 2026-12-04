using System.Globalization;
using LotSizing.Validation;
using System.Xml;
using System.Xml.Schema;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace LotSizing.Desktop;

internal static class NumericInput
{
    internal enum NumberKind { None, Integer, Decimal }

    internal static NumberKind Kind(XmlSchemaDatatype? datatype) => datatype?.TypeCode switch
    {
        XmlTypeCode.Decimal or XmlTypeCode.Double or XmlTypeCode.Float => NumberKind.Decimal,
        XmlTypeCode.Integer or XmlTypeCode.NonPositiveInteger or XmlTypeCode.NegativeInteger or XmlTypeCode.Long
            or XmlTypeCode.Int or XmlTypeCode.Short or XmlTypeCode.Byte or XmlTypeCode.NonNegativeInteger
            or XmlTypeCode.UnsignedLong or XmlTypeCode.UnsignedInt or XmlTypeCode.UnsignedShort or XmlTypeCode.UnsignedByte
            or XmlTypeCode.PositiveInteger => NumberKind.Integer,
        _ => NumberKind.None
    };

    internal static void Filter(TextBox input, NumberKind kind, bool signed = false, bool scientific = false, bool allowInfinity = false)
    {
        input.InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Number) } };
        var original = input.Text;
        input.BeforeTextChanging += (_, args) =>
        {
            if (args.NewText == original || (allowInfinity && args.NewText is "∞" or "INF"))
                return;
            args.Cancel = !NumericEntry.IsEditable(args.NewText, kind == NumberKind.Decimal, signed, scientific);
        };
    }

    internal static TextBox IntegerBox(string header, int value)
    {
        var input = new TextBox { Header = header, Text = value.ToString(CultureInfo.InvariantCulture) };
        Filter(input, NumberKind.Integer);
        return input;
    }

    internal static bool TryXmlValue(string text, XmlSchemaDatatype datatype, bool signed, out string value)
    {
        value = text.Replace(',', '.');
        if (!signed && value.StartsWith('-'))
            return false;
        try
        {
            var parsed = datatype.ParseValue(value, new NameTable(), null);
            return parsed switch
            {
                double number => double.IsFinite(number),
                float number => float.IsFinite(number),
                _ => true
            };
        }
        catch (Exception error) when (error is XmlSchemaException or FormatException or OverflowException)
        {
            return false;
        }
    }
}
