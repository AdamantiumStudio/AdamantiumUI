using System;
using System.Globalization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls.Converters;

/// <summary>A factor to its base-2 logarithm and back, so a slider bound two-way to a zoom moves it by the same ratio all
/// along: 50% and 200% stand as far from 100% each way, at -1 and 1.</summary>
public class FactorToLogarithmConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double factor && factor > 0 ? Math.Log2(factor) : 0.0;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double logarithm && double.IsFinite(logarithm) ? Math.Pow(2, logarithm) : AdamantiumProperty.UnsetValue;
}
