using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media;
using Adamantium.Win32.Printing.Xps;
using static Adamantium.UI.Platforms.Windows.Printing.XpsGeometryPath;

namespace Adamantium.UI.Platforms.Windows.Printing;

// Text: set as glyphs of fonts the page embeds where they can be, in one color and not thickened; by its outlines
// otherwise.
internal sealed partial class XpsDrawingSession
{
    private void Text(TextRenderingParameters parameters, TextLayout layout, Brush foreground, Matrix4x4F transform)
    {
        var glyphs = TextGlyph.Of(parameters, layout, said: false);
        for (var start = 0; start < glyphs.Count;)
        {
            var first = glyphs[start];
            var sets = Sets(first, foreground);
            var end = start + 1;
            while (end < glyphs.Count && Sets(glyphs[end], foreground) == sets &&
                   (sets ? SameRun(first, glyphs[end]) : glyphs[end].Color == first.Color &&
                                                         ReferenceEquals(glyphs[end].Paint, first.Paint) &&
                                                         glyphs[end].Thickening == first.Thickening))
            {
                end++;
            }

            var stretch = glyphs.GetRange(start, end - start);
            var paint = TextOutlines.Paint(first.Paint, first.Color, foreground);
            if (sets)
            {
                Glyphs(stretch, (SolidColorBrush)paint, transform);
            }
            else
            {
                // One gradient or tile across all it fills, however many fonts and sizes that is set in.
                var whole = paint is GradientBrush or TileBrush ? TextOutlines.InkOf(glyphs, first.Paint) : null;
                TextOutlines.Draw(this, TextOutlines.Of(stretch), foreground, Paints,
                    (fill, thickener, outline) => Figures(fill, thickener, outline, transform, whole));
            }

            start = end;
        }
    }

    // Set as glyphs: a font the page may embed, one solid color seen, nothing thickened.
    private bool Sets(TextGlyph glyph, Brush foreground) =>
        glyph.Thickening == 0 &&
        TextOutlines.Paint(glyph.Paint, glyph.Color, foreground) is SolidColorBrush solid && Paints(solid) &&
        _fonts.CanSet(glyph.Font, glyph.Index);

    // One run of glyphs, as one line of text: one font, one color, the same size, stretch, turn and slant, on the same
    // baseline.
    private static bool SameRun(TextGlyph one, TextGlyph other)
    {
        const double close = 1e-9;
        var a = one.Place;
        var b = other.Place;
        var scale = Math.Max(Math.Abs(a.M11) + Math.Abs(a.M12), Math.Abs(a.M21) + Math.Abs(a.M22));
        if (!ReferenceEquals(one.Font, other.Font) || one.Color != other.Color ||
            Math.Abs(a.M11 - b.M11) > close * scale || Math.Abs(a.M12 - b.M12) > close * scale ||
            Math.Abs(a.M21 - b.M21) > close * scale || Math.Abs(a.M22 - b.M22) > close * scale)
        {
            return false;
        }

        // How far the other's pen lies off the line the first's baseline runs along, against a thousandth of the em.
        var along = Math.Sqrt(a.M11 * a.M11 + a.M12 * a.M12);
        var off = Math.Abs((b.M31 - a.M31) * a.M12 - (b.M32 - a.M32) * a.M11) / along;
        return off <= along * one.Font.UnitsPerEm / 1000;
    }

    /// <summary>Writes a run of glyphs as one XPS Glyphs element: its em at the size the first glyph is drawn, placed by
    /// a transform that turns, stretches and slants it as its glyphs are; each glyph where it is drawn, by its pen and its
    /// offset in hundredths of the em. The glyphs go left to right as they show - text right to left too - each
    /// advancing to the next, glyphs on one pen in the run's order.</summary>
    private void Glyphs(List<TextGlyph> run, SolidColorBrush brush, Matrix4x4F transform)
    {
        var font = run[0].Font;
        var place = run[0].Place;
        var units = (double)font.UnitsPerEm;

        // From the glyph's own frame - an em of `size`, y down as XPS sets a glyph upright - to where it is drawn.
        var x = new Vector2<double>(place.M11 * units, place.M12 * units);
        var y = new Vector2<double>(-place.M21 * units, -place.M22 * units);
        var size = Math.Sqrt(x.X * x.X + x.Y * x.Y);
        var det = x.X * y.Y - x.Y * y.X;
        if (!(size > 0) || Math.Abs(det) < 1e-12 * size * size || !Invertible(transform))
        {
            return;
        }

        var turn = new Matrix3x2<double>(x.X / size, x.Y / size, y.X / size, y.Y / size, 0, 0);
        var back = Matrix3x2<double>.Invert(turn);
        var pens = new Vector2<double>[run.Count];
        var order = new int[run.Count];
        for (var i = 0; i < run.Count; i++)
        {
            pens[i] = Vector2.Transform(new Vector2<double>(run[i].Place.M31, run[i].Place.M32), back);
            order[i] = i;
        }

        Array.Sort(order, (a, b) => pens[a].X != pens[b].X ? pens[a].X.CompareTo(pens[b].X) : a.CompareTo(b));

        // Each glyph by its font's own index; the page's fonts give the run its subset's once the page is drawn.
        var indices = new XpsGlyphIndex[run.Count];
        var origin = pens[order[0]];
        var pen = origin.X;
        for (var i = 0; i < run.Count; i++)
        {
            var glyph = run[order[i]];
            var at = pens[order[i]];
            var advance = i + 1 < run.Count
                ? Math.Max(0, pens[order[i + 1]].X - at.X)
                : font.GetAdvanceWidth(glyph.Index) / units * size;
            indices[i] = new XpsGlyphIndex((int)glyph.Index, (float)(advance / size * 100),
                (float)((at.X - pen) / size * 100), (float)(-(at.Y - origin.Y) / size * 100));
            pen = at.X + advance;
        }

        Check(_factory.CreateGlyphs(_fonts.ResourceOf(font), out var glyphs));
        var kept = false;
        try
        {
            Check(glyphs.SetFontRenderingEmSize((float)size));
            Check(glyphs.SetOrigin(new XpsPoint((float)origin.X, (float)origin.Y)));
            Check(glyphs.GetGlyphsEditor(out var editor));
            try
            {
                Check(editor.SetGlyphIndices((uint)indices.Length, indices));
                Check(editor.ApplyEdits());
            }
            finally
            {
                Marshal.ReleaseComObject(editor);
            }

            var fill = Solid(brush.Color, brush.Opacity);
            try
            {
                Check(glyphs.SetFillBrushLocal(fill));
            }
            finally
            {
                Marshal.ReleaseComObject(fill);
            }

            Matrix4x4F placed = new Matrix4x4F((float)turn.M11, (float)turn.M12, 0, 0, (float)turn.M21, (float)turn.M22, 0, 0,
                0, 0, 1, 0, 0, 0, 0, 1) * transform;
            if (!IsIdentity(placed))
            {
                Check(_factory.CreateMatrixTransform(ToXps(placed), out var matrix));
                try
                {
                    Check(glyphs.SetTransformLocal(matrix));
                }
                finally
                {
                    Marshal.ReleaseComObject(matrix);
                }
            }

            Check(Current.Visuals.Append((IXpsOMVisual)glyphs));
            _fonts.Keep(font, glyphs, indices);
            kept = true;
        }
        finally
        {
            if (!kept)
            {
                Marshal.ReleaseComObject(glyphs);
            }
        }
    }
}
