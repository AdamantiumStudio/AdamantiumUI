using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls;

/// <summary>Lays its children out round its middle: each at an angle, clockwise from the top in degrees, and a radius,
/// as a share of the half of its shorter side. A child stands centered on its point, hangs from the middle as a hand,
/// or fills the disc of its radius, as its <see cref="AnchorProperty"/> says.</summary>
public class RadialPanel : Panel
{
    /// <summary>The angle a child stands at, clockwise from the top, in degrees.</summary>
    public static readonly AdamantiumProperty AngleProperty = AdamantiumProperty.RegisterAttached("Angle",
        typeof(double), typeof(UIComponent), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsParentArrange));

    /// <summary>How far out a child stands, as a share of the panel's radius: 0 in the middle, 1 on its edge.</summary>
    public static readonly AdamantiumProperty RadiusProperty = AdamantiumProperty.RegisterAttached("Radius",
        typeof(double), typeof(UIComponent), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsParentArrange));

    /// <summary>How a child stands at its place.</summary>
    public static readonly AdamantiumProperty AnchorProperty = AdamantiumProperty.RegisterAttached("Anchor",
        typeof(RadialAnchor), typeof(UIComponent),
        new PropertyMetadata(RadialAnchor.Center, PropertyMetadataOptions.AffectsParentArrange));

    public static double GetAngle(IAdamantiumComponent element) => element.GetValue<double>(AngleProperty);

    public static void SetAngle(IAdamantiumComponent element, double value) => element.SetValue(AngleProperty, value);

    public static double GetRadius(IAdamantiumComponent element) => element.GetValue<double>(RadiusProperty);

    public static void SetRadius(IAdamantiumComponent element, double value) => element.SetValue(RadiusProperty, value);

    public static RadialAnchor GetAnchor(IAdamantiumComponent element) => element.GetValue<RadialAnchor>(AnchorProperty);

    public static void SetAnchor(IAdamantiumComponent element, RadialAnchor value) =>
        element.SetValue(AnchorProperty, value);

    /// <summary>Adds <paramref name="child"/> at its place: the same as setting its angle, radius and anchor.</summary>
    public void Add(MeasurableUIComponent child, double degrees, double radius, RadialAnchor anchor = RadialAnchor.Center)
    {
        SetAngle(child, degrees);
        SetRadius(child, radius);
        SetAnchor(child, anchor);
        Children.Add(child);
    }

    /// <summary>Takes every child away.</summary>
    public void Clear() => Children.Clear();

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size<double>(double.PositiveInfinity, double.PositiveInfinity));
        }

        var side = Math.Min(availableSize.Width, availableSize.Height);
        return double.IsInfinity(side) ? Size<double>.Zero : new Size<double>(side, side);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var center = new Vector2<double>(finalSize.Width / 2, finalSize.Height / 2);
        var outer = Math.Min(finalSize.Width, finalSize.Height) / 2;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            var length = GetRadius(child) * outer;
            switch (GetAnchor(child))
            {
                case RadialAnchor.Hand:
                    child.Arrange(new Rect(center.X - size.Width / 2, center.Y - length, size.Width, length));
                    break;
                case RadialAnchor.Disc:
                    child.Arrange(new Rect(center.X - length, center.Y - length, 2 * length, 2 * length));
                    break;
                default:
                    var radians = GetAngle(child) * Math.PI / 180;
                    var x = center.X + length * Math.Sin(radians);
                    var y = center.Y - length * Math.Cos(radians);
                    child.Arrange(new Rect(x - size.Width / 2, y - size.Height / 2, size.Width, size.Height));
                    break;
            }
        }

        return finalSize;
    }
}
