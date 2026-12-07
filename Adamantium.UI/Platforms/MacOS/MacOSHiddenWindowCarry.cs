using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>A hidden window carried by the pointer, for a host that follows where it is taken (a docking host aims by
/// it): no window server moves it, so each move of the pointer does, and letting go puts it down. On the loop.</summary>
internal sealed class MacOSHiddenWindowCarry
{
    private MacOSHiddenWindowWorker _carried;
    private Vector2<double> _grab;
    private bool _watching;
    private RoutedEventArgs _lastMove;
    private RoutedEventArgs _lastRelease;

    /// <summary>Starts carrying <paramref name="worker"/>'s window, held where the pointer is on it now.</summary>
    public void Start(MacOSHiddenWindowWorker worker)
    {
        if (_carried != null)
            return;

        Watch();
        _carried = worker;
        _grab = worker.GrabAt(Mouse.ScreenCoordinates);

        // The mouse is the carry's while it lasts, as a window server's move holds it: off the window, its moves and its
        // release reach nothing else.
        var mouse = PointerDevice.Current.MousePointer;
        _captured = mouse.Captured == null && worker.Window is IInputComponent window && mouse.Capture(window);
    }

    private bool _captured;

    /// <summary>Lets go of a window that closes while carried.</summary>
    public void Forget(MacOSHiddenWindowWorker worker)
    {
        if (ReferenceEquals(_carried, worker))
            _carried = null;
    }

    // Once: the pointer's moves and releases reach every element of their route, so each is taken the first time only.
    private void Watch()
    {
        if (_watching)
            return;

        _watching = true;
        PointerEvents.PointerMovedEvent.RegisterClassHandler<IInputComponent>(new PointerEventHandler(OnMoved), true);
        PointerEvents.PointerReleasedEvent.RegisterClassHandler<IInputComponent>(
            new PointerReleasedEventHandler(OnReleased), true);
    }

    private void OnMoved(object sender, PointerEventArgs e)
    {
        if (_carried == null || ReferenceEquals(e, _lastMove))
            return;

        _lastMove = e;
        _carried.CarryTo(Mouse.ScreenCoordinates, _grab);
    }

    private void OnReleased(object sender, PointerReleasedEventArgs e)
    {
        if (_carried == null || ReferenceEquals(e, _lastRelease) || e.ChangedButton != MouseButtons.Left)
            return;

        _lastRelease = e;
        var carried = _carried;
        _carried = null;
        if (_captured)
        {
            _captured = false;
            PointerDevice.Current.MousePointer.Capture(null);
        }

        carried.PutDown();
    }
}
