using System;
using System.Collections.Generic;
using Adamantium.Fonts;
using Adamantium.UI.Core.Graphics.Vector;
using Adamantium.UI.Core.Media.Curves;

namespace Adamantium.UI.Rendering;

// The outlines of a line's letters from the pen of its first: equal to any line of the same letters set the same way,
// wherever it stands and whatever fills it, so a line that moves, or a brush that changes, makes none anew.
internal sealed class LineShape : IEquatable<LineShape>
{
    private const int Decimals = 3;

    private readonly TextGlyph[] _glyphs;
    private readonly Mark[] _marks;
    private readonly int _hash;

    private readonly record struct Mark(IFont Font, uint Index, double Thickening, double M11, double M12, double M21,
        double M22, double X, double Y);

    public LineShape(IReadOnlyList<TextGlyph> glyphs)
    {
        var origin = glyphs[0].Place;
        _glyphs = new TextGlyph[glyphs.Count];
        _marks = new Mark[glyphs.Count];
        var hash = new HashCode();
        for (var at = 0; at < _glyphs.Length; at++)
        {
            var glyph = glyphs[at];
            var place = glyph.Place;
            place.M31 -= origin.M31;
            place.M32 -= origin.M32;
            _glyphs[at] = glyph with { Place = place, Color = null, Paint = null };
            _marks[at] = new Mark(glyph.Font, glyph.Index, glyph.Thickening, place.M11, place.M12, place.M21, place.M22,
                Math.Round(place.M31, Decimals), Math.Round(place.M32, Decimals));
            hash.Add(_marks[at]);
        }

        _hash = hash.ToHashCode();
    }

    public IReadOnlyList<TextOutline> Outlines { get; private set; }

    /// <summary>Traces the letters into outlines; the fonts are read, so on the thread that lays text out.</summary>
    public void Trace() => Outlines = TextOutlines.Of(_glyphs);

    /// <summary>Makes what the GPU fills the outlines from, on any thread.</summary>
    public void Cut(CurveTileBuffers buffers)
    {
        foreach (var outline in Outlines)
        {
            _ = outline.Outline.CurvesForDrawing.FillMadeOn(buffers);
        }
    }

    public bool Equals(LineShape other) =>
        other != null && _hash == other._hash && _marks.AsSpan().SequenceEqual(other._marks);

    public override bool Equals(object obj) => Equals(obj as LineShape);

    public override int GetHashCode() => _hash;
}
