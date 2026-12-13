using System;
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

    /// <summary>How much of the turn a fade takes, before a face would show its back or after it no longer would.
    /// </summary>
    internal const double FadeLength = 0.2;

    // A little short of the angle a face starts to show its back at, so it is gone by then.
    private const double BackSideMarginDegrees = 4;

    /// <summary>How far through a quarter turn, eased by <paramref name="easing"/>, the leaving face would start to show
    /// its back to the eye: its plane turned past the eye, a few sides in front, before it is edge-on.</summary>
    public static double LeavingBackSideProgress(Media.Animation.IEasingFunction easing) =>
        FirstProgress(easing, turned => turned >= FrontSideDegrees);

    /// <summary>How far through the turn the arriving face, coming round from a quarter turn, first shows its front.
    /// </summary>
    public static double ArrivingFrontSideProgress(Media.Animation.IEasingFunction easing) =>
        FirstProgress(easing, turned => 90 - turned <= FrontSideDegrees);

    // The most a face is turned and still shows its front, less a margin: its plane, half a side from the middle it turns
    // about, passes the eye - ViewDistance sides from the face - at cos(angle) = (1/2) / (ViewDistance + 1/2).
    private static readonly double FrontSideDegrees =
        double.RadiansToDegrees(Math.Acos(0.5 / (ViewDistance + 0.5))) - BackSideMarginDegrees;

    // The first progress through the turn at which the eased quarter turn has come as far as reached says.
    private static double FirstProgress(Media.Animation.IEasingFunction easing, Func<double, bool> reached)
    {
        const int Steps = 200;
        for (var step = 0; step <= Steps; step++)
        {
            var progress = (double)step / Steps;
            if (reached(90 * (easing?.Ease(progress) ?? progress)))
            {
                return progress;
            }
        }

        return 1;
    }

    /// <summary>The turn over: the angle on <paramref name="axis"/> and the fade let go, the transform's and the
    /// content's own values back.</summary>
    public static void Leave(UIComponent content, Transform transform, AdamantiumProperty axis)
    {
        content.CancelAnimation(UIComponent.OpacityProperty);
        transform.CancelAnimation(axis);
        transform.ClearValue(Transform.RotationCenterXProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.RotationCenterYProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.RotationCenterZProperty, ValuePriority.Animation);
        transform.ClearValue(Transform.PerspectiveProperty, ValuePriority.Animation);
    }
}
