using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Controls;

/// <summary>Scrolls an area by a finger, along the axes that have somewhere to go, taking the finger from what it began
/// on once it has moved.</summary>
internal sealed class FingerScroll
{
    private readonly IFingerScrolled _area;
    private readonly PanInertia _inertia;
    private Pointer _finger;
    private Vector2<double> _start;
    private Vector2<double> _startOffset;
    private bool _isScrolling;

    /// <summary>Has fingers scroll <paramref name="area"/>, its flicks run by <paramref name="inertia"/>.</summary>
    public FingerScroll(IFingerScrolled area, PanInertia inertia)
    {
        _area = area;
        _inertia = inertia;

        // A finger is watched whatever took its press (handledEventsToo): one that began on a button still scrolls.
        area.AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler(OnPressed), true);
        area.AddHandler(PointerEvents.PointerMovedEvent, new PointerEventHandler(OnMoved), true);
        area.AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnReleased), true);
        area.AddHandler(PointerEvents.PointerCanceledEvent, new PointerEventHandler(OnGone), true);
    }

    /// <summary>Whether <paramref name="pointer"/> is the finger watched here.</summary>
    public bool Follows(Pointer pointer) => ReferenceEquals(pointer, _finger);

    /// <summary>Whether <paramref name="pointer"/> may carry <paramref name="element"/> - a dragged row, a tab - now.
    /// A finger may once it holds, or where no area around the element could scroll under it; others always.</summary>
    public static bool LetsFingerCarry(Pointer pointer, IUIComponent element)
    {
        if (pointer.Type != PointerType.Touch || pointer.IsHolding)
        {
            return true;
        }

        for (var at = element?.VisualParent; at != null; at = at.VisualParent)
        {
            if (at is IFingerScrolled { IsTouchScrollEnabled: true } area &&
                area.LimitToScrollable(Vector2<double>.One) != Vector2<double>.Zero)
            {
                return false;
            }
        }

        return true;
    }

    private void OnPressed(object sender, PointerPressedEventArgs e)
    {
        // A second finger leaves the first one's scroll alone. A first finger whose lift went elsewhere - an outer
        // scroll area took it, or it lifted outside - is gone from the surface, and the new one replaces it.
        if (!_area.IsTouchScrollEnabled || e.Pointer.Type != PointerType.Touch ||
            _finger != null && (_area.UIContext?.Pointers.Pointers ?? []).Contains(_finger))
        {
            return;
        }

        _inertia.Stop();
        _inertia.ResetTracking();
        _finger = e.Pointer;
        _start = e.GetPosition(_area);
        _startOffset = _area.GetHandOffset();
        _isScrolling = false;
    }

    private void OnMoved(object sender, PointerEventArgs e)
    {
        if (!Follows(e.Pointer))
        {
            return;
        }

        if (e.Pointer.IsInGesture)
        {
            _start = e.GetPosition(_area);
            _startOffset = _area.GetHandOffset();
            _inertia.ResetTracking();
            return;
        }

        if (!_isScrolling)
        {
            // What takes the finger's moves itself - a slider's thumb, a text selection, a carried row, a scroll area
            // inside this one that took it first - keeps the gesture; so does what a held finger holds.
            if (e.Handled || e.Pointer.IsHolding ||
                e.Pointer.Captured is IFingerScrolled inner && !ReferenceEquals(inner, _area))
            {
                Forget(e.Timestamp);
                return;
            }

            if (!PlatformSettings.ExceedsDragThreshold(_area.LimitToScrollable(e.GetPosition(_area) - _start), _area))
            {
                return;
            }

            // Taken from what the finger began on: a button lets go of the press and is not clicked.
            _isScrolling = true;
            e.Pointer.Capture(_area);
        }

        _area.ShowByHand(_startOffset - _area.LimitToScrollable(e.GetPosition(_area) - _start));
        _inertia.Track(e.Timestamp);
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!Follows(e.Pointer))
        {
            return;
        }

        if (!_isScrolling)
        {
            Forget(e.Timestamp);
            return;
        }

        _finger = null;
        _isScrolling = false;
        e.Handled = true;   // a scroll, not a tap
        if (ReferenceEquals(e.Pointer.Captured, _area)) e.Pointer.Capture(null);
        _area.LetGo(e.Timestamp);
    }

    private void OnGone(object sender, PointerEventArgs e)
    {
        if (Follows(e.Pointer))
        {
            Forget(e.Timestamp);
        }
    }

    // Lets go of the content with no flick, whatever the moves were.
    private void Forget(uint timestamp)
    {
        _finger = null;
        _isScrolling = false;
        _inertia.ResetTracking();
        _area.LetGo(timestamp);
    }
}
