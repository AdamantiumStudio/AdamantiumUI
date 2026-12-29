using System;
using System.Globalization;
using System.Numerics;

namespace Adamantium.UI.Controls;

/// <summary>A decimal number held exactly however many digits it has - a position far out to the nanometer, past what a
/// double or a decimal holds: <see cref="units"/> over ten to the <see cref="scale"/>, with no trailing
/// zeros.</summary>
internal readonly struct ExactDecimal : IComparable<ExactDecimal>, IEquatable<ExactDecimal>
{
    private readonly BigInteger units;
    private readonly int scale;

    private ExactDecimal(BigInteger units, int scale)
    {
        while (scale > 0 && !units.IsZero && units % 10 == 0)
        {
            units /= 10;
            scale--;
        }

        this.units = units;
        this.scale = units.IsZero ? 0 : scale;
    }

    public static ExactDecimal Zero => default;

    public bool IsNegative => units.Sign < 0;

    /// <summary>The double's shortest round-trip digits, exactly: 0.1 is 0.1, not the binary fraction beneath
    /// it.</summary>
    public static ExactDecimal FromDouble(double value) =>
        TryParse(value.ToString("R", CultureInfo.InvariantCulture), NumberFormatInfo.InvariantInfo, out var exact)
            ? exact
            : Zero;

    public double ToDouble() => double.Parse(ToString(NumberFormatInfo.InvariantInfo), CultureInfo.InvariantCulture);

    /// <summary>Reads a number written with <paramref name="numbers"/>' sign and decimal separator, its group
    /// separators skipped before the separator, an exponent allowed.</summary>
    public static bool TryParse(string text, NumberFormatInfo numbers, out ExactDecimal value)
    {
        value = Zero;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.AsSpan().Trim();
        var negative = false;
        if (span.StartsWith(numbers.NegativeSign, StringComparison.Ordinal))
        {
            negative = true;
            span = span[numbers.NegativeSign.Length..];
        }
        else if (span.StartsWith(numbers.PositiveSign, StringComparison.Ordinal))
        {
            span = span[numbers.PositiveSign.Length..];
        }

        var digits = BigInteger.Zero;
        var digitCount = 0;
        var places = 0;
        var afterPoint = false;
        var separator = numbers.NumberDecimalSeparator;
        var group = numbers.NumberGroupSeparator;
        while (!span.IsEmpty)
        {
            var c = span[0];
            if (c is >= '0' and <= '9')
            {
                digits = digits * 10 + (c - '0');
                digitCount++;
                places += afterPoint ? 1 : 0;
                span = span[1..];
            }
            else if (!afterPoint && span.StartsWith(separator, StringComparison.Ordinal))
            {
                afterPoint = true;
                span = span[separator.Length..];
            }
            else if (!afterPoint && group.Length > 0 && digitCount > 0
                && span.StartsWith(group, StringComparison.Ordinal))
            {
                span = span[group.Length..];
            }
            else
            {
                break;
            }
        }

        if (digitCount == 0)
        {
            return false;
        }

        var exponent = 0;
        if (!span.IsEmpty && span[0] is 'e' or 'E')
        {
            if (!int.TryParse(span[1..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent) ||
                Math.Abs(exponent) > 1000)
            {
                return false;
            }

            span = ReadOnlySpan<char>.Empty;
        }

        if (!span.IsEmpty)
        {
            return false;
        }

        var shift = places - exponent;
        var magnitude = shift >= 0
            ? new ExactDecimal(digits, shift) : new ExactDecimal(digits * BigInteger.Pow(10, -shift), 0);
        value = negative ? magnitude.Negate() : magnitude;
        return true;
    }

    public ExactDecimal Negate() => new(-units, scale);

    public static ExactDecimal operator +(ExactDecimal left, ExactDecimal right)
    {
        var common = Math.Max(left.scale, right.scale);
        return new ExactDecimal(left.At(common) + right.At(common), common);
    }

    public static ExactDecimal operator -(ExactDecimal left, ExactDecimal right) => left + right.Negate();

    /// <summary>The nearest whole number of <paramref name="step"/>s from zero, halves away from it; itself for a step
    /// of zero or less.</summary>
    public ExactDecimal RoundToMultipleOf(ExactDecimal step)
    {
        if (step.units.Sign <= 0)
        {
            return this;
        }

        var common = Math.Max(scale, step.scale);
        var value = At(common);
        var size = step.At(common);
        var count = BigInteger.DivRem(BigInteger.Abs(value), size, out var left);
        if (left * 2 >= size)
        {
            count++;
        }

        return new ExactDecimal(count * size * value.Sign, common);
    }

    // The units at a finer or the same scale.
    private BigInteger At(int finer) => units * BigInteger.Pow(10, finer - scale);

    public int CompareTo(ExactDecimal other)
    {
        var common = Math.Max(scale, other.scale);
        return At(common).CompareTo(other.At(common));
    }

    public bool Equals(ExactDecimal other) => units == other.units && scale == other.scale;

    public override bool Equals(object obj) => obj is ExactDecimal other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(units, scale);

    public static bool operator <(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) < 0;

    public static bool operator >(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) > 0;

    /// <summary>Every digit, with <paramref name="numbers"/>' sign and decimal separator and no grouping.</summary>
    public string ToString(NumberFormatInfo numbers)
    {
        var digits = BigInteger.Abs(units).ToString(CultureInfo.InvariantCulture);
        if (scale > 0)
        {
            digits = digits.PadLeft(scale + 1, '0');
            digits = digits[..^scale] + numbers.NumberDecimalSeparator + digits[^scale..];
        }

        return units.Sign < 0 ? numbers.NegativeSign + digits : digits;
    }

    public override string ToString() => ToString(NumberFormatInfo.InvariantInfo);
}
