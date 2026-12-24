using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Curves;
using Adamantium.UI.Core.Media.Drawings;

namespace Adamantium.UI.Rendering;

// The letters of one layout that a brush of more than one color fills, drawn by their outlines, each brush across all
// the letters it fills. What outlines do not have - shadows, glows, color glyphs, letters of one color - stays with the
// glyph quads: over the reflections, under the letters.
internal sealed class PaintedText
{
    private readonly List<Letter> _letters = [];
    private readonly List<Reflected> _reflected = [];
    private readonly Dictionary<int, PaintedLetters> _moved = [];
    private readonly List<PaintedLetters> _still = [];
    private readonly Dictionary<Brush, Rect?> _boxes = new(ReferenceEqualityComparer.Instance);
    private HashSet<LineShape> _shapes = [];
    private HashSet<LineShape> _shapesBefore = [];
    private Rect? _textBox;
    private bool[] _stirred;
    private bool _hasQuads;
    private int _revision = -1;
    private Rectangle<int> _area;
    private RectangleF? _window;
    private bool _fillsText;
    private Fill[] _fills = [];
    private readonly List<Tint> _tints = [];

    private readonly record struct Letter(TextGlyph Glyph, int Position);

    private readonly record struct Fill(int Start, int End, Brush Paint);

    private readonly record struct Tint(int Position, Brush Paint, Rect Box, Vector2<double> At);

    private readonly record struct Reflected(PaintedLetters Letters, Matrix4x4F Mirror, Drawing Fade);

    public static bool Fills(Brush foreground, TextLayout layout, IReadOnlyList<GlyphEffect> effects) =>
        layout != null && (foreground.AsTextPaint() != null || layout.AttributedText is { } text && HasPaint(text) ||
                           effects?.Any(effect => effect.Paint is Brush) == true);

    /// <summary>The quads' color for the text: none where a brush fills the outlines over them.</summary>
    public static Brush QuadsColor(Brush foreground) =>
        foreground.AsTextPaint() != null ? Brushes.Transparent : foreground;

    /// <summary>Whether the glyph quads draw something of the text besides, once it is <see cref="Update"/>d.</summary>
    public bool HasQuads(IReadOnlyList<GlyphEffect> effects) =>
        _hasQuads || effects != null && effects.Any(effect => effect.Color != null && effect.Paint == null);

    /// <summary>The effects as the glyph quads take them: the parts of a color glyph in the text's color, which outlines
    /// do not have, are drawn in the color the glyph's brush has there.</summary>
    public IReadOnlyList<GlyphEffect> QuadsEffects(IReadOnlyList<GlyphEffect> effects, Brush foreground)
    {
        if (_tints.Count == 0)
        {
            return effects;
        }

        var tinted = new List<GlyphEffect>(effects ?? []);
        foreach (var (position, paint, box, at) in _tints)
        {
            var color = (paint ?? foreground).ColorAt(box, at);
            tinted.Add(new GlyphEffect(position, 1, Matrix3x3F.Identity, true, color.ToVector4()));
        }

        return tinted;
    }

    /// <summary>Takes the letters anew if the layout, or what is asked of it, is not as it was.</summary>
    public void Update(TextRenderingParameters parameters, TextLayout layout, Brush foreground,
        IReadOnlyList<GlyphEffect> effects, RectangleF? window)
    {
        var area = parameters?.TextArea ?? default;
        var fillsText = foreground.AsTextPaint() != null;
        Fill[] fills =
        [
            .. (effects ?? []).Where(effect => effect.Color != null || effect.Paint is Brush)
            .Select(effect => new Fill(effect.Start, effect.End, effect.Paint as Brush)),
        ];
        if (_revision == layout.Revision && _area.Equals(area) && _window == window && _fillsText == fillsText &&
            _fills.AsSpan().SequenceEqual(fills))
        {
            return;
        }

        (_revision, _area, _window, _fillsText, _fills) = (layout.Revision, area, window, fillsText, fills);
        _tints.Clear();
        _letters.Clear();
        _reflected.Clear();
        _moved.Clear();
        _still.Clear();
        _boxes.Clear();
        _stirred = null;
        _hasQuads = layout.GlyphOutline != null || layout.GlyphShadow != null || layout.GlyphGlow != null ||
                    layout.GetTextData().Any(IsColorGlyph) || !fillsText && layout.AttributedText == null ||
                    layout.AttributedText is { } text && text.Runs.Any(run => HasOwnQuads(run.Attributes, fillsText));

        // The lines of the text as it was serve those it still has: typing makes only the ones it changed.
        _shapesBefore = _shapes;
        _shapes = [];
        var glyphs = TextGlyph.Of(parameters, layout, said: false);
        _textBox = fillsText ? TextOutlines.InkOf(glyphs) : null;
        var filled = new List<Letter>();
        var last = -1;
        foreach (var glyph in glyphs)
        {
            var word = glyph.Word;
            last = word.PositionInString >= 0 ? word.PositionInString : last;
            var position = word.Annotates ? -1 : last;
            if (glyph.Paint != null && !_boxes.ContainsKey(glyph.Paint))
            {
                _boxes[glyph.Paint] = TextOutlines.InkOf(glyphs, glyph.Paint);
            }

            if (IsFilled(position, glyph.Paint, glyph.Color, out var paint))
            {
                filled.Add(new Letter(glyph with { Paint = paint, Color = null }, position));
            }
        }

        foreach (var (_, _, paint) in fills)
        {
            if (paint != null && !_boxes.ContainsKey(paint))
            {
                _boxes[paint] = TextOutlines.InkOf([.. filled.Select(letter => letter.Glyph)], paint);
            }
        }

        _letters.AddRange(filled.Where(letter =>
            !IsColorGlyph(letter.Glyph.Word) && InWindow(letter.Glyph.Word, layout)));
        Tinge(layout);

        Reflect(layout);
    }

    private bool IsFilled(int position, Brush own, Color? color, out Brush paint)
    {
        // Of the effects that give it a brush or a color, the last does; the quads draw a letter in one color.
        for (var i = _fills.Length - 1; i >= 0 && position >= 0; i--)
        {
            if (position >= _fills[i].Start && position < _fills[i].End)
            {
                paint = _fills[i].Paint;
                return paint != null;
            }
        }

        paint = own;
        return own != null || color == null && _fillsText;
    }

    private void Tinge(TextLayout layout)
    {
        foreach (var word in layout.GetTextData())
        {
            var own = word.Attributes?.Paint as Brush;
            if (word.PositionInString < 0 || !IsColorGlyph(word) || !InWindow(word, layout) ||
                !IsFilled(word.PositionInString, own, word.Attributes?.Foreground, out var paint))
            {
                continue;
            }

            var cell = new Rect(_area.X + word.Rect.X, _area.Y + word.Rect.Y, word.Rect.Width, word.Rect.Height);
            var box = paint == null ? _textBox : _boxes.GetValueOrDefault(paint);
            _tints.Add(new Tint(word.PositionInString, paint, box ?? cell,
                new Vector2<double>(cell.X + cell.Width / 2, cell.Y + cell.Height / 2)));
        }
    }

    /// <summary>Draws the letters' reflections, under all else of the text, where the transform puts it.</summary>
    public void DrawReflections(IDrawingSession session, Brush foreground, Matrix4x4F transform)
    {
        foreach (var reflected in _reflected)
        {
            session.PushGroup(new DrawingGroupOptions { Mask = reflected.Fade, MaskTransform = transform });
            reflected.Letters.Draw(session, foreground, reflected.Mirror * transform, null);
            session.PopGroup();
        }
    }

    /// <summary>Draws the letters where the transform, or the placement if there is one, puts the text.</summary>
    public void Draw(IDrawingSession session, Brush foreground, IReadOnlyList<GlyphEffect> effects,
        Matrix4x4F transform, Placement placement)
    {
        Stir(effects);
        foreach (var letters in _still)
        {
            letters.Draw(session, foreground, transform, placement);
        }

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

    private PaintedLetters LettersOf(Brush paint, List<TextGlyph> glyphs)
    {
        var lines = new List<PlacedLine>();
        var made = new List<LineShape>();
        foreach (var line in glyphs.GroupBy(glyph => glyph.Word.LineIndex))
        {
            List<TextGlyph> letters = [.. line];
            var shape = new LineShape(letters);
            if (_shapes.TryGetValue(shape, out var same) || _shapesBefore.TryGetValue(shape, out same))
            {
                shape = same;
            }
            else
            {
                shape.Trace();
                made.Add(shape);
            }

            _shapes.Add(shape);
            lines.Add(new PlacedLine(shape, letters[0].Place.M31, letters[0].Place.M32));
        }

        Cut(made);
        return new PaintedLetters(paint, BoxOf(paint), glyphs, lines);
    }

    private static void Cut(List<LineShape> shapes)
    {
        if (shapes.Count > 1 && Environment.ProcessorCount > 1)
        {
            Parallel.ForEach(shapes, () => new CurveTileBuffers(), (shape, _, buffers) =>
            {
                shape.Cut(buffers);
                return buffers;
            }, _ => { });
            return;
        }

        foreach (var shape in shapes)
        {
            shape.Cut(null);
        }
    }

    private void Stir(IReadOnlyList<GlyphEffect> effects)
    {
        var stirred = new bool[_letters.Count];
        foreach (var effect in (effects ?? []).Where(Moves))
        {
            for (var at = 0; at < stirred.Length; at++)
            {
                stirred[at] |= Reaches(effect, _letters[at].Position);
            }
        }

        if (_stirred != null && _stirred.AsSpan().SequenceEqual(stirred))
        {
            return;
        }

        _stirred = stirred;
        _still.Clear();
        var still = _letters.Where((_, at) => !stirred[at]).Select(letter => letter.Glyph);
        foreach (var letters in still.GroupBy(glyph => (object)glyph.Paint, ReferenceEqualityComparer.Instance))
        {
            _still.Add(LettersOf((Brush)letters.Key, [.. letters]));
        }
    }

    private void DrawMoved(IDrawingSession session, int at, Brush foreground, IReadOnlyList<GlyphEffect> effects,
        Matrix4x4F transform)
    {
        var letter = _letters[at];

        // The brush goes with the letter: its outline and the brush's box stay where the layout has them, one matrix
        // moves both.
        var toLayout = Matrix4x4.CreateTranslation<float>(-_area.X, -_area.Y, 0);
        var toElement = Matrix4x4.CreateTranslation<float>(_area.X, _area.Y, 0);
        var move = Matrix4x4F.Identity;
        GlyphClip? clip = null;
        foreach (var effect in effects)
        {
            if (!Reaches(effect, letter.Position))
            {
                continue;
            }

            move *= MatrixOf(effect, letter.Glyph.Word.Rect);
            clip = effect.Clip ?? clip;
        }

        if (!_moved.TryGetValue(at, out var alone))
        {
            _moved[at] = alone = LettersOf(letter.Glyph.Paint, [letter.Glyph]);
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

        alone.Draw(session, foreground, toLayout * move * toElement * transform, null);
        if (clip != null)
        {
            session.PopGroup();
        }
    }

    private static bool Moves(GlyphEffect effect) =>
        !effect.Transform.IsIdentity || effect.Shift != default || effect.Clip != null;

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

    private void Reflect(TextLayout layout)
    {
        if (layout.WritingMode != WritingMode.Horizontal)
        {
            return;
        }

        // Mirrored below its line's bottom, or its own where it reaches lower - a drop cap does - and fading away from
        // it, as the quads of one color are.
        var glyphs = _letters.Select(letter => letter.Glyph).Where(glyph => !glyph.Word.Sideways);
        var mirrored = glyphs.GroupBy(glyph =>
        {
            var line = layout.GetLine(glyph.Word.LineIndex);
            return (Bottom: Math.Max(glyph.Word.Rect.Bottom, line.Top + line.Height), glyph.Paint,
                Look: glyph.Word.Attributes?.Reflection ?? layout.GlyphReflection);
        });
        foreach (var letters in mirrored)
        {
            var (bottom, paint, look) = letters.Key;
            if (look is not { Opacity: > 0, Size: > 0 } || !double.IsFinite(look.Distance) ||
                TextOutlines.InkOf([.. letters], paint) is not { } ink)
            {
                continue;
            }

            var axis = _area.Y + bottom + Math.Max(0, look.Distance);
            var mirror = Matrix4x4F.Identity;
            mirror.M22 = -1;
            mirror.M42 = (float)(2 * axis);
            _reflected.Add(new Reflected(LettersOf(paint, [.. letters]), mirror,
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
