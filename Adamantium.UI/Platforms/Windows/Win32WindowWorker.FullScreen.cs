using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.Win32;

namespace Adamantium.UI.Platforms.Windows;

// A full screen, as Windows has none of its own: the frame and caption taken off the window and the window laid over the
// whole of its monitor, above the taskbar; put back as they were - its restored bounds, maximized again where it was.
internal partial class Win32WindowWorker
{
    // What a full screen takes off, and gives back.
    private const WindowStyle FrameStyles =
        WindowStyle.Caption | WindowStyle.Sizeframe | WindowStyle.Sysmenu | WindowStyle.Minimizebox | WindowStyle.Maximizebox;

    // Before the full screen: the window's style, and where it is restored to.
    private WindowStyle _styleBeforeFullScreen;
    private Rect _boundsBeforeFullScreen;
    private bool _isFullScreen;

    // On the window's thread; <paramref name="from"/> the state it leaves.
    private void EnterFullScreen(WindowState from)
    {
        if (_isFullScreen || source == null || source.Handle == IntPtr.Zero)
        {
            return;
        }

        var handle = source.Handle;
        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
        if (!Win32Interop.GetMonitorInfo(Win32Interop.MonitorFromWindow(handle, Win32Interop.MonitorDefaultToNearest),
                ref info))
        {
            return;
        }

        // Read before anything moves: maximized, its restored bounds are the placement's, not where it is.
        _boundsBeforeFullScreen = RestoreBounds;
        _isFullScreen = true;
        // Maximized, Windows keeps the window to the work area, and its style says it is maximized: restored first, its
        // style read then, and laid over the whole monitor. Not shown so otherwise - a window not shown yet stays unseen
        // until it is.
        if (from == WindowState.Maximized)
        {
            Win32Interop.ShowWindow(handle, WindowShowStyle.Restore);
        }

        _styleBeforeFullScreen = (WindowStyle)Win32Interop.GetWindowLong(handle, WindowLongType.Style).ToInt64();

        Win32Interop.SetWindowLong(handle, WindowLongType.Style, new IntPtr((long)(_styleBeforeFullScreen & ~FrameStyles)));
        var screen = info.Monitor;
        Win32Interop.SetWindowPos(handle, IntPtr.Zero, screen.Left, screen.Top, screen.Right - screen.Left,
            screen.Bottom - screen.Top, SetWindowPosFlags.Noownerzorder | SetWindowPosFlags.Framechanged);
    }

    // On the window's thread: the frame back, where it was; <paramref name="to"/> maximized, maximized there.
    private void LeaveFullScreen(WindowState to)
    {
        if (!_isFullScreen || source == null || source.Handle == IntPtr.Zero)
        {
            return;
        }

        var handle = source.Handle;
        _isFullScreen = false;
        Win32Interop.SetWindowLong(handle, WindowLongType.Style, new IntPtr((long)_styleBeforeFullScreen));
        var bounds = _boundsBeforeFullScreen;
        Win32Interop.SetWindowPos(handle, IntPtr.Zero, (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height,
            SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noownerzorder | SetWindowPosFlags.Framechanged);
        if (to == WindowState.Maximized)
        {
            Win32Interop.ShowWindow(handle, WindowShowStyle.Maximize);
        }
    }
}
