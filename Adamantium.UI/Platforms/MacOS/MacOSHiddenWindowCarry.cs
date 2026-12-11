using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>A hidden window carried by the pointer, for a host that follows where it is taken (a docking host aims by
/// it): no window server moves it, so each move of the pointer does, and letting go puts it down. On the loop.</summary>
internal sealed class MacOSHiddenWindowCarry
{
    private readonly PointerEventHandler _onMoved;
    private readonly PointerReleasedEventHandler _onReleased;
    private MacOSHiddenWindowWorker _carried;
    private IInputComponent _window;
    private Vector2<double> _grab;
    private bool _captured;

    public MacOSHiddenWindowCarry()
    {
        _onMoved = OnMoved;
        _onReleased = OnReleased;
    }

    /// <summary>Starts carrying <paramref name="worker"/>'s window, held where the pointer is on it now.</summary>
    public void Start(MacOSHiddenWindowWorker worker)
    {
        if (_carried != null || worker.Window is not IInputComponent window)
            return;

        _carried = worker;
        _window = window;
        _grab = worker.GrabAt(window.UIContext.Pointers.MousePointer.GetScreenPosition());

        // The mouse is the carry's while it lasts, as a window server's move holds it. Held by something in the window
        // already, its moves and its release still come up to the window.
        var mouse = window.UIContext.Pointers.MousePointer;
        _captured = mouse.Captured == null && mouse.Capture(window);
        window.AddHandler(PointerEvents.PointerMovedEvent, _onMoved, true);
        window.AddHandler(PointerEvents.PointerReleasedEvent, _onReleased, true);
    }

    /// <summary>Lets go of a window that closes while carried.</summary>
    public void Forget(MacOSHiddenWindowWorker worker)
    {
        if (ReferenceEquals(_carried, worker))
            Stop();
    }

    private void OnMoved(object sender, PointerEventArgs e) => _carried?.CarryTo(e.Pointer.GetScreenPosition(), _grab);

    private void OnReleased(object sender, PointerReleasedEventArgs e)
    {
        if (_carried == null || e.ChangedButton != MouseButtons.Left)
            return;

        var carried = _carried;
        Stop();
        carried.PutDown();
    }

    private void Stop()
    {
        _window.RemoveHandler(PointerEvents.PointerMovedEvent, _onMoved);
        _window.RemoveHandler(PointerEvents.PointerReleasedEvent, _onReleased);
        var mouse = _window.UIContext.Pointers.MousePointer;
        if (_captured && ReferenceEquals(mouse.Captured, _window))
            mouse.Capture(null);

        _captured = false;
        _carried = null;
        _window = null;
    }
}
