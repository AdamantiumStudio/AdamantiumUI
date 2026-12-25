using System;
using System.Globalization;
using System.Linq;

namespace Adamantium.UI.Controls;

/// <summary>A number in the text a format wrote it in: "35 %" of "P0" is 0.35, "7 kg" of "{0} kg" is 7.</summary>
internal static class NumberInFormat
{
    private const double Sample = 1_000_000;

    /// <summary>The number as the format writes it: a plain numeric format, or a composite one.</summary>
    public static string Write(double value, string format, CultureInfo culture) => format.Contains('{')
        ? string.Format(culture, format, value)
        : value.ToString(format, culture);

    /// <summary>Reads the number back; the words of the format may be typed over or left out.</summary>
    public static bool TryRead(string text, string format, NumberStyles styles, CultureInfo culture, out double value)
    {
        if (string.IsNullOrEmpty(format))
        {
            return double.TryParse(text, styles, culture, out value);
        }

        // A number written twice leaves no telling which of the two was edited.
        value = 0;
        if (format.Replace("{{", "  ").Count(letter => letter == '{') > 1)
        {
            return false;
        }

        var (before, after) = WordsOf(format, culture);
        if (!TryReadNumber(text, before, after, styles, culture, out value))
        {
            return false;
        }

        // What the format multiplies a number by - a hundred for a percent - shows on a number written by it.
        var written = Write(Sample, format, culture);
        if (TryReadNumber(written, before, after, styles, culture, out var shown) && shown != 0 && shown != Sample)
        {
            value = shown > Sample ? value / (shown / Sample) : value * (Sample / shown);
        }

        return true;
    }

    private static bool TryReadNumber(string text, string before, string after, NumberStyles styles, CultureInfo culture,
        out double value)
    {
        var bare = text.Trim();
        if (before.Length > 0 && bare.StartsWith(before, StringComparison.CurrentCultureIgnoreCase))
        {
            bare = bare[before.Length..];
        }

        if (after.Length > 0 && bare.EndsWith(after, StringComparison.CurrentCultureIgnoreCase))
        {
            bare = bare[..^after.Length];
        }

        return double.TryParse(bare, styles, culture, out value) ||
               double.TryParse(WithoutWords(bare, culture), styles, culture, out value);
    }

    private static (string Before, string After) WordsOf(string format, CultureInfo culture)
    {
        var open = format.Replace("{{", "  ").IndexOf('{');
        if (open < 0)
        {
            return (string.Empty, string.Empty);
        }

        var close = format.IndexOf('}', open);
        return (string.Format(culture, format[..open]).TrimStart(), string.Format(culture, format[(close + 1)..]).TrimEnd());
    }

    private static string WithoutWords(string text, CultureInfo culture)
    {
        var numbers = culture.NumberFormat;
        var first = text.TakeWhile(letter => !char.IsDigit(letter) && !numbers.NumberDecimalSeparator.Contains(letter)).Count();
        var last = text.Length - text.Reverse().TakeWhile(letter => !char.IsDigit(letter)).Count();
        if (first >= last)
        {
            return string.Empty;
        }

        // The sign may stand apart from the digits, before a word or a percent sign.
        var sign = text[..first].Contains(numbers.NegativeSign) ? numbers.NegativeSign : string.Empty;
        return sign + text[first..last];
    }
}
