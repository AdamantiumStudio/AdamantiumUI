using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Shapes;

public class BezierLine : BezierCurveBase
{
    public BezierLine()
    {
    }
    
    public static readonly AdamantiumProperty BezierTypeProperty = AdamantiumProperty.Register(nameof(BezierType),
        typeof(BezierType), typeof(BezierLine),
        new PropertyMetadata(BezierType.Quadratic,
            PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty ControlPoint1Property = AdamantiumProperty.Register(nameof(ControlPoint1),
        typeof(Vector2<double>), typeof(BezierLine),
        new PropertyMetadata(default(Vector2<double>), PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty ControlPoint2Property = AdamantiumProperty.Register(nameof(ControlPoint2),
        typeof(Vector2<double>), typeof(BezierLine),
        new PropertyMetadata(default(Vector2<double>), PropertyMetadataOptions.AffectsMeasure));

    public BezierType BezierType
    {
        get => GetValue<BezierType>(BezierTypeProperty);
        set => SetValue(BezierTypeProperty, value);
    }
        
    public Vector2<double> ControlPoint1
    {
        get => GetValue<Vector2<double>>(ControlPoint1Property);
        set => SetValue(ControlPoint1Property, value);
    }
        
    public Vector2<double> ControlPoint2
    {
        get => GetValue<Vector2<double>>(ControlPoint2Property);
        set => SetValue(ControlPoint2Property, value);
    }

    protected override void AppendCurve(int steps, List<Vector2<double>> points)
    {
        if (BezierType == BezierType.Cubic)
        {
            MathHelper.Curves.AppendCubicBezier(StartPoint, ControlPoint1, ControlPoint2, EndPoint, steps, points);
        }
        else
        {
            MathHelper.Curves.AppendQuadraticBezier(StartPoint, ControlPoint1, EndPoint, steps, points);
        }
    }
}
