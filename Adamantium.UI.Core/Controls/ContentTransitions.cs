using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Controls;

/// <summary>
/// Shared slide-transition logic for content hosts (<see cref="ContentControl"/> direct path and
/// <see cref="ContentPresenter"/> templated path). Animates the incoming content from off-screen to its place and,
/// when present, the outgoing content off-screen the opposite way, then notifies so the caller can drop the old one.
/// The host arranges both children at the same rect first; only the animated <c>RenderTransform</c> moves them.
/// </summary>
internal static class ContentTransitions
{
    // The transitions' own lengths, in seconds: a quarter turn of a cube reads slower than a slide.
    private const double SlideSeconds = 0.25;
    private const double CubeSeconds = 0.6;

    /// <summary>
    /// Starts the slide. <paramref name="incoming"/> is required; <paramref name="outgoing"/> may be null (e.g. the
    /// first content, which just slides in). <paramref name="onOutgoingComplete"/> fires when the outgoing slide-out
    /// finishes (or immediately if there is nothing to slide out) so the caller removes the old content then.
    /// </summary>
    public static void Run(ContentTransition direction, double durationSeconds, Size<double> size,
        IUIComponent incoming, IUIComponent outgoing, Action onOutgoingComplete, IEasingFunction easing = null)
    {
        if (direction == ContentTransition.None || (incoming == null && outgoing == null))
        {
            onOutgoingComplete?.Invoke();
            return;
        }

        var cube = direction is ContentTransition.CubeLeft or ContentTransition.CubeRight or ContentTransition.CubeUp
            or ContentTransition.CubeDown;
        var seconds = double.IsNaN(durationSeconds) ? cube ? CubeSeconds : SlideSeconds : durationSeconds;
        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (cube)
        {
            TurnCube(direction, duration, size, incoming, outgoing, onOutgoingComplete, easing);
            return;
        }

        var horizontal = direction is ContentTransition.SlideLeft or ContentTransition.SlideRight;
        var distance = horizontal ? size.Width : size.Height;

        var enterFrom = direction is ContentTransition.SlideLeft or ContentTransition.SlideUp ? distance : -distance;
        var axis = horizontal ? Transform.TranslateXProperty : Transform.TranslateYProperty;

        // Each page lets its move go once it is over, as a cube's face does: one kept alive and brought in again another
        // way is where its own transform puts it, not held off to the side.
        var inTransform = EnsureRenderTransform(incoming);
        inTransform?.BeginAnimation(axis,
            new DoubleAnimation { From = enterFrom, To = 0, Duration = duration, Easing = easing },
            () => inTransform.CancelAnimation(axis));

        var outTransform = EnsureRenderTransform(outgoing);
        if (outTransform != null)
            outTransform.BeginAnimation(axis,
                new DoubleAnimation { From = 0, To = -enterFrom, Duration = duration, Easing = easing }, () =>
                {
                    outTransform.CancelAnimation(axis);
                    onOutgoingComplete?.Invoke();
                });
        else
            onOutgoingComplete?.Invoke();
    }

    // The two contents as faces of a cube: each turned about the cube's middle, half the turned side behind them, so they
    // stay joined at their edge; the new face comes round from a quarter turn, the old one leaves to one.
    private static void TurnCube(ContentTransition direction, TimeSpan duration, Size<double> size, IUIComponent incoming,
        IUIComponent outgoing, Action onOutgoingComplete, IEasingFunction easing)
    {
        var horizontal = direction is ContentTransition.CubeLeft or ContentTransition.CubeRight;
        var axis = horizontal ? Transform.RotationYProperty : Transform.RotationXProperty;
        var enterFrom = CubeEntryAngle(direction);
        var side = horizontal ? size.Width : size.Height;

        // Seen from the eye, a face shows its back before it is edge-on: the old one is gone and the new one not yet in
        // while they would.
        var leavingBackSide = CubeFace.LeavingBackSideProgress(easing);
        var arrivingFrontSide = CubeFace.ArrivingFrontSideProgress(easing);
        var inTransform = EnsureRenderTransform(incoming);
        if (inTransform != null)
        {
            CubeFace.Stand(inTransform, CubeMiddle(incoming, size), side);
            var arriving = (UIComponent)incoming;
            arriving.BeginAnimation(UIComponent.OpacityProperty, new DoubleAnimation
            {
                From = 0, To = 1, Duration = duration,
                Easing = new FadeBetween(arrivingFrontSide, arrivingFrontSide + CubeFace.FadeLength)
            });
            inTransform.BeginAnimation(axis,
                new DoubleAnimation { From = enterFrom, To = 0, Duration = duration, Easing = easing },
                () => CubeFace.Leave(arriving, inTransform, axis));
        }

        var outTransform = EnsureRenderTransform(outgoing);
        if (outTransform == null)
        {
            onOutgoingComplete?.Invoke();
            return;
        }

        CubeFace.Stand(outTransform, CubeMiddle(outgoing, size), side);
        var leaving = (UIComponent)outgoing;
        leaving.BeginAnimation(UIComponent.OpacityProperty, new DoubleAnimation
        {
            From = 1, To = 0, Duration = duration,
            Easing = new FadeBetween(leavingBackSide - CubeFace.FadeLength, leavingBackSide)
        });
        outTransform.BeginAnimation(axis,
            new DoubleAnimation { From = 0, To = -enterFrom, Duration = duration, Easing = easing }, () =>
            {
                // Turned edge-on, it comes back face-on: content kept alive is shown again as it was.
                CubeFace.Leave(leaving, outTransform, axis);
                onOutgoingComplete?.Invoke();
            });
    }

    // The host's middle in the content's own space: less where the content stands in the host and its transform's origin.
    private static Vector2<double> CubeMiddle(IUIComponent content, Size<double> size)
    {
        var at = content.Bounds.Location;
        var origin = content.RenderTransformOrigin;
        var own = content.RenderSize;
        return new Vector2<double>(size.Width / 2 - at.X - origin.X * own.Width,
            size.Height / 2 - at.Y - origin.Y * own.Height);
    }

    /// <summary>The angle, in degrees, the new face of a cube <paramref name="direction"/> turns from.</summary>
    internal static double CubeEntryAngle(ContentTransition direction) => direction switch
    {
        ContentTransition.CubeLeft => 90,
        ContentTransition.CubeRight => -90,
        ContentTransition.CubeUp => -90,
        _ => 90
    };

    /// <summary>Promotes the two sliding views to render motion nodes, so the slide costs one matrix per frame instead
    /// of re-baking the subtree under them. Called at adoption, before the content is measured or arranged.</summary>
    public static void Prepare(IUIComponent incoming, IUIComponent outgoing)
    {
        AsMotionNode(incoming, true);
        AsMotionNode(outgoing, true);
    }

    private static void AsMotionNode(IUIComponent component, bool on)
    {
        if (component is not UIComponent ui || ui.IsRenderMotionNode == on) return;
        ui.IsRenderMotionNode = on;
        RenderDirty.MarkTransform(ui);
        RenderDirty.MarkStructural(ui);
        RenderDirty.MarkSubtreeGeometry(ui);
    }

    private static Transform EnsureRenderTransform(IUIComponent component)
    {
        if (component is not UIComponent ui)
            return null;

        if (ui.RenderTransform is not { } transform)
        {
            transform = new Transform();
            ui.RenderTransform = transform;
        }
        return transform;
    }
}
