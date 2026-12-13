using System;
using System.Globalization;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Sandbox.Converters;

/// <summary>A check for a screen of the world: checked, the size the parameter names in metres ("1.2" wide, as tall as
/// its canvas is shaped); unchecked, none - a plate facing the camera.</summary>
public class WorldScreenConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Vector2F size && size.X > 0;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true && double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            ? new Vector2F((float)width, 0)
            : Vector2F.Zero;
}
