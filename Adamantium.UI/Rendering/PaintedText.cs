using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using TextOutline = Adamantium.UI.Core.Graphics.Vector.TextOutline;

namespace Adamantium.UI.Rendering;

// The letters of one layout that a brush of more than one color fills, drawn by their outlines, each brush across all
// the letters it fills. What outlines do not have - shadows, glows, color glyphs, letters of one color - stays with the
// glyph quads drawn under them.
internal sealed class PaintedText
{
    private readonly List<Letter> _letters = [];
    private readonly List<Reflected> _reflected = [];
    private readonly Dictionary<int, TextOutline?> _moved = [];
    private readonly List<TextOutline> _still = [];
    private readonly Dictionary<Brush, Rect?> _boxes = new(ReferenceEqualityComparer.Instance);
    private Rect? _textBox;
    private bool[] _stirred;
    private bool _hasQuads;
    private int _revision = -1;
    private Rectangle<int> _area;
    private RectangleF? _window;
    private bool _fillsText;

    private readonly record struct Letter(TextGlyph Glyph, int Position);

    private readonly record struct Reflected(List<TextOutline> Letters, Matrix4x4F Mirror, Drawing Fade);

    public static bool Fills(Brush foreground, TextLayout layout) =>
        layout != null && (foreground.AsTextPaint() != null || layout.AttributedText is { } text && HasPaint(text));

    /// <summary>The quads' color for the text: none where a brush fills the outlines over them.</summary>
    public static Brush QuadsColor(Brush foreground) =>
        foreground.AsTextPaint() != null ? Brushes.Transparent : foreground;

    /// <summary>Whether the glyph quads draw something of the text besides, once it is <see cref="Update"/>d.</summary>
    public bool HasQuads(IReadOnlyList<GlyphEffect> effects) =>
        _hasQuads || effects != null && effects.Any(effect => effect.Color != null);

    /// <summary>Takes the letters anew if the layout, or what is asked of it, is not as it was.</summary>
    public void Update(TextRenderingParameters parameters, TextLayout layout, Brush foreground, RectangleF? window)
    {
        var area = parameters?.TextArea ?? default;
        var fillsText = foreground.AsTextPaint() != null;
        if (_revision == layout.Revision && _area.Equals(area) && _window == window && _fillsText == fillsText)
        {
            return;
        }

        (_revision, _area, _window, _fillsText) = (layout.Revision, area, window, fillsText);
        _letters.Clear();
        _reflected.Clear();
        _moved.Clear();
        _still.Clear();
        _boxes.Clear();
        _stirred = null;
        _hasQuads = layout.GlyphOutline != null || layout.GlyphShadow != null || layout.GlyphGlow != null ||
                    layout.GetTextData().Any(IsColorGlyph) || !fillsText && layout.AttributedText == null ||
                    layout.AttributedText is { } text && text.Runs.Any(run => HasOwnQuads(run.Attributes, fillsText));

        var glyphs = TextGlyph.Of(parameters, layout, said: false);
        _textBox = fillsText ? TextOutlines.InkOf(glyphs) : null;
        var last = -1;
        foreach (var glyph in glyphs)
        {
            var word = glyph.Word;
            last = word.PositionInString >= 0 ? word.PositionInString : last;
            if (glyph.Color != null || glyph.Paint == null && !fillsText || IsColorGlyph(word) ||
                !InWindow(word, layout))
            {
                continue;
            }

            if (glyph.Paint != null && !_boxes.ContainsKey(glyph.Paint))
            {
                _boxes[glyph.Paint] = TextOutlines.InkOf(glyphs, glyph.Paint);
            }

            _letters.Add(new Letter(glyph, word.Annotates ? -1 : last));
        }

        Reflect(layout);
    }

    /// <summary>Draws the letters where the transform, or the placement if there is one, puts the text.</summary>
    public void Draw(IDrawingSession session, Brush foreground, IReadOnlyList<GlyphEffect> effects,
        Matrix4x4F transform, Placement placement)
    {
        // A mirror is a matrix of its own, which a placement's would replace.
        if (placement == null)
        {
            foreach (var reflected in _reflected)
            {
                session.PushGroup(new DrawingGroupOptions { Mask = reflected.Fade, MaskTransform = transform });
                Fill(session, reflected.Letters, foreground, reflected.Mirror * transform, null);
                session.PopGroup();
            }
        }

        Stir(effects);
        Fill(session, _still, foreground, transform, placement);
        for (var at = 0; at < _letters.Count; at++)
        {
            if (_stirred[at])
            {
                DrawMoved(session, at, foreground, effects, transform);
            }
        }
    }

    private static bool HasPaint(AttributedText text)
    {
        foreach (var run in text.Runs)
        {
            if (run.Attributes.Paint is Brush)
            {
                return true;
            }
        }

        return false;
    }

    private void Stir(IReadOnlyList<GlyphEffect> effects)
    {
        var stirred = new bool[_letters.Count];
        for (var at = 0; at < stirred.Length; at++)
        {
            var position = _letters[at].Position;
            stirred[at] = effects != null && effects.Any(effect => Reaches(effect, position));
        }

        if (_stirred != null && _stirred.AsSpan().SequenceEqual(stirred))
        {
            return;
        }

        // The letters no effect reaches are drawn as one, in as few outlines as their fonts and brushes make.
        _stirred = stirred;
        _still.Clear();
        var still = _letters.Where((_, at) => !stirred[at]).Select(letter => letter.Glyph);
        foreach (var letters in still.GroupBy(glyph => (object)glyph.Paint, ReferenceEqualityComparer.Instance))
        {
            _still.AddRange(TextOutlines.Of([.. letters], BoxOf((Brush)letters.Key)));
        }
    }

    private void DrawMoved(IDrawingSession session, int at, Brush foreground, IReadOnlyList<GlyphEffect> effects,
        Matrix4x4F transform)
    {
        var (glyph, position) = _letters[at];
        if (!_moved.TryGetValue(at, out var outline))
        {
            var made = TextOutlines.Of([glyph], BoxOf(glyph.Paint));
            _moved[at] = outline = made.Count > 0 ? made[0] : null;
        }

        if (outline is not { } letter)
        {
            return;
        }

        // The brush goes with the letter: its outline and the brush's box stay where the layout has them, one matrix
        // moves both.
        var toLayout = Matrix4x4.CreateTranslation<float>(-_area.X, -_area.Y, 0);
        var toElement = Matrix4x4.CreateTranslation<float>(_area.X, _area.Y, 0);
        var move = Matrix4x4F.Identity;
        GlyphClip? clip = null;
        foreach (var effect in effects)
        {
            if (!Reaches(effect, position))
            {
                continue;
            }

            // The quads draw a letter in the color an effect gives it.
            if (effect.Color != null)
            {
                return;
            }

            move *= MatrixOf(effect, glyph.Word.Rect);
            clip = effect.Clip ?? clip;
        }

        if (clip is { } cut)
        {
            var moved = cut.AfterTransform ? Matrix4x4F.Identity : move;
            session.PushGroup(new DrawingGroupOptions
            {
                Clip = new RectangleGeometry(new Rect(cut.Rect.X, cut.Rect.Y, cut.Rect.Width, cut.Rect.Height),
                    new CornerRadius(cut.Radii.X, cut.Radii.Y, cut.Radii.Z, cut.Radii.W)),
                ClipTransform = FromClip(cut) * moved * toElement * transform,
            });
        }

        Fill(session, [letter], foreground, toLayout * move * toElement * transform, null);
        if (clip != null)
        {
            session.PopGroup();
        }
    }

    private static bool Reaches(GlyphEffect effect, int position) =>
        position >= 0 && position >= effect.Start && position < effect.End;

    private static Matrix4x4F MatrixOf(GlyphEffect effect, RectangleF cell)
    {
        // As the glyph shader applies an effect: about the cell's center or the layout's origin, then shifted by cells.
        var t = effect.Transform;
        var pivot = effect.AroundGlyph
            ? new Vector2F(cell.X + cell.Width / 2, cell.Y + cell.Height / 2)
            : new Vector2F(0, 0);
        var turn = new Matrix4x4F(
            t.M11, t.M12, 0, t.M13,
            t.M21, t.M22, 0, t.M23,
            0, 0, 1, 0,
            t.M31, t.M32, 0, t.M33);
        return Matrix4x4.CreateTranslation<float>(-pivot.X, -pivot.Y, 0) * turn *
               Matrix4x4.CreateTranslation<float>(pivot.X + effect.Shift.X * cell.Width,
                   pivot.Y + effect.Shift.Y * cell.Height, 0);
    }

    private static Matrix4x4F FromClip(GlyphClip clip)
    {
        var t = clip.ToClip;
        return Matrix4x4F.Invert(new Matrix4x4F(
            t.M11, t.M12, 0, 0,
            t.M21, t.M22, 0, 0,
            0, 0, 1, 0,
            t.M31, t.M32, 0, 1));
    }

    private static void Fill(IDrawingSession session, IReadOnlyList<TextOutline> letters, Brush foreground,
        Matrix4x4F transform, Placement placement)
    {
        TextOutlines.Draw(session, letters, foreground, brush => brush.IsVisible(), (brush, thickener, outline) =>
        {
            if (!FillsShapes(brush))
            {
                FillThrough(session, brush, outline, transform, placement);
            }
            else if (placement != null)
            {
                session.DrawGeometry(brush, outline, thickener, placement);
            }
            else
            {
                session.DrawGeometry(brush, outline, thickener, transform);
            }
        });
    }

    private static bool FillsShapes(Brush brush) =>
        brush is SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush or TileBrush or MaterialBrush;

    private static void FillThrough(IDrawingSession session, Brush brush, Geometry outline, Matrix4x4F transform,
        Placement placement)
    {
        // A brush that fills rectangles alone: its rectangle, seen through the letters.
        session.PushGroup(placement != null
            ? new DrawingGroupOptions { Clip = outline, ClipPlacement = placement }
            : new DrawingGroupOptions { Clip = outline, ClipTransform = transform });
        session.DrawRectangle(brush, outline.Bounds, CornerRadius.Empty, null,
            placement ?? new Placement { Matrix = transform });
        session.PopGroup();
    }

    private void Reflect(TextLayout layout)
    {
        if (layout.WritingMode != WritingMode.Horizontal)
        {
            return;
        }

        // Mirrored line by line below its bottom, fading away from it, as the quads of one color are.
        var lines = _letters.Select(letter => letter.Glyph)
            .Where(glyph => !glyph.Word.Sideways)
            .GroupBy(glyph => (glyph.Word.LineIndex, glyph.Paint,
                Look: glyph.Word.Attributes?.Reflection ?? layout.GlyphReflection));
        foreach (var line in lines)
        {
            var look = line.Key.Look;
            if (look is not { Opacity: > 0, Size: > 0 } || !double.IsFinite(look.Distance))
            {
                continue;
            }

            var glyphs = line.ToList();
            if (TextOutlines.InkOf(glyphs, line.Key.Paint) is not { } ink)
            {
                continue;
            }

            var metrics = layout.GetLine(line.Key.LineIndex);
            var bottom = Math.Max(glyphs.Max(glyph => glyph.Word.Rect.Bottom), metrics.Top + metrics.Height);
            var axis = _area.Y + bottom + Math.Max(0, look.Distance);
            var mirror = Matrix4x4F.Identity;
            mirror.M22 = -1;
            mirror.M42 = (float)(2 * axis);
            _reflected.Add(new Reflected(TextOutlines.Of(glyphs, BoxOf(line.Key.Paint)), mirror,
                FadeOf(new Rect(ink.X, 2 * axis - ink.Bottom, ink.Width, ink.Height * Math.Min(look.Size, 1)),
                    Math.Min(look.Opacity, 1))));
        }
    }

    private static Drawing FadeOf(Rect seen, double opacity)
    {
        // The glyph shader raises the fade by one over this gamma: stops of even alpha stand unevenly down it.
        const double gamma = 2.2;
        const int steps = GradientBrush.MaxRenderedStops - 1;
        var start = 255 * Math.Pow(opacity, 1 / gamma);
        var stops = Enumerable.Range(0, steps + 1).Select(step => new GradientStop(
            new Color(255, 255, 255, (int)Math.Round(start * (steps - step) / steps)),
            1 - Math.Pow((double)(steps - step) / steps, gamma)));
        return new GeometryDrawing
        {
            Geometry = new RectangleGeometry(seen),
            Brush = new LinearGradientBrush([.. stops])
            {
                StartPoint = new Vector2<double>(0, 0), EndPoint = new Vector2<double>(0, 1),
            },
        };
    }

    private Rect? BoxOf(Brush paint) => paint == null ? _textBox : _boxes[paint];

    private static bool HasOwnQuads(TextAttributes attributes, bool fillsText) =>
        attributes.Outline != null || attributes.Shadow != null || attributes.Glow != null ||
        attributes.Paint is not Brush && (attributes.Foreground != null || !fillsText);

    private static bool IsColorGlyph(GlyphWordData word) =>
        word.Glyph != null && word.Font != null && word.Rect.Width > 0 && !char.IsWhiteSpace(word.Symbol) &&
        (word.Font.GetColorPaint(word.Glyph.Index).Count > 0 || word.Font.GetColorLayers(word.Glyph.Index).Count > 0 ||
         word.Font.ColorBitmapSizes.Count > 0 && !word.Glyph.HasOutlines);

    private bool InWindow(GlyphWordData word, TextLayout layout)
    {
        if (_window is not { } window)
        {
            return true;
        }

        if (word.Rect.Right < window.Left || word.Rect.Left > window.Right)
        {
            return false;
        }

        if (layout.WritingMode != WritingMode.Horizontal)
        {
            return word.Rect.Bottom >= window.Top && word.Rect.Top <= window.Bottom;
        }

        const double close = 0.01;
        var line = layout.GetLine(word.LineIndex);
        var bottom = Math.Max(line.Top + line.Height, word.Rect.Bottom);
        return bottom > window.Top + close && line.Top < window.Bottom - close;
    }
}
