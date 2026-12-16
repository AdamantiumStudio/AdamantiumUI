using System;
using Adamantium.ProceduralGeometry;

namespace Adamantium.UI.Controls;

/// <summary>A <see cref="CornerRadius"/>, typed as markup writes it: one number for all corners, or top left, top right,
/// bottom right, bottom left.</summary>
public class CornerRadiusDefinition : MarkupTextDefinition
{
    protected internal override String TextOf(object value) => value is CornerRadius corners
        ? IsEven(corners)
            ? WriteNumber(corners.TopLeft)
            : $"{WriteNumber(corners.TopLeft)}, {WriteNumber(corners.TopRight)}, " +
              $"{WriteNumber(corners.BottomRight)}, {WriteNumber(corners.BottomLeft)}"
        : base.TextOf(value);

    // Whether every corner is rounded alike: then one number says it.
    private static bool IsEven(CornerRadius corners) =>
        corners.TopLeft == corners.TopRight && corners.TopRight == corners.BottomRight
                                            && corners.BottomRight == corners.BottomLeft;
}
