using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>WHAT a node, a socket or a frame of a graph is painted with, as a value: one color, or colors along a line.
/// <para>An application's nodes and catalogs keep this and never a brush. A brush is a live object of the screen; the
/// graph makes one from this for each thing it paints, so nothing the application holds is touched by a repaint, and a
/// file writes it as plain data.</para>
/// <para>A color is a paint: <c>Accent = Colors.Red</c> gives one of a single stop.</para></summary>
public sealed class CanvasPaint : IEquatable<CanvasPaint>
{
    // How far apart two angles may be and still be one paint: an angle turned into a brush and read back is not always
    // the same double.
    private const double SameAngle = 1e-6;

    public CanvasPaint(IReadOnlyList<CanvasPaintStop> stops, double angle = 0)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Count == 0) throw new ArgumentException("A paint has at least one color.", nameof(stops));

        Stops = stops.ToArray();
        Angle = angle;
    }

    /// <summary>Its colors, in the order they were given. One stop is a plain color.</summary>
    public IReadOnlyList<CanvasPaintStop> Stops { get; }

    /// <summary>Which way the colors run, in degrees: 0 is left to right, 90 top to bottom.</summary>
    public double Angle { get; }

    /// <summary>The color it starts with - all of it when it is plain. A wire is drawn in one color, and it is this one.
    /// </summary>
    public Color First => Stops[0].Color;

    public static implicit operator CanvasPaint(Color color) => new([new CanvasPaintStop(color, 0)]);

    /// <summary>A NEW brush for one thing to wear: plain for one stop, a linear gradient for more.</summary>
    internal Brush MakeBrush()
    {
        if (Stops.Count == 1) return new SolidColorBrush(First);

        var radians = Angle * Math.PI / 180;
        var half = new Vector2<double>(Math.Cos(radians) / 2, Math.Sin(radians) / 2);

        return new LinearGradientBrush(new GradientStopCollection(Stops.Select(stop => new GradientStop(stop.Color, stop.Offset))))
        {
            StartPoint = new Vector2<double>(0.5 - half.X, 0.5 - half.Y),
            EndPoint = new Vector2<double>(0.5 + half.X, 0.5 + half.Y)
        };
    }

    /// <summary>What a brush on the plane paints, as a paint - a plain color or a linear gradient. Null for anything a
    /// paint cannot say.</summary>
    internal static CanvasPaint From(Brush brush) => brush switch
    {
        SolidColorBrush solid => solid.Color,
        LinearGradientBrush { GradientStops.Count: > 0 } linear => new CanvasPaint(
            linear.GradientStops.Select(stop => new CanvasPaintStop(stop.Color, stop.Offset)).ToArray(),
            Math.Atan2(linear.EndPoint.Y - linear.StartPoint.Y, linear.EndPoint.X - linear.StartPoint.X) * 180 / Math.PI),
        _ => null
    };

    public bool Equals(CanvasPaint other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (!Stops.SequenceEqual(other.Stops)) return false;

        // A plain color has no direction.
        return Stops.Count == 1 || Math.Abs(Turned(Angle) - Turned(other.Angle)) < SameAngle;
    }

    public override bool Equals(object obj) => obj is CanvasPaint other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Stops.Count, First);

    public static bool operator ==(CanvasPaint left, CanvasPaint right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(CanvasPaint left, CanvasPaint right) => !(left == right);

    public override string ToString() => Stops.Count == 1 ? First.ToString() : $"{string.Join(" > ", Stops.Select(stop => stop.Color))} @ {Angle}°";

    // An angle within one turn, so 270 and -90 are one direction.
    private static double Turned(double angle) => ((angle % 360) + 360) % 360;
}
