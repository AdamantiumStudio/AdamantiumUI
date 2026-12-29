using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>A brush of any kind: solid, gradients, image, noise... chosen on its line and opened into the lines of the
/// kind held. The brush held is never changed itself: a line edited puts a new brush in the property.</summary>
public class BrushDefinition : ObjectDefinition
{
    public BrushDefinition()
    {
        Builder = new PropertyDefinitionBuilder();
    }

    /// <inheritdoc />
    /// <remarks>Every brush there is, when none were given.</remarks>
    protected override IReadOnlyList<Type> ListKinds() =>
        Kinds.Count > 0 || Builder == null ? Kinds : Builder.ListKinds(typeof(Brush));

    /// <summary>Whether <paramref name="line"/> shows a part of the brush: one of the lines under this one, at any depth.</summary>
    internal bool Shows(PropertyDefinition line) => Stands(Children, line);

    /// <summary>A new brush: <paramref name="held"/> copied, with what <paramref name="line"/> shows changed in the copy
    /// by <paramref name="change"/>; null when the change is refused.</summary>
    internal Brush CopyWith(Brush held, PropertyDefinition line, Func<object, BindingBase, bool> change)
    {
        if (held == null || Binding is not Binding { Path.Path: { } holder } || line.Binding is not Binding { Path.Path: { } path })
        {
            return null;
        }

        // A brush of nothing, transparent in both color and opacity: looks the same at full opacity, and a color shows.
        var copy = held.Copy();
        if (copy is SolidColorBrush { Opacity: 0, Color.A: 0 })
        {
            copy.Opacity = 1;
        }

        return change(copy, new Binding(path[(holder.Length + 1)..])) ? copy : null;
    }

    private static bool Stands(IEnumerable<PropertyDefinition> lines, PropertyDefinition line) =>
        lines.Any(one => ReferenceEquals(one, line) || Stands(one.Children, line));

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
