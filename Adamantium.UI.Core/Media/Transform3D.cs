using System;

namespace Adamantium.UI.Core.Media;

/// <summary>A transform that also moves its element in depth: a tree of controls standing in a 3D scene is put at the
/// scene's depth by it, so what the scene drew nearer hides it.</summary>
public class Transform3D : Transform
{
    public static readonly AdamantiumProperty TranslateZProperty = AdamantiumProperty.Register(nameof(TranslateZ),
        typeof(Double), typeof(Transform3D), new PropertyMetadata(default(Double), TransformPropertyChangedCallback));

    /// <summary>The move in depth, in the units the projection it is drawn through gives depth.</summary>
    public Double TranslateZ
    {
        get => GetValue<Double>(TranslateZProperty);
        set => SetValue(TranslateZProperty, value);
    }

    private protected override void AddValues(ref TransformValues values) => values.TranslateZ = TranslateZ;
}
