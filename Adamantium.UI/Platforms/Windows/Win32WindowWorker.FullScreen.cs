using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.Win32;

namespace Adamantium.UI.Platforms.Windows;

// A full screen, as Windows has none of its own: the frame and caption taken off the window and the window laid over the
// whole of its monitor, above the taskbar; put back as the window's resize mode has them - its restored bounds, maximized
// again where it is to be. Only the frame's bits of its style are taken off and put back: what changed meanwhile stays.
internal partial class Win32WindowWorker
{
    // What a full screen takes off.
    private const WindowStyle FrameStyles =
        WindowStyle.Caption | WindowStyle.Sizeframe | WindowStyle.Sysmenu | WindowStyle.Minimizebox | WindowStyle.Maximizebox;

    // Where it is restored to from its full screen.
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

        // Read before anything moves: maximized or minimized, its restored bounds are the placement's.
        _boundsBeforeFullScreen = RestoreBounds;
        _isFullScreen = true;
        // Maximized, Windows keeps the window to the work area; minimized, it is not there to lay over the screen: restored
        // first. Not shown so otherwise - a window not shown yet stays unseen until it is.
        if (from is WindowState.Maximized or WindowState.Minimized)
        {
            Win32Interop.ShowWindow(handle, ConvertStateToShowStyle(WindowState.Normal));
        }

        SetFrame(handle, false);
        var screen = info.Monitor;
        Win32Interop.SetWindowPos(handle, IntPtr.Zero, screen.Left, screen.Top, screen.Right - screen.Left,
            screen.Bottom - screen.Top, SetWindowPosFlags.Noownerzorder | SetWindowPosFlags.Framechanged | NoActivation());
    }

    // On the window's thread: the frame back, where it was; <paramref name="to"/> maximized, maximized there.
    // <paramref name="from"/> the state it leaves: minimized over its screen, or over it.
    private void LeaveFullScreen(WindowState from, WindowState to)
    {
        if (!_isFullScreen || source == null || source.Handle == IntPtr.Zero)
        {
            return;
        }

        var handle = source.Handle;
        _isFullScreen = false;
        // Minimized over its screen: back first, so its bounds are set on a window that is there.
        if (from == WindowState.Minimized)
        {
            Win32Interop.ShowWindow(handle, ConvertStateToShowStyle(WindowState.Normal));
        }

        SetFrame(handle, true);
        var bounds = _boundsBeforeFullScreen;
        Win32Interop.SetWindowPos(handle, IntPtr.Zero, (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height,
            SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noownerzorder | SetWindowPosFlags.Framechanged | NoActivation());
        if (to == WindowState.Maximized)
        {
            Win32Interop.ShowWindow(handle, WindowShowStyle.Maximize);
        }
    }

    // The frame's bits off, or on as the window's resize mode has them.
    private void SetFrame(IntPtr handle, bool on)
    {
        var style = (WindowStyle)Win32Interop.GetWindowLong(handle, WindowLongType.Style).ToInt64() & ~FrameStyles;
        if (on)
        {
            style = WithCaptionBoxes(style | WindowStyle.Caption | WindowStyle.Sizeframe | WindowStyle.Sysmenu |
                                     WindowStyle.Minimizebox | WindowStyle.Maximizebox, chromeResizeMode, chromeCustom);
        }

        Win32Interop.SetWindowLong(handle, WindowLongType.Style, new IntPtr((long)style));
    }

    // A window that does not take activation when shown does not take it going over its screen or back.
    private SetWindowPosFlags NoActivation() =>
        window.ActivateOnShow ? 0 : SetWindowPosFlags.Noactivate;
}
