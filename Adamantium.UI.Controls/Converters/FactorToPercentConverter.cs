using System;
using System.Globalization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls.Converters;

/// <summary>A factor - 1.5 - to its percent - 150 - and back, so a field in percent can be bound two-way to a scale or a
/// zoom; an empty field leaves it as it is.</summary>
public class FactorToPercentConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double factor ? factor * 100 : 0.0;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double percent && double.IsFinite(percent) ? percent / 100 : AdamantiumProperty.UnsetValue;
}
