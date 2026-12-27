using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls.Panels;

/// <summary>A line of children where each says how long it is, how much of that it gives up, and in what turn.</summary>
public class FlexPanel : Panel
{
    public static readonly AdamantiumProperty OrientationProperty = AdamantiumProperty.Register(nameof(Orientation),
        typeof(Orientation), typeof(FlexPanel),
        new PropertyMetadata(Orientation.Horizontal,
            PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange));

    /// <summary>The gap between two children; a collapsed one takes none.</summary>
    public static readonly AdamantiumProperty SpacingProperty = AdamantiumProperty.Register(nameof(Spacing),
        typeof(double), typeof(FlexPanel),
        new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange));

    /// <summary>The length a child asks for, whatever it holds. NaN (default) means its own size.</summary>
    public static readonly AdamantiumProperty BasisProperty = AdamantiumProperty.RegisterAttached("Basis",
        typeof(double), typeof(UIComponent), OfChild(double.NaN));

    /// <summary>How short a child may become in a line too short for all. NaN (default) means it gives up nothing.</summary>
    public static readonly AdamantiumProperty MinLengthProperty = AdamantiumProperty.RegisterAttached("MinLength",
        typeof(double), typeof(UIComponent), OfChild(double.NaN));

    /// <summary>Whose length goes first: the lowest, of the same priority the one written later.</summary>
    public static readonly AdamantiumProperty ShrinkPriorityProperty = AdamantiumProperty.RegisterAttached(
        "ShrinkPriority", typeof(int), typeof(UIComponent), OfChild(0));

    /// <summary>A child's share of the length left over; 0 (default) takes none.</summary>
    public static readonly AdamantiumProperty GrowProperty = AdamantiumProperty.RegisterAttached("Grow",
        typeof(double), typeof(UIComponent), OfChild(0.0));

    private readonly List<FlexItem> _line = [];
    private readonly List<FlexItem> _yielding = [];

    public Orientation Orientation
    {
        get => GetValue<Orientation>(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public double Spacing
    {
        get => GetValue<double>(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public static double GetBasis(IAdamantiumComponent element) => element.GetValue<double>(BasisProperty);

    public static void SetBasis(IAdamantiumComponent element, double value) => element.SetValue(BasisProperty, value);

    public static double GetMinLength(IAdamantiumComponent element) => element.GetValue<double>(MinLengthProperty);

    public static void SetMinLength(IAdamantiumComponent element, double value) => element.SetValue(MinLengthProperty, value);

    public static int GetShrinkPriority(IAdamantiumComponent element) => element.GetValue<int>(ShrinkPriorityProperty);

    public static void SetShrinkPriority(IAdamantiumComponent element, int value) => element.SetValue(ShrinkPriorityProperty, value);

    public static double GetGrow(IAdamantiumComponent element) => element.GetValue<double>(GrowProperty);

    public static void SetGrow(IAdamantiumComponent element, double value) => element.SetValue(GrowProperty, value);

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        _line.Clear();
        var across = Across(availableSize);
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            var basis = GetBasis(child);
            if (double.IsNaN(basis))
            {
                child.Measure(SizeOf(double.PositiveInfinity, across));
                basis = Along(child.DesiredSize);
            }

            _line.Add(new FlexItem(child, _line.Count, Math.Max(0, basis), GetMinLength(child), GetShrinkPriority(child),
                Math.Max(0, GetGrow(child))));
        }

        // What the line takes before any child grows: a panel asks for no more than its children do.
        var asked = Share(Along(availableSize));
        double thickness = 0;
        foreach (var item in _line)
        {
            item.Element.Measure(SizeOf(item.Length, across));
            thickness = Math.Max(thickness, Across(item.Element.DesiredSize));
        }

        return SizeOf(asked, thickness);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        Share(Along(finalSize));
        var across = Across(finalSize);
        double at = 0;
        foreach (var item in _line)
        {
            item.Element.Arrange(Orientation == Orientation.Horizontal
                ? new Rect(at, 0, item.Length, across)
                : new Rect(0, at, across, item.Length));
            at += item.Length + Spacing;
        }

        return finalSize;
    }

    private double Share(double space)
    {
        var taken = Spacing * Math.Max(0, _line.Count - 1);
        double shares = 0;
        foreach (var item in _line)
        {
            item.Length = item.Basis;
            taken += item.Basis;
            shares += item.Grow;
        }

        if (taken > space)
        {
            return taken - Yield(taken - space);
        }

        if (shares > 0 && !double.IsInfinity(space))
        {
            foreach (var item in _line)
            {
                item.Length += (space - taken) * item.Grow / shares;
            }
        }

        return taken;
    }

    private double Yield(double over)
    {
        _yielding.Clear();
        foreach (var item in _line)
        {
            if (item.MinLength < item.Basis)
            {
                _yielding.Add(item);
            }
        }

        _yielding.Sort(static (a, b) =>
            a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : b.Index.CompareTo(a.Index));
        double given = 0;
        foreach (var item in _yielding)
        {
            var part = Math.Min(over - given, item.Basis - Math.Max(0, item.MinLength));
            item.Length -= part;
            given += part;
        }

        return given;
    }

    private double Along(Size<double> size) => Orientation == Orientation.Horizontal ? size.Width : size.Height;

    private double Across(Size<double> size) => Orientation == Orientation.Horizontal ? size.Height : size.Width;

    private Size<double> SizeOf(double along, double across) => Orientation == Orientation.Horizontal
        ? new Size<double>(along, across)
        : new Size<double>(across, along);

    private static PropertyMetadata OfChild(object value) => new(value,
        PropertyMetadataOptions.AffectsParentMeasure | PropertyMetadataOptions.AffectsParentArrange);
}
