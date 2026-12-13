using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Core.Controls;

/// <summary>A content's transform standing as a face of the cube a transition turns: its rotation center and perspective
/// set over its own values, as the turn's animation is, and taken off once it is over - its own are never touched.
/// </summary>
internal static class CubeFace
{
    // How far the cube is seen from, in its sides: near enough to read as a box, far enough not to stretch.
    internal const double ViewDistance = 2.5;

    /// <summary>Stands <paramref name="transform"/> on the cube: turned about <paramref name="middle"/>, half
    /// <paramref name="side"/> behind the element, seen from a few sides away.</summary>
    public static void Stand(Transform transform, Vector2<double> middle, double side)
    {
        transform.SetValue(Transform.RotationCenterXProperty, middle.X, ValuePriority.Animation);
        transform.SetValue(Transform.RotationCenterYProperty, middle.Y, ValuePriority.Animation);
        transform.SetValue(Transform.RotationCenterZProperty, -side / 2, ValuePriority.Animation);
        transform.SetValue(Transform.PerspectiveProperty, side * ViewDistance, ValuePriority.Animation);
    }

    /// <summary>The turn over: the angle on <paramref name="axis"/> let go and the transform's own values back.</summary>
    public static void Leave(Transform transform, AdamantiumProperty axis)
    {
        transform.CancelAnimation(axis);
        transform.ClearValue(Transform.RotationCenterXProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.RotationCenterYProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.RotationCenterZProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.PerspectiveProperty, ValuePriority.Animation);
    }
}
