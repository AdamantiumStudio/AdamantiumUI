using System;
using System.Globalization;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Controls.Converters;

/// <summary>A <see cref="CanvasPaint"/> to the color a color line picks, and a pick back to a plain paint. A gradient
/// shows its first color; picking one makes the paint that color.</summary>
public class CanvasPaintToColorConverter : ValueConverter
{
    public override object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is CanvasPaint paint ? paint.First : null;

    public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Color color ? (CanvasPaint)color : null;
}
