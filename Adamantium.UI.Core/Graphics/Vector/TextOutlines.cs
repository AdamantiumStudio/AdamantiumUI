using System.Collections.Generic;
using Adamantium.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Curves;

namespace Adamantium.UI.Core.Graphics.Vector;

/// <summary>Laid-out text as outlines a vector writer fills: each glyph where the layout draws it, as the screen draws it
/// - stretched, turned and slanted.</summary>
internal static class TextOutlines
{
    /// <summary>What a stretch of text is filled with: its own brush or color, or the text's brush.</summary>
    public static Brush Paint(Brush paint, Color? own, Brush text) =>
        paint ?? (own is { } color ? new SolidColorBrush(color) : text);

    /// <summary>Draws <paramref name="outlines"/> into <paramref name="session"/> by the writer's own
    /// <paramref name="figures"/>: each in its own color or the text's brush, thickened where it is bold.</summary>
    public static void Draw(IDrawingSession session, IReadOnlyList<TextOutline> outlines, Brush text,
        Func<Brush, bool> paints, Action<Brush, Pen, Geometry> figures)
    {
        foreach (var outline in outlines)
        {
            var fill = Paint(outline.Paint, outline.Color, text);
            if (!paints(fill))
            {
                continue;
            }

            if (FadesThickened(outline.Thickening, fill, out var opaque, out var alpha))
            {
                session.PushGroup(new DrawingGroupOptions { Opacity = alpha });
                figures(opaque, outline.Thickener(opaque), outline.Outline);
                session.PopGroup();
            }
            else
            {
                figures(fill, outline.Thickener(fill), outline.Outline);
            }
        }
    }

    /// <summary>Whether a thickened stretch in <paramref name="fill"/> is see-through: its fill and its thickening, laid
    /// one over the other, would show darker where they meet; drawn in <paramref name="opaque"/> in a group faded by
    /// <paramref name="alpha"/>, they are one ink as on the screen. A color's alpha and a brush's opacity are taken out;
    /// the alpha of a gradient's own stops stays.</summary>
    public static bool FadesThickened(double thickening, Brush fill, out Brush opaque, out double alpha)
    {
        opaque = null;
        alpha = 1;
        if (thickening <= 0 || fill == null)
        {
            return false;
        }

        alpha = Math.Clamp(fill.Opacity, 0, 1) * (fill is SolidColorBrush solid ? solid.Color.A / 255.0 : 1);
        if (alpha >= 1)
        {
            return false;
        }

        if (fill is SolidColorBrush color)
        {
            opaque = new SolidColorBrush(new Color(color.Color.R, color.Color.G, color.Color.B, (byte)255));
        }
        else
        {
            opaque = fill.Copy();
            opaque.Opacity = 1;
        }

        return true;
    }

    /// <summary>The outlines of <paramref name="glyphs"/>, a path for each stretch in one font and size, one paint and
    /// one thickening - fonts wind their outlines either way, and two of them in one path would cancel where they
    /// overlap; glyphs without outlines are left out. A brush spans <paramref name="box"/>, or each path's ink.</summary>
    public static List<TextOutline> Of(IReadOnlyList<TextGlyph> glyphs, Rect? box = null)
    {
        var outlines = new List<TextOutline>();
        PathCurveBuilder builder = null;
        IFont font = null;
        Color? color = null;
        Brush paint = null;
        var thickening = 0.0;
        foreach (var glyph in glyphs)
        {
            var drawn = glyph.Font.GetGlyphByIndex(glyph.Index);
            if (!drawn.HasOutlines)
            {
                continue;
            }

            var size = Math.Round(glyph.Size, 2);
            if (builder == null || !ReferenceEquals(glyph.Font, font) || glyph.Color != color ||
                glyph.Thickening != thickening || !ReferenceEquals(glyph.Paint, paint) || builder.LetterSize != size)
            {
                Close();
                builder = new PathCurveBuilder { LetterSize = size };
                font = glyph.Font;
                color = glyph.Color;
                paint = glyph.Paint;
                thickening = glyph.Thickening;
            }

            Trace(builder, drawn, glyph.Place);
        }

        Close();
        return outlines;

        void Close()
        {
            if (builder != null)
            {
                outlines.Add(new TextOutline(new CurveGeometry(builder.Build(0, null, FillRule.NonZero), box), color,
                    thickening, paint));
            }
        }
    }

    /// <summary>The box of the outlines of the glyphs in <paramref name="paint"/>, or in the text's brush for null: one
    /// gradient or tile goes across all of them, however many fonts and sizes they are set in; null for none.</summary>
    public static Rect? InkOf(IReadOnlyList<TextGlyph> glyphs, Brush paint = null)
    {
        Rect? whole = null;
        foreach (var glyph in glyphs)
        {
            if (glyph.Color == null && ReferenceEquals(glyph.Paint, paint) && glyph.Ink is { } ink)
            {
                whole = whole is { } sofar ? Union(sofar, ink) : ink;
            }
        }

        return whole;
    }

    /// <summary>Traces the contours of <paramref name="glyph"/> into <paramref name="builder"/>, carried by
    /// <paramref name="place"/> from its font's units, each a filled figure, closed.</summary>
    public static void Trace(PathCurveBuilder builder, Glyph glyph, Matrix3x2<double> place)
    {
        foreach (var contour in glyph.GetContours())
        {
            builder.BeginFigure(At(contour.Segments[0].Start), true);
            foreach (var segment in contour.Segments)
            {
                switch (segment.Kind)
                {
                    case GlyphSegmentKind.Line:
                        builder.LineTo(At(segment.End));
                        break;
                    case GlyphSegmentKind.Quadratic:
                        builder.QuadraticTo(At(segment.Control1), At(segment.End));
                        break;
                    default:
                        builder.CubicTo(At(segment.Control1), At(segment.Control2), At(segment.End));
                        break;
                }
            }

            builder.EndFigure(true);
        }

        Vector2<double> At(Vector2<double> point) => Vector2.Transform(point, place);
    }

    private static Rect Union(Rect one, Rect other)
    {
        var left = Math.Min(one.X, other.X);
        var top = Math.Min(one.Y, other.Y);
        return new Rect(left, top, Math.Max(one.Right, other.Right) - left, Math.Max(one.Bottom, other.Bottom) - top);
    }
}
