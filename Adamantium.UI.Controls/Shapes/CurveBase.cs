using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Shapes;

/// <summary>Common base for the sampled curve shapes (Bézier, B-spline, NURBS, poly-line). Owns <see cref="Samples"/> -
/// the number of points the curve is flattened into, spaced EVENLY by arc length: as many as it takes to look smooth, or
/// as many as asked for.</summary>
public abstract class CurveBase : Shape
{
    private const int DenseSteps = 256;
    private const int MostDenseSteps = 8192;
    private const double MostError = 0.05;
    private const double LeastSpacing = 0.5;
    private const int LeastSamples = 32;
    private const double LeastStep = 1e-3;

    /// <summary>Number of points the curve is flattened into (spaced evenly by arc length). 0, the default, takes as
    /// many as its size on screen and its bends need; 1 or 2 is a straight chord end to end.</summary>
    public static readonly AdamantiumProperty SamplesProperty =
        AdamantiumProperty.Register(nameof(Samples), typeof(uint), typeof(CurveBase),
            new PropertyMetadata(0u, PropertyMetadataOptions.AffectsMeasure));

    public uint Samples
    {
        get => GetValue<uint>(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    /// <summary>The curve as it is drawn, <paramref name="append"/> adding its points for a number of steps of its
    /// parameter, close to each other, from its start to its end.</summary>
    protected Vector2<double>[] Flattened(Action<int, List<Vector2<double>>> append)
    {
        var dense = new List<Vector2<double>>();
        append(DenseSteps, dense);
        if (Samples > 0)
        {
            return ResampledEvenly(dense, Samples);
        }

        var samples = SmoothSamples(dense);
        if (samples * 4 > DenseSteps)
        {
            dense.Clear();
            append(Math.Min(samples * 4, MostDenseSteps), dense);
        }

        return ResampledEvenly(dense, (uint)samples);
    }

    private int SmoothSamples(List<Vector2<double>> points)
    {
        // A chord of a bend stands off it by s²/8r, and the outer edge of a thick line by more: short enough at the
        // sharpest bend, no corner between two chords is seen. A bend has a few to spare for a zoom, which draws nothing
        // again.
        var length = 0.0;
        var sharpest = 0.0;
        var half = StrokeThickness / 2;
        var last = points[0];
        var before = Vector2<double>.Zero;
        foreach (var point in points)
        {
            var after = point - last;
            var step = after.Length();
            if (step < LeastStep)
            {
                continue;
            }

            if (length > 0)
            {
                var turn = Math.Abs(Math.Atan2(before.X * after.Y - before.Y * after.X,
                    before.X * after.X + before.Y * after.Y));
                var bend = turn / ((before.Length() + step) / 2);
                sharpest = Math.Max(sharpest, bend * (1 + bend * half));
            }

            length += step;
            before = after;
            last = point;
        }

        var scale = this.PixelsPerUnit();
        var spacing = sharpest > 0 ? Math.Sqrt(8 * MostError / (scale * sharpest)) : length;
        spacing = Math.Max(spacing, LeastSpacing / scale);
        return (int)Math.Clamp(Math.Ceiling(length / spacing) + 1, sharpest > 0 ? LeastSamples : 2, MostDenseSteps / 4);
    }
}
