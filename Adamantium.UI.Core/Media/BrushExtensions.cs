using System;
using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

public static class BrushExtensions
{
    /// <summary>
    /// True when the brush would actually paint pixels: non-null and not a fully-transparent solid color (alpha 0).
    /// A gradient or image brush counts as visible (its own content decides). Callers pass <c>Brushes.Transparent</c>
    /// or <c>null</c> to mean "no fill", so folding both here lets an invisible background cost zero render units - and
    /// makes a container hit-transparent over its empty areas (hit-testing is bounds-based). Safe on a null receiver.
    /// </summary>
    public static bool IsVisible(this Brush brush)
        => brush != null && !(brush is SolidColorBrush { Color.A: 0 });

    /// <summary>The brush, if letters in it are filled by their outlines; null for one color or none.</summary>
    internal static Brush AsTextPaint(this Brush brush) => brush is SolidColorBrush ? null : brush;

    /// <summary>One color for <paramref name="point"/> of what the brush paints across <paramref name="box"/>, for what
    /// takes no brush: a linear gradient's there, the middle of any other of its colors, gray of a brush that names
    /// none.</summary>
    internal static Color ColorAt(this Brush brush, Rect box, Vector2<double> point)
    {
        var color = brush switch
        {
            SolidColorBrush solid => solid.Color,
            LinearGradientBrush linear => StopColorAt(linear, Along(linear, box, point)),
            GradientBrush { GradientStops.Count: > 0 } gradient => StopColorAt(gradient, 0.5),
            MeshGradientBrush mesh => Color.Lerp(Color.Lerp(mesh.TopLeft, mesh.TopRight, 0.5f),
                Color.Lerp(mesh.BottomLeft, mesh.BottomRight, 0.5f), 0.5f),
            PatternBrush pattern => Color.Lerp(pattern.Color1, pattern.Color2, 0.5f),
            NoiseBrush noise => Color.Lerp(noise.Color1, noise.Color2, 0.5f),
            FractalBrush fractal => Color.Lerp(fractal.Color1, fractal.Color2, 0.5f),
            _ => Colors.Gray,
        };
        color.A = (byte)Math.Round(color.A * Math.Clamp(brush?.Opacity ?? 1, 0, 1));
        return color;
    }

    private static double Along(LinearGradientBrush brush, Rect box, Vector2<double> point)
    {
        var (start, end) = (On(box, brush.StartPoint), On(box, brush.EndPoint));
        var axis = end - start;
        var length = axis.X * axis.X + axis.Y * axis.Y;
        return length > 0 ? ((point.X - start.X) * axis.X + (point.Y - start.Y) * axis.Y) / length : 1;
    }

    private static Vector2<double> On(Rect box, Vector2<double> share) =>
        new(box.X + share.X * box.Width, box.Y + share.Y * box.Height);

    private static Color StopColorAt(GradientBrush brush, double offset)
    {
        GradientStop before = null, after = null;
        foreach (var stop in brush.GradientStops)
        {
            if (stop.Offset <= offset && (before == null || stop.Offset >= before.Offset))
            {
                before = stop;
            }

            if (stop.Offset >= offset && (after == null || stop.Offset < after.Offset))
            {
                after = stop;
            }
        }

        if (before == null || after == null)
        {
            return (before ?? after)?.Color ?? Colors.Transparent;
        }

        var span = after.Offset - before.Offset;
        return span > 0 ? Color.Lerp(before.Color, after.Color, (float)((offset - before.Offset) / span)) : before.Color;
    }
}
