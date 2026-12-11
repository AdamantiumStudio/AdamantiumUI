using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Input;

/// <summary>What only the mouse has: the cursor, its place on the desktop, and its raw movement. Pressing, moving and
/// hovering are the same for every pointer - see <see cref="PointerEvents"/>.</summary>
public static class Mouse
{
    /// <summary>How far the mouse itself moved, unbound by the screen's edges; raised on the focused element.</summary>
    public static readonly RoutedEvent RawMouseMoveEvent = EventManager.RegisterRoutedEvent("RawMouseMove",
        RoutingStrategy.Direct, typeof(RawMouseEventHandler), typeof(Mouse));

    private static Cursor _cursor = Cursor.Default;
    private static Cursor _overrideCursor;

    /// <summary>The mouse's pointer as the UI context of <paramref name="element"/> has it: what it is over there, what
    /// holds it; none for an element in no context.</summary>
    public static Pointer PointerOf(IUIComponent element) => element?.UIContext?.Pointers.MousePointer;

    /// <summary>The platform that answers live pointer queries, registered at startup. Without one, a context's mouse
    /// is where the last input event put it (<see cref="Pointer.GetScreenPosition"/>).</summary>
    public static INativeMouse Platform { get; set; }

    /// <summary>Where the platform has the pointer on the DESKTOP - see <see cref="PixelPoint"/>; the origin without one.
    /// It is not a logical point and cannot be compared with one: the desktop spans monitors that may not share a scale.
    /// Where an element's context last saw it is <see cref="PointerOf"/>'s screen position.</summary>
    public static PixelPoint ScreenCoordinates
    {
        get => Platform?.Position ?? default;
        set
        {
            if (Platform != null)
            {
                Platform.Position = value;
            }
        }
    }

    public static Cursor Cursor
    {
        get => _cursor;
        set
        {
            _cursor = value;
            Cursor.Platform?.Apply(_overrideCursor ?? value);
        }
    }

    /// <summary>An app-wide cursor that wins over per-element ones while set - how a drag shows its feedback. Null
    /// restores them.</summary>
    public static Cursor OverrideCursor
    {
        get => _overrideCursor;
        set
        {
            _overrideCursor = value;
            Cursor.Platform?.Apply(value ?? _cursor);
        }
    }
}
