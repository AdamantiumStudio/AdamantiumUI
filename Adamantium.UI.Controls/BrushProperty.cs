using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>A brush of any kind: solid, gradients, image, noise... chosen on its line and opened into the lines of the
/// kind held. A theme's brush or a frozen one only shows its lines, with a copy of its own to edit offered.</summary>
public class BrushProperty : ObjectProperty
{
    protected override bool IsLocked(object value) => value is Brush { IsFrozen: true } or Brush { IsShared: true };

    protected override object CopyOf(object value) => value is Brush brush ? brush.Copy() : value;

    /// <inheritdoc />
    /// <remarks>A solid brush turned into another kind keeps its color: a gradient runs from it to a lighter one.</remarks>
    protected override object MakeAnew(Type kind, object current)
    {
        var made = base.MakeAnew(kind, current);
        if (current is not SolidColorBrush solid)
        {
            return made;
        }

        if (made is SolidColorBrush own)
        {
            own.Color = solid.Color;
        }

        if (made is GradientBrush gradient && gradient.GradientStops.Count == 0)
        {
            gradient.GradientStops.Add(new GradientStop(solid.Color, 0));
            gradient.GradientStops.Add(new GradientStop(Color.Lerp(solid.Color, Colors.White, 0.5f), 1));
        }

        return made;
    }
}
