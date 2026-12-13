using System;
using System.Collections.Generic;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Text;

/// <summary>Splits one effect into an effect a character, as WPF's text effect resolver, so the characters can be moved
/// one by one: a wave through a title, letters arriving in turn.</summary>
public static class TextEffectResolver
{
    /// <summary>Adds to <paramref name="effects"/> an effect for each of <paramref name="count"/> characters from
    /// <paramref name="start"/>, in order. Each takes the <paramref name="template"/>'s foreground and origin and a
    /// transform of its own holding the template's values, to be animated apart from the others.</summary>
    public static void Resolve(TextEffect template, int start, int count, ICollection<TextEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(effects);
        for (var i = 0; i < count; i++)
        {
            effects.Add(new TextEffect
            {
                PositionStart = start + i,
                PositionCount = 1,
                Foreground = template.Foreground,
                TransformOrigin = template.TransformOrigin,
                Transform = Copy(template.Transform),
            });
        }
    }

    private static Transform Copy(Transform transform)
    {
        if (transform == null)
        {
            return new Transform();
        }

        // A matrix given whole - a MatrixTransform's - goes with the values.
        var copy = transform.Values.Matrix is { } given ? new MatrixTransform(given) : new Transform();
        copy.ScaleX = transform.ScaleX;
        copy.ScaleY = transform.ScaleY;
        copy.RotationAngle = transform.RotationAngle;
        copy.RotationX = transform.RotationX;
        copy.RotationY = transform.RotationY;
        copy.Perspective = transform.Perspective;
        copy.RotationCenterX = transform.RotationCenterX;
        copy.RotationCenterY = transform.RotationCenterY;
        copy.RotationCenterZ = transform.RotationCenterZ;
        copy.TranslateX = transform.TranslateX;
        copy.TranslateY = transform.TranslateY;
        copy.ShiftX = transform.ShiftX;
        copy.ShiftY = transform.ShiftY;
        copy.SkewX = transform.SkewX;
        copy.SkewY = transform.SkewY;
        return copy;
    }
}
