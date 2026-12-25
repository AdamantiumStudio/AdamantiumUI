using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Markup;

namespace Adamantium.UI.Designer.Host;

/// <summary>An element of the previewed file its panel lets stand anywhere - one of a grid's cell or of a canvas - with
/// what a client needs to drag it: where its markup is, and in its panel's units its rectangle, the room it has there,
/// and how it is placed in it.</summary>
/// <param name="Source">Where its markup is.</param>
/// <param name="Type">The name of its type.</param>
/// <param name="Bounds">The element, in the panel's units, without its margin.</param>
/// <param name="Slot">The grid's cells it stands in, or the whole canvas, in the panel's units.</param>
/// <param name="Origin">Where the panel starts in the frame's design space.</param>
/// <param name="Scale">How many units of the design space one of the panel's takes.</param>
/// <param name="Horizontal">Which side of the slot it stands at.</param>
/// <param name="Vertical">Which end of the slot it stands at.</param>
/// <param name="Margin">The margin it is laid out with, sides set one by one among it.</param>
/// <param name="IsOnCanvas">Whether a canvas holds it and places it by its attached properties.</param>
public sealed record MovableElement(AumlSourceSpan Source, string Type, Rect Bounds, Rect Slot, Vector2<double> Origin,
    Vector2<double> Scale, HorizontalAlignment Horizontal, VerticalAlignment Vertical, Thickness Margin,
    bool IsOnCanvas)
{
    /// <summary>Those among the elements <paramref name="sourceMap"/> gives, shown now, in the order of the markup: one
    /// that stands in another comes after it.</summary>
    public static IReadOnlyList<MovableElement> FindAll(IReadOnlyDictionary<object, AumlSourceSpan> sourceMap)
    {
        var found = new List<MovableElement>();
        foreach (var (built, source) in sourceMap)
        {
            if (built is MeasurableUIComponent { IsAttachedToVisualTree: true, Visibility: Visibility.Visible } element
                && element.VisualParent is Panel panel && panel is Grid or Canvas && sourceMap.ContainsKey(panel)
                && Describe(element, panel, source) is { } movable)
            {
                found.Add(movable);
            }
        }

        return [.. found.OrderBy(each => each.Source.Line).ThenBy(each => each.Source.Position)];
    }

    // Null for one with nothing to take hold of, and for one in a turned panel: a drag there goes along no axis of it.
    private static MovableElement Describe(MeasurableUIComponent element, Panel panel, AumlSourceSpan source)
    {
        var place = panel.WorldTransform;
        var isTurned = Math.Abs(place.M12) > 1e-4 || Math.Abs(place.M21) > 1e-4;
        if (isTurned || place.M11 <= 0 || place.M22 <= 0 || element.Bounds.Width <= 0 || element.Bounds.Height <= 0
            || element.PreviousArrangeSlot is not { } slot)
        {
            return null;
        }

        var origin = place.TranslationVector;
        var isOnCanvas = panel is Canvas;
        return new MovableElement(source, element.GetType().Name, element.Bounds,
            isOnCanvas ? new Rect(0, 0, panel.RenderSize.Width, panel.RenderSize.Height) : slot,
            new Vector2<double>(origin.X, origin.Y), new Vector2<double>(place.M11, place.M22),
            element.HorizontalAlignment, element.VerticalAlignment, element.EffectiveMargin, isOnCanvas);
    }
}
