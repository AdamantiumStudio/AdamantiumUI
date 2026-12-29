using System;
using Adamantium.Mathematics;

namespace Adamantium.UI.Controls;

/// <summary>A <see cref="Thickness"/>, typed as markup writes it: one number for all sides, or left, top, right, bottom.
/// </summary>
public class ThicknessDefinition : MarkupTextDefinition
{
    protected internal override String TextOf(object value) => value is Thickness sides
        ? sides.IsUniform
            ? WriteNumber(sides.Left)
            : $"{WriteNumber(sides.Left)}, {WriteNumber(sides.Top)}, {WriteNumber(sides.Right)}, {WriteNumber(sides.Bottom)}"
        : base.TextOf(value);
}
