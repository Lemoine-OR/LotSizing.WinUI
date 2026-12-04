using System.Globalization;

namespace LotSizing.Validation;

/// <summary>Character rules for numeric fields and invariant parsing of their values.</summary>
public static class NumericEntry
{
    public static bool IsEditable(string text, bool decimalAllowed, bool signed = false, bool scientific = false)
    {
        var position = signed && text.StartsWith('-') ? 1 : 0;
        var hasDigit = false;
        var hasSeparator = false;
        for (; position < text.Length; position++)
        {
            var character = text[position];
            if (char.IsAsciiDigit(character))
            {
                hasDigit = true;
                continue;
            }
            if (decimalAllowed && !hasSeparator && character is '.' or ',')
            {
                hasSeparator = true;
                continue;
            }
            if (decimalAllowed && scientific && hasDigit && character is 'e' or 'E')
            {
                var exponent = text.AsSpan(position + 1);
                if (!exponent.IsEmpty && exponent[0] is '+' or '-')
                    exponent = exponent[1..];
                foreach (var digit in exponent)
                    if (!char.IsAsciiDigit(digit))
                        return false;
                return true;
            }
            return false;
        }
        return true;
    }

    public static bool TryNonNegativeDouble(string text, out double value)
    {
        var candidate = text.Trim();
        value = default;
        return IsEditable(candidate, decimalAllowed: true, scientific: true) &&
            double.TryParse(candidate.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value);
    }

    public static bool TryNonNegativeDecimal(string text, out decimal value)
    {
        value = default;
        return IsEditable(text, decimalAllowed: true) &&
            decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
}
