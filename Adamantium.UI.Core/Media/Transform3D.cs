using System;
using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

/// <summary>A transform that also moves its element in depth: a tree of controls standing in a 3D scene is put at the
/// scene's depth by it, so what the scene drew nearer hides it; and turns it in depth, so it stands turned in the scene.
/// </summary>
public class Transform3D : Transform
{
    public static readonly AdamantiumProperty TranslateZProperty = AdamantiumProperty.Register(nameof(TranslateZ),
        typeof(Double), typeof(Transform3D), new PropertyMetadata(default(Double), TransformPropertyChangedCallback));

    public static readonly AdamantiumProperty TurnProperty = AdamantiumProperty.Register(nameof(Turn),
        typeof(Matrix4x4<double>), typeof(Transform3D),
        new PropertyMetadata(Matrix4x4<double>.Identity, TransformPropertyChangedCallback));

    /// <summary>The move in depth, in the units the projection it is drawn through gives depth.</summary>
    public Double TranslateZ
    {
        get => GetValue<Double>(TranslateZProperty);
        set => SetValue(TranslateZProperty, value);
    }

    /// <summary>How the element is turned in depth, in its own space, before it is moved: identity for none.</summary>
    public Matrix4x4<double> Turn
    {
        get => GetValue<Matrix4x4<double>>(TurnProperty);
        set => SetValue(TurnProperty, value);
    }

    private protected override void AddValues(ref TransformValues values)
    {
        values.TranslateZ = TranslateZ;
        var turn = Turn;
        if (!turn.IsIdentity)
        {
            values.Matrix = turn;
        }
    }
}
