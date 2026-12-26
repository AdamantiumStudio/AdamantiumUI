using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Automation;

/// <summary>Where the pointer is once a gesture made inside the application has moved it: the point of the last event
/// made, not the system cursor's, which such a gesture never moves - and must not move. It stays there after the gesture,
/// as a hand's pointer stays where it was brought, so code that asks where the pointer is on the desktop - a drag's
/// threshold and its drop target, a universe's view each frame - follows the gestures. The system cursor answers again
/// once input goes through the system's own pointer (<see cref="GiveBack"/>).</summary>
internal sealed class SimulatedPointer : INativeMouse
{
    private readonly INativeMouse _system;
    // Read from other threads - a universe's - while the loop moves it: the point is two doubles, never half moved.
    private readonly object _lock = new();
    private PixelPoint _position;

    private SimulatedPointer(INativeMouse system)
    {
        _system = system;
    }

    public PixelPoint Position
    {
        get
        {
            lock (_lock)
            {
                return _position;
            }
        }
        set
        {
            lock (_lock)
            {
                _position = value;
            }
        }
    }

    public IWindow Window { get; set; }

    /// <summary>The simulated pointer, standing in for the system's from now on: the one already in place, or one put in
    /// place now. On the loop.</summary>
    public static SimulatedPointer Take()
    {
        if (Mouse.Platform is SimulatedPointer taken)
        {
            return taken;
        }

        var pointer = new SimulatedPointer(Mouse.Platform);
        Mouse.Platform = pointer;
        return pointer;
    }

    /// <summary>The system's pointer answers again, if a simulated one stood in for it. On the loop.</summary>
    public static void GiveBack()
    {
        if (Mouse.Platform is SimulatedPointer taken)
        {
            Mouse.Platform = taken._system;
        }
    }
}
