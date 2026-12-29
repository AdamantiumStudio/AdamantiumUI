using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Drawings;
using TextOutline = Adamantium.UI.Core.Graphics.Vector.TextOutline;

namespace Adamantium.UI.Rendering;

// The letters one brush fills together - a run's own, or the text's - drawn line by line, or by one outline of them all
// where the brush or a placement asks for that.
internal sealed class PaintedLetters
{
    private readonly Brush _paint;
    private readonly Rect? _box;
    private readonly List<TextGlyph> _glyphs;
    private readonly List<Line> _lines = [];
    private List<TextOutline> _whole;

    private readonly record struct Line(List<TextOutline> Outlines, Matrix4x4F Place);

    /// <summary>The letters in a paint, null for the text's, spanning a box; their lines made already.</summary>
    public PaintedLetters(Brush paint, Rect? box, List<TextGlyph> glyphs, IReadOnlyList<PlacedLine> lines)
    {
        _paint = paint;
        _box = box;
        _glyphs = glyphs;
        foreach (var (shape, x, y) in lines)
        {
            // The brush's box as it lies about the line's own origin.
            Rect? own = box is { } whole ? new Rect(whole.X - x, whole.Y - y, whole.Width, whole.Height) : null;
            var outlines = new List<TextOutline>(shape.Outlines.Count);
            foreach (var outline in shape.Outlines)
            {
                outlines.Add(outline with { Outline = new CurveGeometry(outline.Outline.CurvesForDrawing, own) });
            }

            _lines.Add(new Line(outlines, Matrix4x4.CreateTranslation<float>((float)x, (float)y, 0)));
        }
    }

    /// <summary>Draws them where the transform, or the placement if there is one, puts the text.</summary>
    public void Draw(IDrawingSession session, Brush foreground, Matrix4x4F transform, Placement placement)
    {
        var brush = _paint ?? foreground;
        if (!brush.IsVisible())
        {
            return;
        }

        // A placement moves what it was given with, so lines with places of their own cannot take one; a tile's picture
        // and a material's background are made once a shape.
        if (placement == null && brush is GradientBrush or PatternBrush or NoiseBrush)
        {
            foreach (var line in _lines)
            {
                Fill(session, line.Outlines, brush, line.Place * transform, null);
            }

            return;
        }

        _whole ??= TextOutlines.Of(_glyphs, _box);
        Fill(session, _whole, brush, transform, placement);
    }

    private static void Fill(IDrawingSession session, List<TextOutline> outlines, Brush brush, Matrix4x4F transform,
        Placement placement)
    {
        TextOutlines.Draw(session, outlines, brush, fill => fill.IsVisible(), (fill, thickener, outline) =>
        {
            if (!FillsShapes(fill))
            {
                FillThrough(session, fill, outline, thickener, transform, placement);
            }
            else if (placement != null)
            {
                session.DrawGeometry(fill, outline, thickener, placement);
            }
            else
            {
                session.DrawGeometry(fill, outline, thickener, transform);
            }
        });
    }

    private static bool FillsShapes(Brush brush) =>
        brush is SolidColorBrush or GradientBrush or PatternBrush or NoiseBrush or TileBrush or MaterialBrush;

    private static void FillThrough(IDrawingSession session, Brush brush, Geometry outline, Pen thickener,
        Matrix4x4F transform, Placement placement)
    {
        // A brush that fills rectangles alone, or a fractal, which zooms deep there alone: its rectangle, seen through
        // the letters.
        session.PushGroup(placement != null
            ? new DrawingGroupOptions { Clip = outline, ClipPlacement = placement }
            : thickener != null
                ? new DrawingGroupOptions { Mask = Thickened(outline, thickener), MaskTransform = transform }
                : new DrawingGroupOptions { Clip = outline, ClipTransform = transform });
        session.DrawRectangle(brush, outline.Bounds, CornerRadius.Empty, null,
            placement ?? new Placement { Matrix = transform });
        session.PopGroup();
    }

    private static GeometryDrawing Thickened(Geometry outline, Pen thickener) => new()
    {
        Geometry = outline,
        Brush = Brushes.White,
        Pen = new Pen(Brushes.White, thickener.Thickness, penLineJoin: PenLineJoin.Round),
    };
}
