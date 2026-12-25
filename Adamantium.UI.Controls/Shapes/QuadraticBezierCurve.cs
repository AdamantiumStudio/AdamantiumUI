using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Shapes;

public class QuadraticBezierCurve : BezierCurveBase
{
    public QuadraticBezierCurve()
    {

    }

    public static readonly AdamantiumProperty ControlPointProperty =
        AdamantiumProperty.Register(nameof(ControlPoint), typeof(Vector2<double>), typeof(QuadraticBezierCurve),
            new PropertyMetadata(Vector2<double>.Zero, PropertyMetadataOptions.AffectsMeasure));
    
    public Vector2<double> ControlPoint
    {
        get => GetValue<Vector2<double>>(ControlPointProperty); 
        set => SetValue(ControlPointProperty, value);
    }
    
    protected override void AppendCurve(int steps, List<Vector2<double>> points) =>
        MathHelper.Curves.AppendQuadraticBezier(StartPoint, ControlPoint, EndPoint, steps, points);
}
