using System;
using System.Globalization;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls;

// The exact number: a decimal held as text, every digit held - a position far out to the nanometer.
public partial class NumericUpDown
{
    /// <summary>Whether the number is <see cref="ExactValue"/>, every digit held, rather than a double. Off by default.
    /// Exact, the box shows every digit and steps, snaps and clamps without rounding; <see cref="Value"/> follows as
    /// the nearest double, and <see cref="StringFormat"/> is not used.</summary>
    public static readonly AdamantiumProperty IsExactProperty = AdamantiumProperty.Register(nameof(IsExact),
        typeof(bool), typeof(NumericUpDown), new PropertyMetadata(false, OnIsExactChanged));

    /// <summary>The number while <see cref="IsExact"/>: a decimal in the invariant culture - "1000000000000.000000001"
    /// - or null for an empty box. Clamped into [Minimum, Maximum] and written back without trailing zeros; what is not
    /// a number is taken as empty.</summary>
    public static readonly AdamantiumProperty ExactValueProperty = AdamantiumProperty.Register(nameof(ExactValue),
        typeof(string), typeof(NumericUpDown),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault,
            OnExactValueChanged, CoerceExactValue));

    private ExactDecimal _scrubFromExact;
    private bool _followingExact;   // the exact number is writing Value; its change is the exact one's

    public bool IsExact
    {
        get => GetValue<bool>(IsExactProperty);
        set => SetValue(IsExactProperty, value);
    }

    public string ExactValue
    {
        get => GetValue<string>(ExactValueProperty);
        set => SetValue(ExactValueProperty, value);
    }

    private static void OnIsExactChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var box = (NumericUpDown)a;
        if (box.IsExact)
        {
            box.FollowExact();
        }

        box.UpdateText();
        box.UpdateButtons();
    }

    private static object CoerceExactValue(AdamantiumComponent d, object baseValue)
    {
        if (baseValue is not string text)
        {
            return null;
        }

        var box = (NumericUpDown)d;
        return ExactDecimal.TryParse(text, NumberFormatInfo.InvariantInfo, out var exact)
            ? box.Clamp(exact).ToString()
            : null;
    }

    private static void OnExactValueChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        var box = (NumericUpDown)d;
        if (!box.IsExact)
        {
            return;
        }

        var before = box.Value;
        box.FollowExact();
        box.UpdateText();
        box.UpdateButtons();
        if (e.NewValue is string)
        {
            if (!box.IsAboveMinimum()) box.MinimumReached?.Invoke(box, EventArgs.Empty);
            if (!box.IsBelowMaximum()) box.MaximumReached?.Invoke(box, EventArgs.Empty);
        }

        box.ValueChanged?.Invoke(box, new NullableValueChangedEventArgs(before, box.Value));
    }

    // Value as the nearest double to the exact number.
    private void FollowExact()
    {
        _followingExact = true;
        try
        {
            SetCurrentValue(ValueProperty, TryGetExact(out var exact) ? exact.ToDouble() : null);
        }
        finally
        {
            _followingExact = false;
        }
    }

    private bool TryGetExact(out ExactDecimal exact)
    {
        exact = ExactDecimal.Zero;
        return ExactValue is { } text && ExactDecimal.TryParse(text, NumberFormatInfo.InvariantInfo, out exact);
    }

    private ExactDecimal Clamp(ExactDecimal exact)
    {
        var minimum = ExactDecimal.FromDouble(Minimum);
        var maximum = ExactDecimal.FromDouble(Maximum);
        if (exact < minimum) return minimum;
        if (exact > maximum) return maximum;
        return exact;
    }

    private string ExactText(CultureInfo culture) =>
        TryGetExact(out var exact) ? exact.ToString(culture.NumberFormat) : string.Empty;

    private bool ReadExactEntry(string text)
    {
        if (!ExactDecimal.TryParse(text, EffectiveCulture.NumberFormat, out var parsed))
        {
            return false;
        }

        PutInExact(SnapExact(parsed));
        return true;
    }

    private void StepExact(int direction, double amount)
    {
        var start = TryGetExact(out var exact) ? exact : ExactDecimal.FromDouble(StartingPoint());
        var step = ExactDecimal.FromDouble(amount);
        PutInExact(SnapExact(direction < 0 ? start - step : start + step));
    }

    private void ScrubExact(double offset) => PutInExact(SnapExact(_scrubFromExact + ExactDecimal.FromDouble(offset)));

    private ExactDecimal SnapExact(ExactDecimal value) =>
        SnapsToSmallChange && SmallChange > 0 ? value.RoundToMultipleOf(ExactDecimal.FromDouble(SmallChange)) : value;

    private void PutInExact(ExactDecimal? value)
    {
        var before = ExactValue;
        SetCurrentValue(ExactValueProperty, value?.ToString());
        if (Command is { } command && ExactValue != before && Value is { } number)
        {
            CommandManager.ExecuteFrom(command, number, this, null, _committing);
        }
    }

    // Whether a step up, or down, can still move the number.
    private bool IsBelowMaximum() => IsExact
        ? !TryGetExact(out var exact) || exact < ExactDecimal.FromDouble(Maximum)
        : !Value.HasValue || Value.Value < Maximum;

    private bool IsAboveMinimum() => IsExact
        ? !TryGetExact(out var exact) || exact > ExactDecimal.FromDouble(Minimum)
        : !Value.HasValue || Value.Value > Minimum;
}
