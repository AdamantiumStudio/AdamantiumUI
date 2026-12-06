using System.Collections.Specialized;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Shapes;

public class Polygon : Shape
{
    public Polygon()
    {
        geometry = new StreamGeometry();
    }
        
    private StreamGeometry geometry { get; set; }
        
    public static readonly AdamantiumProperty PointsProperty = AdamantiumProperty.Register(nameof(Points),
        typeof(PointsCollection), typeof(Polygon),
        new PropertyMetadata(null,
            PropertyMetadataOptions.AffectsMeasure |
            PropertyMetadataOptions.AffectsArrange | PropertyMetadataOptions.AffectsRender, PointsChangedCallback));

    public static readonly AdamantiumProperty FillRuleProperty = AdamantiumProperty.Register(nameof(FillRule),
        typeof(FillRule), typeof(Polygon),
        new PropertyMetadata(FillRule.EvenOdd, PropertyMetadataOptions.AffectsRender));

    private static void PointsChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not Polygon polygon)
        {
            return;
        }

        polygon.Follow(PointsProperty, e.NewValue as INotifyCollectionChanged, polygon.PointsOnCollectionChanged);
        if (e.NewValue != null)
        {
            polygon.InvalidateMeasure();
        }
    }

    private  void PointsOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateMeasure();
    }

    public PointsCollection Points
    {
        get => GetValue<PointsCollection>(PointsProperty);
        set => SetValue(PointsProperty, value);
    }
        
    public FillRule FillRule
    {
        get => GetValue<FillRule>(FillRuleProperty);
        set => SetValue(FillRuleProperty, value);
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        // Too few points: nothing taken - and no fit kept of the points before.
        if (Points == null || Points.Count < 2) return MeasureStrokedGeometry(default, availableSize);
        return MeasureStrokedGeometry(Rect.FromPoints(Points), availableSize, [(Points.ToArray(), true)]);
    }

    protected override void OnRender(IDrawingContext context)
    {
        if (Points == null || Points.Count < 2) return;
        
        var streamContext = geometry.Open();
        streamContext.BeginFigure(Points[0], true, true).PolylineLineTo(Points.Skip(1), true);
        geometry.FillRule = FillRule;
        DrawOwnStretched(context.ForControl(this), Fill, geometry, GetPen());
    }
}