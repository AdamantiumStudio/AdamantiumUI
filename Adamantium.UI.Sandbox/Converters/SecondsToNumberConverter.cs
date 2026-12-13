using System;
using System.Globalization;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Sandbox.Converters;

/// <summary>A duration in seconds in a number box: an empty box is NaN, a length not set - the transition's own.</summary>
public class SecondsToNumberConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double seconds && !double.IsNaN(seconds) ? seconds : null;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double number ? Math.Max(0, number) : double.NaN;
}
