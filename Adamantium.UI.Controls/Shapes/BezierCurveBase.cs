using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Shapes;

public abstract class BezierCurveBase : CurveBase
{
    protected BezierCurveBase()
    {
    }

    public static readonly AdamantiumProperty StartPointProperty =
        AdamantiumProperty.Register(nameof(StartPoint), typeof(Vector2<double>), typeof(BezierCurveBase),
            new PropertyMetadata(Vector2<double>.Zero, PropertyMetadataOptions.AffectsMeasure));
    
    public static readonly AdamantiumProperty EndPointProperty =
        AdamantiumProperty.Register(nameof(EndPoint), typeof(Vector2<double>), typeof(BezierCurveBase),
            new PropertyMetadata(Vector2<double>.Zero, PropertyMetadataOptions.AffectsMeasure));
    
    public Vector2<double> StartPoint
    {
        get => GetValue<Vector2<double>>(StartPointProperty); 
        set => SetValue(StartPointProperty, value);
    }
    
    public Vector2<double> EndPoint
    {
        get => GetValue<Vector2<double>>(EndPointProperty); 
        set => SetValue(EndPointProperty, value);
    }

    /// <summary>Adds the curve's points, close to each other, from its start to its end.</summary>
    protected abstract void AppendCurve(List<Vector2<double>> points);

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var points = Trace();
        return MeasureStrokedGeometry(Rect.FromPoints(points), availableSize, [(points, false)]);
    }

    protected override void OnRender(IDrawingContext context)
    {
        var points = Trace();
        var geometry = new StreamGeometry();
        geometry.Open().BeginFigure(points[0], false, false).PolylineLineTo(points[1..], true);
        DrawOwnStretched(context.ForControl(this), Fill, geometry, GetPen());
    }

    private Vector2<double>[] Trace()
    {
        var points = new List<Vector2<double>>();
        AppendCurve(points);
        return ResampledEvenly(points, Samples);
    }
}
