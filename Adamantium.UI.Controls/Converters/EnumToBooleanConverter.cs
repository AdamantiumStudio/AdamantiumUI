using System;
using System.Globalization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls.Converters;

/// <summary>Checks the button whose ConverterParameter is or names the bound value - of an enum, a string, a number -
/// and writes that value when the button is checked, so a row of radio buttons drives one choice.</summary>
public class EnumToBooleanConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value != null && parameter != null && (value.Equals(parameter) || string.Equals(TextOf(value), TextOf(parameter),
            StringComparison.OrdinalIgnoreCase));

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        // Unchecked says nothing: which value is chosen, the button checked instead says.
        if (value is not true || parameter == null) return AdamantiumProperty.UnsetValue;

        var valueType = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (valueType.IsInstanceOfType(parameter)) return parameter;

        if (valueType.IsEnum)
        {
            return Enum.TryParse(valueType, TextOf(parameter), true, out var parsed) ? parsed : AdamantiumProperty.UnsetValue;
        }

        try
        {
            return System.Convert.ChangeType(parameter, valueType, CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            return AdamantiumProperty.UnsetValue;
        }
    }

    private static string TextOf(object value) => System.Convert.ToString(value, CultureInfo.InvariantCulture);
}
