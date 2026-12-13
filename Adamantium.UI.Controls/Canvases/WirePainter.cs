using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>Draws a wire's curve as ink, not geometry, which would fill the geometry cache on every drag frame. One per wire
/// drawer, since brushes and buffers are held by reference until the frame draws. A broken line is one ink per piece.
/// </summary>
internal sealed class WirePainter
{
    // Enough that a curve reads as a curve rather than as a chain of chords at any zoom a wire is looked at: the
    // longest a wire ever is on screen is a viewport, and two dozen chords over that is well under a pixel of error.
    private const int Steps = 24;

    // A dash and the gap after it, in thicknesses; a dot is a piece of no length, which ink draws as a round dot.
    private const double DashOn = 4;
    private const double DashPeriod = 7;
    private const double DotPeriod = 2.5;

    // So a long wire zoomed far in does not turn into thousands of draws: past this its pattern is stretched.
    private const int MostPieces = 256;

    private readonly List<InkBrush> _inks = new();
    private readonly List<Vector2F[]> _buffers = new();
    private readonly Vector2F[] _curve = new Vector2F[Steps + 1];
    private readonly double[] _lengths = new double[Steps + 1];

    public void Draw(CanvasDrawing drawing, Vector2<double> from, Vector2<double> to, Brush stroke, double thickness,
        CanvasWireDash dash)
    {
        ConnectionItem.Bend(from, to, out var first, out var second);
        Draw(drawing, from, first, second, to, stroke, thickness, dash);
    }

    /// <summary>...along a curve whose bend is already decided - what a wire that has been ROUTED round the nodes in
    /// its way hands over, having worked out where to go. All the points in world units.</summary>
    public void Draw(CanvasDrawing drawing, Vector2<double> from, Vector2<double> first, Vector2<double> second,
        Vector2<double> to, Brush stroke, double thickness, CanvasWireDash dash)
    {
        if (drawing == null || Ink(stroke) is not { } color || thickness <= 0) return;

        for (var step = 0; step <= Steps; step++)
        {
            var at = drawing.Local(ConnectionItem.Along(from, first, second, to, step / (double)Steps));

            _curve[step] = new Vector2F((float)at.X, (float)at.Y);
            _lengths[step] = step == 0 ? 0 : _lengths[step - 1] + Distance(_curve[step - 1], _curve[step]);
        }

        if (dash == CanvasWireDash.Solid)
        {
            Piece(drawing, 0, 0, _lengths[Steps], color, thickness);
            return;
        }

        var total = _lengths[Steps];
        var on = dash == CanvasWireDash.Dashed ? DashOn * thickness : 0;
        var period = (dash == CanvasWireDash.Dashed ? DashPeriod : DotPeriod) * thickness;

        if (total / period > MostPieces)
        {
            var stretch = total / period / MostPieces;
            on *= stretch;
            period *= stretch;
        }

        var piece = 0;

        // A dash starting right at the end would be a lone dot there; a dot is meant to be one.
        for (var start = 0.0; on > 0 ? start < total : start <= total; start += period)
        {
            Piece(drawing, piece++, start, Math.Min(start + on, total), color, thickness);
        }
    }

    // The one color a wire is drawn in: ink takes no gradient, so a gradient's wire wears its first stop.
    private static Color? Ink(Brush stroke) => stroke switch
    {
        SolidColorBrush solid => solid.Color,
        GradientBrush { GradientStops.Count: > 0 } gradient => gradient.GradientStops[0].Color,
        _ => null
    };

    // One unbroken stretch of the curve, from one distance along it to another, as its own ink.
    private void Piece(CanvasDrawing drawing, int index, double start, double end, Color color, double thickness)
    {
        while (_inks.Count <= index)
        {
            _inks.Add(new InkBrush());
            _buffers.Add(new Vector2F[Steps + 3]);
        }

        var ink = _inks[index];
        var points = _buffers[index];
        var count = 0;

        points[count++] = At(start);

        for (var step = 1; step < Steps && end > start; step++)
        {
            if (_lengths[step] > start && _lengths[step] < end) points[count++] = _curve[step];
        }

        if (end > start) points[count++] = At(end);

        var lowX = Double.MaxValue;
        var lowY = Double.MaxValue;
        var highX = Double.MinValue;
        var highY = Double.MinValue;

        for (var i = 0; i < count; i++)
        {
            lowX = Math.Min(lowX, points[i].X);
            lowY = Math.Min(lowY, points[i].Y);
            highX = Math.Max(highX, points[i].X);
            highY = Math.Max(highY, points[i].Y);
        }

        ink.Points = points;
        ink.Count = count;
        ink.Color = color;
        ink.Thickness = thickness;

        // Never thinner than a pixel: a wire zoomed out should thin to a hair, not disappear.
        ink.MinimumDeviceThickness = CanvasDrawing.Hairline;

        // The CONTENTS of the borrowed array just changed and its reference did not, so the paint has to be told - see
        // InkBrush.Revision. Without it the wire stays baked wherever it first was.
        ink.Revision++;

        // The rectangle is the piece's own box: what the record measures overlap and clipping by. The pass places the
        // curve from the points rather than from it.
        var half = thickness / 2;

        drawing.Session.DrawRectangle(ink, new Rect(lowX - half, lowY - half,
            highX - lowX + 2 * half, highY - lowY + 2 * half), CornerRadius.Empty, null, drawing.Placement);
    }

    // The point that far along the curve.
    private Vector2F At(double distance)
    {
        for (var step = 1; step <= Steps; step++)
        {
            if (_lengths[step] < distance && step < Steps) continue;

            var span = _lengths[step] - _lengths[step - 1];
            var share = span > 0 ? (float)Math.Clamp((distance - _lengths[step - 1]) / span, 0, 1) : 0f;

            return _curve[step - 1] + (_curve[step] - _curve[step - 1]) * share;
        }

        return _curve[0];
    }

    private static double Distance(Vector2F a, Vector2F b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;

        return Math.Sqrt(dx * dx + dy * dy);
    }
}
