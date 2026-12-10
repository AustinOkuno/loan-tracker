namespace LoanTracker.Ingestion.Validation;

using System.Globalization;

/// <summary>Allocation-free parsing of the raw text values lenders send.</summary>
internal static class ValueParsers
{
    private const NumberStyles AmountStyles =
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands | NumberStyles.AllowExponent;

    /// <summary>
    /// Parses a money amount: optional leading '-', optional '$', digits with optional ',' thousands
    /// separators and '.' decimals (e.g. <c>"$1,234.50"</c>, <c>"-$12"</c>, <c>"310000.00"</c>).
    /// </summary>
    public static bool TryParseAmount(ReadOnlySpan<char> text, out decimal amount)
    {
        amount = 0;
        var span = text.Trim();
        var negative = false;
        if (span.StartsWith('-'))
        {
            negative = true;
            span = span[1..];
        }

        if (span.StartsWith('$'))
        {
            span = span[1..];
        }

        if (!negative && span.StartsWith('-'))
        {
            negative = true;
            span = span[1..];
        }

        // Digits must follow immediately: rejects "$ 5", "--5", "$-$5" and other oddities.
        if (span.IsEmpty || (!char.IsAsciiDigit(span[0]) && span[0] != '.'))
        {
            return false;
        }

        if (!decimal.TryParse(span, AmountStyles, CultureInfo.InvariantCulture, out amount))
        {
            return false;
        }

        if (negative)
        {
            amount = -amount;
        }

        return true;
    }

    /// <summary>Tries each lender date format in order (invariant culture, exact match).</summary>
    public static bool TryParseDate(string text, string[] formats, out DateOnly date) =>
        DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary><c>12345</c> or <c>12345-6789</c>, ASCII digits only.</summary>
    public static bool IsValidZip(ReadOnlySpan<char> zip) =>
        zip.Length switch
        {
            5 => IsAsciiDigits(zip),
            10 => zip[5] == '-' && IsAsciiDigits(zip[..5]) && IsAsciiDigits(zip[6..]),
            _ => false,
        };

    private static bool IsAsciiDigits(ReadOnlySpan<char> span) => !span.ContainsAnyExceptInRange('0', '9');
}
