using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.Win32;

using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Platforms.Windows;

internal partial class Win32WindowWorker : AdamantiumComponent, IWindowWorkerService
{
    //private WindowBase window;

    private IWindow window;
    private IntPtr monitor;
    private readonly Dictionary<uint, HandleMessage> messageTable;
    private readonly bool _application;
    private readonly IWindowSystem _windowSystem;

    private bool isOverSizeFrame;
    private bool trackMouse;
    private bool osMouseCaptured;
    private Win32NativeWindowWrapper source;
    private int windowThread;

    private static readonly uint BlockMessage = Messages.RegisterWindowMessage("Adamantium.ModalBlock");
    private readonly List<IntPtr> blockedWindows = [];
    private readonly Win32Interop.EnumThreadWndProc collectBlocked;
    private bool blocking;
    private int blockedBy;
    private bool disabledByBlock;
    private bool disabledElsewhere;

    // Relative mouse mode: toggled on the pump thread via RelativeModeMessage; moves feed deltas and re-center the cursor.
    // RenderTargetPanel owns the saved cursor position.
    private bool _relativeActive;
    private NativePoint _recenterScreen;
    private Vector2<double> _pointerAt;
    private char _highSurrogate;
    private bool _inputMethodOff;

    // PLAIN-FIELD snapshots of the window state the WndProc handlers need. The WndProc runs on the OS message (pump)
    // thread; reading an AdamantiumProperty there calls GetValue -> Monitor.Enter, which DEADLOCKS against the loop
    // thread when it is mid-SetValue (holding the component lock) and blocked in a cross-thread ShowWindow. So the
    // handlers read these instead. Updated on the loop thread (benign torn read of a bool/enum).
    private bool chromeCustom;
    private WindowResizeMode chromeResizeMode;
    private WindowState chromeState;
    private double chromeMinWidth;    // DIP; the WM_GETMINMAXINFO floor so the caption can't be crushed
    private double chromeMinHeight;

    static Win32WindowWorker()
    {
        // Declare the process Per-Monitor-DPI-Aware V2 before any window exists (this static ctor runs once, before the
        // first worker instance = before the first HWND). PMv2 => the OS stops bitmap-stretching our frames and sends
        // WM_DPICHANGED when the window crosses monitors; we scale the render ourselves.
        try { Win32Interop.SetProcessDpiAwarenessContext(Win32Interop.DpiAwarenessContextPerMonitorAwareV2); }
        catch { /* pre-1703 OS without the API, or awareness already pinned by a manifest - ignore */ }
    }

    public Win32WindowWorker(IUIContext uiContext, IWindowSystem windowSystem)
    {
        UIContext = uiContext;
        _windowSystem = windowSystem;
        collectBlocked = CollectBlocked;
        _application = windowSystem is not WindowsPlatform { IsApplication: false };

        // What the OS is asking for RIGHT NOW, before any window is up: a theme set to follow the system must open in
        // the right appearance, not correct itself after the first change notification arrives.
        if (_application)
        {
            Core.Resources.SystemAppearance.PrefersDark = Win32Interop.SystemPrefersDarkAppearance();
        }


        messageTable = new Dictionary<uint, HandleMessage>();
        messageTable[(uint)WindowMessages.Activate] = HandleActivate;
        messageTable[(uint)WindowMessages.Syscommand] = HandleSysCommand;
        messageTable[(uint)WindowMessages.Close] = HandleClose;
        messageTable[(uint)WindowMessages.Nclbuttondown] = HandleNcButtonDown;
        messageTable[(uint)WindowMessages.Nchittest] = HandleNcHittest;
        messageTable[(uint)WindowMessages.Nccalcsize] = HandleNcCalcSize;
        messageTable[(uint)WindowMessages.Getminmaxinfo] = HandleGetMinMaxInfo;
        messageTable[(uint)WindowMessages.Size] = HandleResize;
        messageTable[(uint)WindowMessages.Entersizemove] = HandleEnterSizeMove;
        messageTable[(uint)WindowMessages.Moving] = HandleMoving;
        messageTable[(uint)WindowMessages.Exitsizemove] = HandleExitSizeMove;
        messageTable[(uint)WindowMessages.Dpichanged] = HandleDpiChanged;
        messageTable[(uint)WindowMessages.Move] = HandleMonitorChange;
        messageTable[(uint)WindowMessages.Displaychange] = HandleMonitorChange;
        messageTable[(uint)WindowMessages.Settingchange] = HandleSettingChange;
        messageTable[(uint)WindowMessages.Keydown] = HandleKeyDown;
        messageTable[(uint)WindowMessages.Syskeydown] = HandleKeyDown;
        messageTable[(uint)WindowMessages.Keyup] = HandleKeyUp;
        messageTable[(uint)WindowMessages.Syskeyup] = HandleKeyUp;
        messageTable[(uint)WindowMessages.Char] = HandleChar;
        messageTable[(uint)WindowMessages.ImeStartcomposition] = HandleImeStartComposition;
        messageTable[(uint)WindowMessages.ImeComposition] = HandleImeComposition;
        messageTable[(uint)WindowMessages.ImeEndcomposition] = HandleImeEndComposition;
        messageTable[(uint)WindowMessages.ImeChar] = HandleImeChar;
        messageTable[(uint)WindowMessages.Mousemove] = HandleMouseMove;
        messageTable[(uint)WindowMessages.Mouseleave] = HandleMouseLeave;
        messageTable[(uint)WindowMessages.Capturechanged] = HandleCaptureChanged;
        messageTable[(uint)WindowMessages.LeftButtondown] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.RightButtondown] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.MiddleButtondown] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.Xbuttondown] = HandleMouseLeftButtonDown;

        messageTable[(uint)WindowMessages.LeftButtonup] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.RightButtonup] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.MiddleButtonup] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.Xbuttonup] = HandleMouseLeftButtonDown;

        messageTable[(uint)WindowMessages.LeftButtondblclk] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.RightButtondblclk] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.MiddleButtondblclk] = HandleMouseLeftButtonDown;
        messageTable[(uint)WindowMessages.Xbuttondblclk] = HandleMouseLeftButtonDown;

        messageTable[(uint)WindowMessages.MouseWheel] = HandleMouseWheel;
        messageTable[(uint)WindowMessages.MouseHwheel] = HandleMouseWheel;   // horizontal (tilt) wheel

        messageTable[(uint)WindowMessages.PointerDown] = HandlePointer;
        messageTable[(uint)WindowMessages.PointerUpdate] = HandlePointer;
        messageTable[(uint)WindowMessages.PointerUp] = HandlePointer;
        messageTable[(uint)WindowMessages.PointerLeave] = HandlePointer;
        messageTable[(uint)WindowMessages.PointerCaptureChanged] = HandlePointer;
        messageTable[(uint)WindowMessages.Setcursor] = HandleSetCursor;
        messageTable[(uint)WindowMessages.Getobject] = HandleGetObject;
        messageTable[BeginMoveDragMessage] = HandleBeginMoveDrag;
        messageTable[RelativeModeMessage] = HandleRelativeModeMessage;
        messageTable[InputMethodMessage] = HandleInputMethodMessage;
        messageTable[ModalMessage] = HandleModalMessage;
        messageTable[BlockMessage] = HandleBlockMessage;
    }

    // Posted by BeginMoveDrag so the caption-drag handoff runs on the HWND's thread; lParam packs the screen cursor.
    private const uint BeginMoveDragMessage = (uint)WindowMessages.App + 1;

    // App-private message the loop thread posts (SetRelativeMouseMode) so the enter/exit of relative mouse mode - which
    // hides/shows the cursor and takes/drops the OS capture, both thread-affine to the HWND owner - runs on the pump thread.
    private const uint RelativeModeMessage = (uint)WindowMessages.App + 2;

    private const uint InputMethodMessage = (uint)WindowMessages.App + 3;

    private const uint ModalMessage = (uint)WindowMessages.App + 4;

    // Initial OS-window extent: prefer the explicit Width/Height; if unset, fall back to the requested CLIENT size (a
    // window can be sized by its client area alone - e.g. one opened from a view model), then a sane default so it is
    // never created at 0. For a custom-chrome (borderless) window the client area == the window, so this is exact.
    private static int InitialExtent(double preferred, double clientFallback, int defaultExtent)
    {
        if (!double.IsNaN(preferred) && preferred > 0) return (int)preferred;
        if (!double.IsNaN(clientFallback) && clientFallback > 0) return (int)clientFallback;
        return defaultExtent;
    }

    public void SetWindow(IWindow window)
    {
        this.window = window;
        windowThread = Environment.CurrentManagedThreadId;
        // Snapshot the chrome config (read once here, on the setup thread, before the loop runs) so the WndProc never
        // has to touch a lockable AdamantiumProperty. State is kept current by WindowOnStateChanged / HandleSysCommand.
        chromeCustom = window.UseCustomChrome;
        chromeResizeMode = window.ResizeMode;
        chromeState = window.State;
        var isFitted = window.SizeToContent != SizeToContent.Manual;
        chromeMinWidth = !double.IsNaN(window.MinWidth) && window.MinWidth > 0 ? window.MinWidth : isFitted ? 0 : 320;
        chromeMinHeight = !double.IsNaN(window.MinHeight) && window.MinHeight > 0 ? window.MinHeight : isFitted ? 0 : 120;
        // What the caller ASKED for, in logical units, kept before creation overwrites it. The window has to be created
        // before its monitor - and so its scale - is known, so the geometry is asked for again once it is (below).
        var requestedLeft = window.Left;
        var requestedTop = window.Top;
        var requestedClientWidth = window.ClientWidth;
        var requestedClientHeight = window.ClientHeight;
        var requestedWidth = window.Width;
        var requestedHeight = window.Height;
        this.window.Closed += OnWindowClosed;
        var classStyle = WindowClassStyle.OwnDC | WindowClassStyle.DoubleClicks; //| WindowClassStyle.VerticalRedraw | WindowClassStyle.HorizontalRedraw;
        // No WS_EX_ACCEPTFILES: the partial WM_DROPFILES path is replaced by a full OLE drop target (registered below),
        // which carries text and arbitrary formats too - and reports drag-over live instead of only the final drop.
        var wndStyleEx = window.Owner == null ? WindowStyleEx.Appwindow : default;
        var wndStyle = WithCaptionBoxes(WindowStyle.Overlappedwindow | WindowStyle.Clipsiblings | WindowStyle.Clipchildren |
                                        WindowStyle.Sizeframe, window.ResizeMode, chromeCustom);

        // Overlay traits, read here with the rest: native styles are fixed at creation.
        if (window.WindowOpacity < 1.0)
        {
            wndStyleEx |= WindowStyleEx.Layered;
        }

        if (window.Topmost) wndStyleEx |= WindowStyleEx.Topmost;
        if (window.TransparentToInput) wndStyleEx |= WindowStyleEx.Transparent;
        if (!window.ActivateOnShow)
        {
            // Toolwindow as well: an overlay has no business in the task bar or the Alt-Tab list.
            wndStyleEx |= WindowStyleEx.Noactivate | WindowStyleEx.Toolwindow;
            wndStyleEx &= ~WindowStyleEx.Appwindow;
        }
        source = new Win32NativeWindowWrapper(
            classStyle,
            wndStyleEx,
            wndStyle,
            (int)window.Left,
            (int)window.Top,
            InitialExtent(window.Width, window.ClientWidth, 800),
            InitialExtent(window.Height, window.ClientHeight, 600),
            window.Owner?.Handle ?? IntPtr.Zero);
        this.window.SetHandle(source.Handle);
        
        if (source.Handle == IntPtr.Zero) 
            return;
        
        this.window.SetSurfaceHandle(source.Handle);
        if (_inputMethodOff)
        {
            Messages.PostMessage(source.Handle, InputMethodMessage, IntPtr.Zero, IntPtr.Zero);
        }

        ApplyTransparency();
        SwitchOffSystemHoldCue(source.Handle);

        source.AddHook(CustomWndProc);

        // The HWND was created BEFORE our hook was attached, so our WM_NCCALCSIZE never ran during creation. For custom
        // chrome, force a frame re-calc now (FRAMECHANGED re-sends WM_NCCALCSIZE) so the borderless client takes effect.
        if (chromeCustom)
        {
            Win32Interop.SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0,
                SetWindowPosFlags.Nomove | SetWindowPosFlags.Nosize | SetWindowPosFlags.Nozorder |
                SetWindowPosFlags.Noactivate | SetWindowPosFlags.Framechanged);

            // ApplyBorder is the single place that sets shadow and accent outline, at creation and on accent changes.
            ApplyBorder();
            WatchAccent();
            ProvideLivePosition();
        }

        this.window.DpiScale = ReadDpiScale(source.Handle);   // initial per-monitor DPI (PMv2)
        monitor = Win32Interop.MonitorFromWindow(source.Handle, Win32Interop.MonitorDefaultToNearest);
        this.window.DisplayRefreshRate = WindowsDisplays.RefreshRateOf(monitor);

        // Creation took the logical geometry as physical; re-apply it now that the monitor's scale is known - the client
        // size when one was asked for, the outer one otherwise.
        SetPosition(requestedLeft, requestedTop);
        if (!double.IsNaN(requestedClientWidth) && !double.IsNaN(requestedClientHeight))
            SetSize(requestedClientWidth, requestedClientHeight);
        else
            SetOuterSize(requestedWidth, requestedHeight);

        Win32Interop.GetClientRect(window.Handle, out var client);
        // ClientWidth/Height are LOGICAL (DIP) = physical px / DPI scale (per-axis). The renderer sizes the swapchain
        // back up by RenderScale (= DpiScale); the projection + layout stay logical. On a 100% monitor this is identity.
        this.window.UpdateClientSizeFromPlatform(client.Width / this.window.DpiScale.X, client.Height / this.window.DpiScale.Y);

        // Accept drops from OTHER applications for this window's whole life - registered here, on the thread that owns
        // the HWND (OLE requires that), never per drag. Silently does nothing when the OS bridge is unavailable.
        if (_application)
        {
            DragDrop.RegisterNativeDropTarget(this.window);
        }

        UIContext.ThemeManager.ApplyCurrentTheme(this.window);
        UIContext.UIApplication.AddWindow(this.window);
                
        this.window.OnSourceInitialized();
        this.window.StateChanged += WindowOnStateChanged;
        this.window.ResizeModeChanged += WindowOnResizeModeChanged;
    }

    // Runtime ResizeMode change (e.g. toggling grip-resize): refresh the hit-test snapshot. Fires on the loop thread (the
    // property is set there), so reading window.ResizeMode is safe - not the OS message thread that must never lock it.
    private void WindowOnResizeModeChanged(object sender, EventArgs e)
    {
        chromeResizeMode = window.ResizeMode;
        // Over its screen it has no frame: the new mode's is put on as it leaves it.
        if (source == null || source.Handle == IntPtr.Zero || _isFullScreen) return;

        var style = (WindowStyle)Win32Interop.GetWindowLong(source.Handle, WindowLongType.Style).ToInt64();
        Win32Interop.SetWindowLong(source.Handle, WindowLongType.Style,
            new IntPtr((long)WithCaptionBoxes(style, chromeResizeMode, chromeCustom)));
        // A frame cached by the system takes the new style only when told to.
        Win32Interop.SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0,
            SetWindowPosFlags.Nomove | SetWindowPosFlags.Nosize | SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noactivate |
            SetWindowPosFlags.Framechanged);
    }

    private static bool AllowsMaximize(WindowResizeMode mode) =>
        mode is WindowResizeMode.CanResize or WindowResizeMode.CanResizeWithGrip;

    // The system's maximize and minimize - Win+Up, the system menu - only where ResizeMode allows them; a system frame of
    // a window that cannot be resized has no sizing border, as WPF's. A custom frame keeps it for its shadow and edges,
    // whose resizing the hit-test refuses.
    private static WindowStyle WithCaptionBoxes(WindowStyle style, WindowResizeMode mode, bool customChrome)
    {
        style &= ~(WindowStyle.Maximizebox | WindowStyle.Minimizebox);
        if (mode != WindowResizeMode.NoResize) style |= WindowStyle.Minimizebox;
        if (AllowsMaximize(mode)) style |= WindowStyle.Maximizebox;
        if (!customChrome)
        {
            style = mode is WindowResizeMode.NoResize or WindowResizeMode.CanMinimize
                ? style & ~WindowStyle.Sizeframe
                : style | WindowStyle.Sizeframe;
        }

        return style;
    }

    // The current theme's accent as a Win32 COLORREF (0x00BBGGRR) for the DWM window border. Falls back to the Fluent
    // accent if the theme exposes no solid accent brush.
    private static int AccentColorRef()
    {
        if (UIAppContext.Current?.ThemeManager?.CurrentTheme?.AccentColor is SolidColorBrush accent)
        {
            var c = accent.Color;
            return c.R | (c.G << 8) | (c.B << 16);
        }
        return 0x00F79100;
    }

    public void SetTitle(string title)
    {
        if (window == null) return;

        Win32Interop.SetWindowText(window.Handle, title);
    }

    // The client corner a move in progress is heading to, packed in one 64-bit word so the render thread never reads a
    // torn X/Y pair.
    private long _pendingMovePacked = NoPendingMove;

    private const long NoPendingMove = long.MinValue;   // no real client corner can be this

    private static long PackPoint(Core.PixelPoint p) => ((long)(uint)p.X << 32) | (uint)p.Y;

    private static Core.PixelPoint UnpackPoint(long packed) => new((int)(packed >> 32), (int)(uint)packed);

    /// <summary>The client area's corner for a window rectangle, keeping the offset between the two - the frame reports
    /// its outer rectangle, while everything drawn works from the client origin.</summary>
    private Core.PixelPoint ClientOffsetFrom(RECT windowRect)
    {
        var origin = new NativePoint { X = 0, Y = 0 };
        Win32Interop.ClientToScreen(window.Handle, ref origin);
        Win32Interop.GetWindowRect(window.Handle, out var current);

        // The gap between the window rectangle and the client corner does not change while the window is dragged, so it
        // is measured from where the window is now and applied to where it is going.
        return new Core.PixelPoint(
            windowRect.Left + (origin.X - current.Left),
            windowRect.Top + (origin.Y - current.Top));
    }

    // Queried each frame rather than cached: move messages arrive less often than frames, so a cached position lags.
    private void ProvideLivePosition()
    {
        if (window is not Controls.WindowBase target) return;

        var handle = window.Handle;

        // Measured against DWMWA_EXTENDED_FRAME_BOUNDS while chasing the mica wobble: this answer, GetWindowRect and
        // what the COMPOSITOR reports agree exactly, step for step, through a whole drag. There is no second source of
        // truth about where the window is - which is why the remaining wobble is not something a better position fixes.
        target.LivePositionProvider = () =>
        {
            // During a move, answer with WM_MOVING's target rect, which is one step ahead of ClientToScreen; seeded on
            // WM_ENTERSIZEMOVE so a gesture never alternates between the two.
            var pending = System.Threading.Volatile.Read(ref _pendingMovePacked);
            if (pending != NoPendingMove) return UnpackPoint(pending);

            // The CLIENT area's corner, not the window's. What the renderer draws is the client area, and the two differ
            // by whatever non-client frame the window carries - so answering with the window rect puts everything drawn
            // from this position off by that margin. ClientToScreen(0,0) asks the question actually being asked.
            var origin = new NativePoint { X = 0, Y = 0 };
            return Win32Interop.ClientToScreen(handle, ref origin)
                ? new Core.PixelPoint(origin.X, origin.Y)
                : null;
        };
    }

    public Rect RestoreBounds
    {
        get
        {
            // Over its screen, the placement is the screen's: it comes back where it was before.
            if (_isFullScreen)
            {
                return _boundsBeforeFullScreen;
            }

            var placement = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (window == null || !Win32Interop.GetWindowPlacement(window.Handle, ref placement))
            {
                return default;
            }

            var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
            var monitor = Win32Interop.MonitorFromWindow(window.Handle, Win32Interop.MonitorDefaultToNearest);
            var shift = Win32Interop.GetMonitorInfo(monitor, ref info)
                ? new NativePoint { X = info.WorkArea.Left - info.Monitor.Left, Y = info.WorkArea.Top - info.Monitor.Top }
                : new NativePoint();
            var normal = placement.NormalPosition;
            return new Rect(normal.Left + shift.X, normal.Top + shift.Y, normal.Right - normal.Left, normal.Bottom - normal.Top);
        }
    }

    public void SetPosition(double left, double top)
    {
        if (window == null) return;

        // Window-rect origin in physical desktop pixels: which monitor's scale applies is only known once the point is
        // physical.
        Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, (int)Math.Round(left), (int)Math.Round(top), 0, 0,
            SetWindowPosFlags.Nosize | SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noactivate);
    }

    // True only while the OS's own size is being written onto the window (see HandleResize): those writes report, they
    // do not request, and answering them is how a window ends up arguing with itself.
    private bool _reportingOsSize;

    public void SetSize(double clientWidth, double clientHeight)
    {
        if (window == null || _reportingOsSize || double.IsNaN(clientWidth) || double.IsNaN(clientHeight)) return;

        // Maximized or minimized, the size is the OS's to decide - and it reports it back as ClientWidth/Height, which
        // arrives here. Answering would be arguing with the state the user just asked for.
        if (window.State != WindowState.Normal) return;

        // Logical (DIP) in, physical client px out - the same scale WM_SIZE divides by on the way back.
        var width = (int)Math.Round(clientWidth * window.DpiScale.X);
        var height = (int)Math.Round(clientHeight * window.DpiScale.Y);
        if (width <= 0 || height <= 0) return;

        // Already that size? Then say nothing. The OS reports every resize back as ClientWidth/Height, which lands here
        // again - and a SetWindowPos per echo would recreate the swapchain for a size that never changed.
        Win32Interop.GetClientRect(window.Handle, out var client);
        if (client.Width == width && client.Height == height) return;

        // Frame size measured from this window, not AdjustWindowRect: custom chrome makes the whole window client, and a
        // phantom frame would grow the window every frame.
        Win32Interop.GetWindowRect(window.Handle, out var outer);
        var frameWidth = outer.Width - client.Width;
        var frameHeight = outer.Height - client.Height;

        Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, width + frameWidth, height + frameHeight,
            SetWindowPosFlags.Nomove | SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noactivate);
    }

    // The outer size written in markup is logical, like every size written there: on a 150% monitor Width="1280" is 1920
    // pixels, not 1280.
    private void SetOuterSize(double width, double height)
    {
        var scale = window.DpiScale;
        var w = (int)Math.Round(InitialExtent(width, double.NaN, 800) * scale.X);
        var h = (int)Math.Round(InitialExtent(height, double.NaN, 600) * scale.Y);

        Win32Interop.GetWindowRect(window.Handle, out var outer);
        if (outer.Width == w && outer.Height == h) return;

        Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, w, h,
            SetWindowPosFlags.Nomove | SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noactivate);
    }

    /// <summary>Puts the current overlay traits onto the live window: the extended styles are rewritten, the z-order
    /// band is set, and the layered attributes are pushed again. Everything here works on an open window, which is the
    /// point - these are properties, not construction arguments.</summary>
    public void UpdateOverlayTraits()
    {
        if (source == null || source.Handle == IntPtr.Zero) return;

        var style = (WindowStyleEx)Win32Interop.GetWindowLong(source.Handle, WindowLongType.Exstyle).ToInt64();

        style = Set(style, WindowStyleEx.Topmost, window.Topmost);
        style = Set(style, WindowStyleEx.Transparent, window.TransparentToInput);
        if (!window.UseTransparentComposition)
        {
            _framesComposed = false;
        }

        style = Set(style, WindowStyleEx.Layered, window.WindowOpacity < 1.0 || _framesComposed);
        style = Set(style, WindowStyleEx.Noactivate | WindowStyleEx.Toolwindow, !window.ActivateOnShow);
        style = Set(style, WindowStyleEx.Appwindow, window.ActivateOnShow && window.Owner == null);

        Win32Interop.SetWindowLong(source.Handle, WindowLongType.Exstyle, new IntPtr((long)style));

        // The topmost BAND is not part of the style - it is a z-order position, and only SetWindowPos moves a window
        // between bands. Setting WS_EX_TOPMOST alone leaves an open window exactly where it was.
        Win32Interop.SetWindowPos(source.Handle, window.Topmost ? HwndTopmost : HwndNoTopmost, 0, 0, 0, 0,
            SetWindowPosFlags.Nomove | SetWindowPosFlags.Nosize | SetWindowPosFlags.Noactivate |
            SetWindowPosFlags.Framechanged);

        ApplyTransparency();
        ApplyBorder();
        WatchAccent();
    }

    // DWM keeps the border color it was given, so the accent is watched and re-applied, re-attaching on theme swaps.
    private ITheme watchedTheme;

    private void WatchAccent()
    {
        var manager = _application ? UIAppContext.Current?.ThemeManager : null;
        if (manager == null) return;

        manager.ThemeChanged -= OnThemeChangedForBorder;
        manager.ThemeChanged += OnThemeChangedForBorder;
        AttachAccentWatch(manager.CurrentTheme);
    }

    private void AttachAccentWatch(ITheme theme)
    {
        if (ReferenceEquals(watchedTheme, theme)) return;

        if (watchedTheme is AdamantiumComponent previous) previous.PropertyChanged -= OnAccentChanged;
        watchedTheme = theme;
        if (watchedTheme is AdamantiumComponent current) current.PropertyChanged += OnAccentChanged;
    }

    private void OnThemeChangedForBorder(object sender, ThemeChangedEventArgs e)
    {
        AttachAccentWatch(UIAppContext.Current?.ThemeManager?.CurrentTheme);
        ApplyBorder();
    }

    private void OnAccentChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property?.Name == "AccentColor") ApplyBorder();
    }

    private void StopWatchingAccent()
    {
        var manager = UIAppContext.Current?.ThemeManager;
        if (manager != null) manager.ThemeChanged -= OnThemeChangedForBorder;
        if (watchedTheme is AdamantiumComponent watched) watched.PropertyChanged -= OnAccentChanged;
        watchedTheme = null;
    }

    /// <summary>Extends the DWM frame into the client (shadow + accent outline) or retracts it. Live, so the border can
    /// be turned off after the window is open instead of only before it exists.</summary>
    private void ApplyBorder()
    {
        if (source == null || source.Handle == IntPtr.Zero || !chromeCustom) return;

        var edge = window.ShowWindowBorder ? 1 : 0;
        var margins = new Margins { Left = edge, Right = edge, Top = edge, Bottom = edge };
        Win32Interop.DwmExtendFrameIntoClientArea(source.Handle, ref margins);

        // DWMWA_BORDER_COLOR = 34; 0xFFFFFFFE is DWMWA_COLOR_NONE - "draw no border at all".
        var border = window.ShowWindowBorder ? AccentColorRef() : unchecked((int)0xFFFFFFFE);
        Win32Interop.DwmSetWindowAttribute(source.Handle, 34, ref border, sizeof(int));
    }

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);

    private static WindowStyleEx Set(WindowStyleEx style, WindowStyleEx bits, bool on)
        => on ? style | bits : style & ~bits;

    private void ApplyTransparency()
    {
        if (source == null || source.Handle == IntPtr.Zero) return;

        var opacity = double.IsNaN(window.WindowOpacity) ? 1.0 : window.WindowOpacity;
        _frameOpacity = (byte)Math.Clamp(opacity * 255, 0, 255);
        if (opacity >= 1.0 || _framesComposed)
        {
            return;
        }

        var alpha = (byte)Math.Clamp(opacity * 255, 0, 255);
        Win32Interop.SetLayeredWindowAttributes(source.Handle, 0, alpha, Win32Interop.LWA_ALPHA);
    }

    public void ShowWindow(WindowState windowState)
    {
        // An overlay must not take focus: showing it the ordinary way activates it, and activating something else in the
        // middle of a drag ends the drag it was put on screen to help with.
        var windowShowStyle = window.ActivateOnShow ? WindowShowStyle.Show : WindowShowStyle.ShowNoActivate;
        switch (windowState)
        {
            case WindowState.Maximized:
                windowShowStyle = WindowShowStyle.Maximize;
                break;
            case WindowState.Minimized:
                windowShowStyle = WindowShowStyle.Minimize;
                break;
        }
        Win32Interop.ShowWindow(source.Handle, windowShowStyle);
        // Shown where it was asked for, then laid over its screen.
        if (windowState == WindowState.FullScreen)
        {
            EnterFullScreen(WindowState.Normal);
        }
    }

    public void SetOwner(IWindow owner)
    {
        if (source == null || source.Handle == IntPtr.Zero)
        {
            return;
        }
        Win32Interop.SetWindowLong(source.Handle, WindowLongType.HwndParent, owner?.Handle ?? IntPtr.Zero);
        UpdateOverlayTraits();
    }

    public void UpdateModal()
    {
        if (source == null || source.Handle == IntPtr.Zero)
        {
            return;
        }
        if (Environment.CurrentManagedThreadId == windowThread)
        {
            ApplyModal();
            return;
        }
        Messages.SendMessage(source.Handle, ModalMessage, IntPtr.Zero, IntPtr.Zero);
    }

    private IntPtr HandleModalMessage(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        ApplyModal();
        return IntPtr.Zero;
    }

    private void ApplyModal()
    {
        if (window.IsModal == blocking)
        {
            return;
        }
        blocking = window.IsModal;
        if (blocking)
        {
            UpdateBlocked();
            Win32Interop.EnumThreadWindows(Win32Interop.GetCurrentThreadId(), collectBlocked, IntPtr.Zero);
        }
        var block = blocking ? new IntPtr(1) : IntPtr.Zero;
        foreach (var blocked in blockedWindows)
        {
            Messages.SendMessage(blocked, BlockMessage, block, IntPtr.Zero);
        }
        if (!blocking)
        {
            blockedWindows.Clear();
            UpdateBlocked();
        }
    }

    private void UpdateBlocked()
    {
        var blocked = blockedBy > 0 && !blocking;
        if (blocked == disabledByBlock)
        {
            return;
        }
        disabledByBlock = blocked;
        if (blocked)
        {
            disabledElsewhere = Win32Interop.EnableWindow(source.Handle, false);
        }
        else if (!disabledElsewhere)
        {
            Win32Interop.EnableWindow(source.Handle, true);
        }
    }

    private bool CollectBlocked(IntPtr hWnd, IntPtr lParam)
    {
        if (hWnd != source.Handle)
        {
            blockedWindows.Add(hWnd);
        }
        return true;
    }

    private IntPtr HandleBlockMessage(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        blockedBy += wParam != IntPtr.Zero ? 1 : -1;
        UpdateBlocked();
        return IntPtr.Zero;
    }

    public void HideWindow()
    {
        Win32Interop.ShowWindow(source.Handle, WindowShowStyle.Hide);
    }

    public void Activate()
    {
        if (window == null || window.Handle == IntPtr.Zero) return;
        var hwnd = window.Handle;
        // Un-minimize first, through State as every restore goes; a minimized window can't be raised.
        if (chromeState == WindowState.Minimized)
            window.State = lastWindowState is WindowState.Maximized or WindowState.FullScreen
                ? lastWindowState
                : WindowState.Normal;
        // Request foreground the STANDARD way. When the calling process isn't already the foreground one (launched from a
        // background process, e.g. a shell/launcher), Windows deliberately refuses to steal focus and just flashes the
        // taskbar - and that's correct. The old topmost-toggle (HWND_TOPMOST -> HWND_NOTOPMOST) forced it above everything,
        // which left the window stuck on top: a click on another window couldn't send it to the back. Don't force it.
        Win32Interop.SetForegroundWindow(hwnd);
    }

    public System.Threading.Tasks.Task<string> CreateActivationTokenAsync() =>
        System.Threading.Tasks.Task.FromResult(GiveUpForeground());

    /// <summary>Lets any process come to the front, if this one may: Windows hands the right over so, with no token -
    /// empty when given, null when this process had none to give. Needs no window.</summary>
    internal static string GiveUpForeground() =>
        Win32Interop.AllowSetForegroundWindow(Win32Interop.AsfwAny) ? string.Empty : null;

    // Z-order only, NO activation: SWP_NOACTIVATE is precisely what keeps the mouse capture alive, so a drag can raise
    // the window it is heading for instead of being canceled by the OS revoking capture on a foreground change.
    public void RaiseWithoutActivation()
    {
        if (window == null || window.Handle == IntPtr.Zero) return;
        Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, 0, 0,
            SetWindowPosFlags.Nomove | SetWindowPosFlags.Nosize | SetWindowPosFlags.Noactivate | SetWindowPosFlags.Showwindow);
    }

    public IUIContext UIContext { get; }

    private void WindowOnStateChanged(object sender, StateChangedEventArgs e)
    {
        // The title-bar minimize comes through here, not SC_MINIMIZE, so record the state to restore to; only on a real
        // transition, so a repeated Minimized cannot overwrite it.
        if (e.State == WindowState.Minimized && chromeState != WindowState.Minimized)
            lastWindowState = chromeState;
        var previous = chromeState;
        chromeState = e.State;   // keep the WndProc snapshot current (this fires on every State change)
        switch (e.State)
        {
            // Over its screen already, it was minimized so: brought back as it is.
            case WindowState.FullScreen when _isFullScreen:
                Win32Interop.ShowWindow(window.Handle, ConvertStateToShowStyle(WindowState.Normal));
                return;
            case WindowState.FullScreen:
                EnterFullScreen(previous);
                return;
            // Minimized over its screen, it stays so: restored from the taskbar, it is over its screen again.
            case WindowState.Minimized:
                break;
            default:
                LeaveFullScreen(previous, e.State);
                break;
        }

        Win32Interop.ShowWindow(window.Handle, ConvertStateToShowStyle(e.State));
    }

    // A window that does not take activation when shown does not take it, nor hand it on, when restored or minimized.
    private WindowShowStyle ConvertStateToShowStyle(WindowState state)
    {
        switch (state)
        {
            case WindowState.Normal:
                return window.ActivateOnShow ? WindowShowStyle.ShowNormal : WindowShowStyle.ShowNormalNoActivate;
            case WindowState.Maximized:
                return WindowShowStyle.Maximize;
            case WindowState.Minimized:
                return window.ActivateOnShow ? WindowShowStyle.Minimize : WindowShowStyle.ShowMinNoActivate;
            default:
                return WindowShowStyle.ShowNormal;
        }
    }

    private void OnWindowClosed(object sender, EventArgs e)
    {
        StopWatchingAccent();
        ReleaseFrame();
        source.RemoveHook(CustomWndProc);
        UIContext.UIApplication.RemoveWindow(window);
        // Actually destroy the OS window. The custom-caption close raises Closed on the LOOP thread, but DestroyWindow must
        // run on the HWND's owning (pump/UI) thread - marshal it there (fire-and-forget; non-blocking from either thread).
        // Without this a secondary window's HWND lingered on screen with its WndProc hook already removed - a frozen,
        // never-closing window. (The native SC_CLOSE path used to destroy inline; that is now consolidated here.)
        if (window.Handle != IntPtr.Zero)
        {
            var closing = window;
            window.SetHandle(IntPtr.Zero);
            // Revoke the OLE drop target on the SAME (HWND-owning) thread and before the window dies - revoking after
            // DestroyWindow leaves the registration dangling on a handle the OS may hand to someone else.
            _ = _windowSystem.InvokeAsync(() =>
            {
                Automation.UiaBridge.Disconnect(closing);
                if (_application)
                {
                    DragDrop.UnregisterNativeDropTarget(closing);
                }

                source.Destroy();
            });
        }
    }

    // WM_GETOBJECT: a screen reader asking for the window's UI Automation root.
    private IntPtr HandleGetObject(WindowMessages message, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = (int)(long)lParam == Automation.UiaInterop.RootObjectId && window != null;
        return handled ? Automation.UiaBridge.Answer(window, source.Handle, wParam, lParam) : IntPtr.Zero;
    }

    private IntPtr CustomWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (messageTable.TryGetValue(msg, out var handler))
        {
            return handler((WindowMessages)msg, wParam, lParam, out handled);
        }

        return IntPtr.Zero;
    }

    // Window input arrives on the OS message thread. Raising the event below routes to controls and mutates/invalidates
    // the visual tree, which must NOT happen concurrently with the measure/arrange/render running on the loop thread.
    // The event args are built synchronously by the caller (capturing the message's transient state); only the raising
    // is marshaled onto the loop thread (drained at the start of Update). Order is preserved (a single FIFO queue).
    internal static void DispatchInput(Action raise)
    {
        if (UIApplication.Current?.Dispatcher is { } dispatcher) dispatcher.Post(raise);
        else raise();
    }

    // OS mouse messages carry PHYSICAL client px; the layout / hit-test work in logical DIP. Divide by the window's DPI
    // scale so the tracked position + reported GetPosition are logical (identity at 100%). Screen coords stay physical.
    private Vector2<double> ToLogical(Vector2<double> physicalClient)
    {
        var dpi = window.DpiScale;
        return new Vector2<double>(physicalClient.X / dpi.X, physicalClient.Y / dpi.Y);
    }

    // A DESKTOP point out of a Win32 message. Named, so the physical->typed step is visible at the boundary rather than
    // an implicit conversion somewhere downstream.
    private static PixelPoint ToPixel(Vector2<double> screen) => new(screen.X, screen.Y);


    // The OS move loop swallows mouse input, so WM_MOVING and WM_EXITSIZEMOVE are the only view of a caption drag (e.g.
    // dropping a torn-off window onto a tab strip). Marshaled to the loop thread.
    private IntPtr HandleMoving(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // lParam is the rectangle the OS is about to put the window at, so the position can be kept CURRENT through the
        // whole gesture instead of only at its end. Anything that draws from where the window is on the desktop needs
        // that: a mica backdrop maps the wallpaper through the window's position, and updated only on release it sat
        // frozen for the whole drag and then jumped - the one thing that gives away that it is not really the desktop.
        var rect = Marshal.PtrToStructure<RECT>(lParam);

        // The live copy is written HERE, on the thread the message arrived on, because anything drawn from the window's
        // position needs it now. The property update and the event still go through the loop thread, where the property
        // system and the visual tree live - so the fast copy and the correct copy each go the way they must.
        window.UpdateLivePosition(rect.Left, rect.Top);

        // ...and remembered as the PENDING position, which is what anything drawn from the window's place should use
        // until the move completes: this rectangle is where the window is about to be, and asking the OS meanwhile only
        // returns where it still is. Cleared on WM_EXITSIZEMOVE.
        var client = ClientOffsetFrom(rect);
        System.Threading.Volatile.Write(ref _pendingMovePacked, PackPoint(client));
        DispatchInput(() =>
        {
            window.UpdatePositionFromPlatform(rect.Left, rect.Top);
            window.RaiseWindowMoving();
        });

        handled = false;   // let DefWindowProc go on moving the window
        return IntPtr.Zero;
    }

    /// <summary>The gesture has begun: mark it, and seed the pending position so the drag never falls through to
    /// ClientToScreen (see ProvideLivePosition).</summary>
    private IntPtr HandleEnterSizeMove(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        if (window is Controls.WindowBase moving) moving.IsBeingMoved = true;

        var origin = new NativePoint { X = 0, Y = 0 };
        if (Win32Interop.ClientToScreen(window.Handle, ref origin))
        {
            System.Threading.Volatile.Write(ref _pendingMovePacked,
                PackPoint(new Core.PixelPoint(origin.X, origin.Y)));
        }

        handled = false;   // the OS still runs the move loop
        return IntPtr.Zero;
    }

    private IntPtr HandleExitSizeMove(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // Where the OS actually left it. Left/Top otherwise still hold whatever WE last assigned - the move loop is
        // invisible to managed code - so anything that reads a window's position afterwards (a saved layout, say)
        // wrote down where it USED to be.
        System.Threading.Volatile.Write(ref _pendingMovePacked, NoPendingMove);   // the gesture is over; ask the OS again from here on
        if (window is Controls.WindowBase moved) moved.IsBeingMoved = false;

        Win32Interop.GetWindowRect(window.Handle, out var rect);
        DispatchInput(() =>
        {
            window.UpdatePositionFromPlatform(rect.Left, rect.Top);
            window.RaiseWindowMoveCompleted();
        });

        handled = false;
        return IntPtr.Zero;
    }

    private IntPtr HandleActivate(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var state = Messages.GetWindowActivationState(wParam);
        // Activation touches focus (FocusManager), the window's IsActive + the app's active-window - all loop-owned
        // managed state that must not be mutated straight off the OS message thread. Marshal it like the input handlers.
        switch (state)
        {
            case WindowActivation.Active:
            case WindowActivation.ClickActive:
                DispatchInput(HandleActivation);
                break;

            case WindowActivation.Inactive:
                DispatchInput(HandleDeactivation);
                break;
        }

        handled = false;
        return IntPtr.Zero;
    }

    private IntPtr HandleNcButtonDown(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var ht = (NcHitTest)(Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32());
        window.StateChanged -= WindowOnStateChanged;
        switch (ht)
        {
            case NcHitTest.Close:
                window.Close();
                break;
            // case NcHitTest.Minbutton:
            //     window.State = WindowState.Minimized;
            //     break;
            // case NcHitTest.Maxbutton:
            //     window.State = WindowState.Maximized;
            //     break;
        }
        handled = true;
        window.StateChanged += WindowOnStateChanged;
        return Win32Interop.DefWindowProc(window.Handle, windowMessage, wParam, lParam);
    }

    private IntPtr HandleNcHittest(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // Input-transparent windows must answer HTTRANSPARENT here; WS_EX_TRANSPARENT alone loses to an HTCLIENT answer.
        if (window.TransparentToInput)
        {
            handled = true;
            return (IntPtr)(int)NcHitTest.Transparent;
        }

        if (!chromeCustom)
        {
            // Native frame: let the OS decide the hit region; remember whether it's a sizing frame so HandleSetCursor
            // hands the resize cursor back to DefWindowProc.
            var native = Win32Interop.DefWindowProc(window.Handle, WindowMessages.Nchittest, wParam, lParam);
            var nativeHt = (NcHitTest)(Environment.Is64BitProcess ? native.ToInt64() : native.ToInt32());
            isOverSizeFrame = nativeHt != NcHitTest.Client;
            handled = false;
            return native;
        }

        // Custom chrome: WM_NCCALCSIZE removed the OS frame, so the OS reports HTCLIENT everywhere. Re-create the resize
        // borders ourselves (a margin along each edge -> HTLEFT/HTTOP/... so DefWindowProc still runs the native resize
        // loop + Aero Snap). Everything else is HTCLIENT: the managed content (title bar included) gets the mouse, and a
        // caption drag is a managed DragMove(). No resizing while maximized or when ResizeMode forbids it.
        var pt = Messages.PointFromLParam(lParam);   // SCREEN coordinates
        Win32Interop.GetWindowRect(window.Handle, out var r);

        var result = NcHitTest.Client;
        var canResize = chromeResizeMode == WindowResizeMode.CanResize &&
                        chromeState is not (WindowState.Maximized or WindowState.FullScreen);
        if (canResize)
        {
            var margin = Win32Interop.GetSystemMetrics(SystemMetrics.Cxframe) +
                         Win32Interop.GetSystemMetrics(SystemMetrics.Cxpaddedborder);
            if (margin < 6) margin = 6;
            var left = pt.X < r.Left + margin;
            var right = pt.X >= r.Right - margin;
            var top = pt.Y < r.Top + margin;
            var bottom = pt.Y >= r.Bottom - margin;
            if (top && left) result = NcHitTest.Topleft;
            else if (top && right) result = NcHitTest.Topright;
            else if (bottom && left) result = NcHitTest.Bottomleft;
            else if (bottom && right) result = NcHitTest.Bottomright;
            else if (left) result = NcHitTest.Left;
            else if (right) result = NcHitTest.Right;
            else if (top) result = NcHitTest.Top;
            else if (bottom) result = NcHitTest.Bottom;
        }
        else if (chromeResizeMode == WindowResizeMode.CanResizeWithGrip &&
                 chromeState is not (WindowState.Maximized or WindowState.FullScreen))
        {
            // Grip-only resize (the fully-custom-chrome mode): NO edge borders - the bottom-right ResizeGripper is the
            // ONLY sizing region. A point in its published rect hit-tests as the bottom-right corner, so WS_THICKFRAME's
            // native resize runs from the grip. Plain-Rect read (thread-safe), like CaptionDragRect below.
            var dpi = window.DpiScale;
            var gripDip = new Vector2<double>((pt.X - r.Left) / dpi.X, (pt.Y - r.Top) / dpi.Y);
            if (window.ResizeGripRect.Contains(gripDip)) result = NcHitTest.Bottomright;
        }

        // The caption stays HTCLIENT: TitleBar starts the native drag itself, so content over the title bar keeps clicks.

        isOverSizeFrame = result == NcHitTest.Left || result == NcHitTest.Right || result == NcHitTest.Top ||
                          result == NcHitTest.Bottom || result == NcHitTest.Topleft || result == NcHitTest.Topright ||
                          result == NcHitTest.Bottomleft || result == NcHitTest.Bottomright;
        handled = true;
        return (IntPtr)(int)result;
    }

    private IntPtr HandleNcCalcSize(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // Native frame, or the FALSE form (a single RECT we don't touch): let the OS compute the non-client area.
        if (!chromeCustom || wParam == IntPtr.Zero)
        {
            handled = false;
            return Win32Interop.DefWindowProc(window.Handle, windowMessage, wParam, lParam);
        }

        // Custom chrome: the whole window is client while WS_THICKFRAME keeps resize, snap and shadow. IsZoomed, not the
        // cached chromeState, which lags when a caption drag restores a maximized window.
        // Over its screen it has no frame to be oversized by, whatever the OS says of its zoom.
        if (Win32Interop.IsZoomed(window.Handle) && !_isFullScreen)
        {
            // A maximized WS_THICKFRAME window is oversized by the frame on every edge (positioned at -frame), so a full
            // client would spill off-screen / under the taskbar. Inset by the frame thickness so the client == work area.
            // Touch ONLY rgrc[0] (the proposed rect, at offset 0) as a bare RECT - NOT the whole NCCALCSIZE_PARAMS: its
            // lppos field is a NATIVE POINTER, and writing the struct back would clobber it, sending the OS into a spin.
            var fx = Win32Interop.GetSystemMetrics(SystemMetrics.Cxframe) +
                     Win32Interop.GetSystemMetrics(SystemMetrics.Cxpaddedborder);
            var fy = Win32Interop.GetSystemMetrics(SystemMetrics.Cyframe) +
                     Win32Interop.GetSystemMetrics(SystemMetrics.Cxpaddedborder);
            var rect = Marshal.PtrToStructure<RECT>(lParam);
            rect.Left += fx;
            rect.Right -= fx;
            rect.Top += fy;
            rect.Bottom -= fy;
            Marshal.StructureToPtr(rect, lParam, false);
        }

        handled = true;
        return IntPtr.Zero;
    }

    // Floor the drag-resize track size so a custom-chrome window can't be shrunk until the caption is crushed. Only the
    // MIN track is set; the OS-proposed maximize size/position are left alone (so maximize still fits the work area).
    // No lockable property read here (chromeMinWidth/Height were cached at SetWindow; DpiScale is non-locking).
    private IntPtr HandleGetMinMaxInfo(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        if (!chromeCustom)
        {
            handled = false;
            return Win32Interop.DefWindowProc(window.Handle, windowMessage, wParam, lParam);
        }
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        var dpi = window.DpiScale;
        mmi.ptMinTrackSize.X = (int)(chromeMinWidth * dpi.X);
        mmi.ptMinTrackSize.Y = (int)(chromeMinHeight * dpi.Y);
        Marshal.StructureToPtr(mmi, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    private WindowState lastWindowState;
    // WM_CLOSE from outside - the task manager, a session ending, another process: closed the managed way, as SC_CLOSE.
    // Left to the default, it destroyed the HWND under a window the application still drew and waited on, and the process
    // never exited.
    private IntPtr HandleClose(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        window.Close();
        return IntPtr.Zero;
    }

    private IntPtr HandleSysCommand(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var command = (SystemCommands)(Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32());
        var p = Messages.PointFromLParam(lParam);
        window.StateChanged -= WindowOnStateChanged;
        switch (command)
        {
            case SystemCommands.CLOSE:
                // Managed close; OnWindowClosed does the HWND teardown (RemoveHook + RemoveWindow + DestroyWindow).
                window.Close();
                break;
            case SystemCommands.MOVE:
                Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, (int)p.X, (int)p.Y, (int)window.Width,
                    (int)window.Height, SetWindowPosFlags.Asyncwindowpos | SetWindowPosFlags.Nosize);
                break;
            // Sent by anyone - the shell, another process - though the style offers neither: refused as the buttons are.
            case SystemCommands.MAXIMIZE when !AllowsMaximize(chromeResizeMode):
            case SystemCommands.MINIMIZE when chromeResizeMode == WindowResizeMode.NoResize:
            // SC_SIZE carries the edge in its low bits.
            case var sizing when ((uint)sizing & 0xFFF0) == (uint)SystemCommands.SIZE &&
                                 chromeResizeMode is WindowResizeMode.NoResize or WindowResizeMode.CanMinimize:
                break;
            case SystemCommands.MAXIMIZE:
                LeaveFullScreen(chromeState, WindowState.Maximized);
                chromeState = WindowState.Maximized;
                window.State = WindowState.Maximized;
                Win32Interop.ShowWindow(window.Handle, WindowShowStyle.Maximize);
                break;
            case SystemCommands.MINIMIZE:
                lastWindowState = chromeState;
                chromeState = WindowState.Minimized;
                window.State = WindowState.Minimized;
                Win32Interop.ShowWindow(window.Handle, WindowShowStyle.Minimize);
                break;
            case SystemCommands.RESTORE:
                // From the taskbar a minimized window comes back as it went: maximized, or over its screen still -
                // its frame is off, and it is restored where it was.
                if (chromeState != WindowState.Minimized ||
                    lastWindowState is not (WindowState.Maximized or WindowState.FullScreen))
                {
                    lastWindowState = WindowState.Normal;
                }

                if (lastWindowState == WindowState.FullScreen)
                {
                    chromeState = WindowState.FullScreen;
                    window.State = WindowState.FullScreen;
                    Win32Interop.ShowWindow(window.Handle, WindowShowStyle.Restore);
                    break;
                }

                LeaveFullScreen(chromeState, lastWindowState);
                var style = ConvertStateToShowStyle(lastWindowState);
                chromeState = lastWindowState;
                window.State = lastWindowState;
                Win32Interop.ShowWindow(window.Handle, style);
                break;
            default:
                Win32Interop.DefWindowProc(window.Handle, windowMessage, wParam, lParam);
                break;
        }
        window.StateChanged += WindowOnStateChanged;
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleResize(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        if (chromeState == WindowState.Minimized)
        {
            return IntPtr.Zero;
        }

        // WM_SIZE's type tells us when the OS itself changed the maximize state (Aero Snap, drag-to-maximize, a caption
        // restore-drag) - paths that never go through our button/SysCommand. Sync window.State so StateChanged fires and
        // the title bar's maximize<->restore glyph follows; otherwise it sticks on the state it had before the drag.
        var sizeType = Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32();
        WindowState? osState = sizeType switch
        {
            // Over its screen, laid there restored: no state of the OS's to follow.
            _ when _isFullScreen => null,
            0 => WindowState.Normal,      // SIZE_RESTORED
            2 => WindowState.Maximized,   // SIZE_MAXIMIZED
            _ => null                     // SIZE_MINIMIZED etc. - handled elsewhere / not a caption-drag case
        };

        ReportOsSize(osState);
        return IntPtr.Zero;
    }

    private void ReportOsSize(WindowState? osState)
    {
        // Read here, applied on the loop thread: the size setters reach the renderer and layout, which must not race it.
        Win32Interop.GetWindowRect(window.Handle, out var rect);
        Win32Interop.GetClientRect(window.Handle, out var client);
        var w = rect.Width;
        var h = rect.Height;
        var cw = client.Width;   // physical client px
        var ch = client.Height;

        DispatchInput(() =>
        {
            // Asked to open over its screen, it is restored on the way there: not a state of the OS's to take.
            if (osState.HasValue && window.State != osState.Value &&
                !(window.State == WindowState.FullScreen && osState == WindowState.Normal))
            {
                // Detach the managed->OS driver first so this OS-originated sync doesn't bounce back into ShowWindow.
                window.StateChanged -= WindowOnStateChanged;
                chromeState = osState.Value;
                window.State = osState.Value;
                window.StateChanged += WindowOnStateChanged;
            }

            window.Width = w;
            window.Height = h;
            // These writes REPORT what the OS did; they do not ask for anything. Say so, or SetSize takes them for a
            // request and pushes them back - and since they are marshaled here (a frame or more after the message), the
            // number it pushes is already stale, the OS resizes to it, reports THAT, and the window shakes for good.
            _reportingOsSize = true;
            // ClientWidth/Height logical (DIP) = physical / DPI, by the scale in force when this runs on the loop thread.
            window.UpdateClientSizeFromPlatform(cw / window.DpiScale.X, ch / window.DpiScale.Y);
            _reportingOsSize = false;
        });
    }

    // Light/dark switches arrive as a WM_SETTINGCHANGE broadcast with "ImmersiveColorSet" in lParam.
    private IntPtr HandleSettingChange(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = false;   // a broadcast: other windows and the default handler still want it

        var area = lParam == IntPtr.Zero ? null : System.Runtime.InteropServices.Marshal.PtrToStringUni(lParam);

        // The same broadcast carries the WALLPAPER change (wParam SPI_SETDESKWALLPAPER), which is the one moment a
        // backdrop material has to re-read the picture: it is cached precisely because it never changes on its own.
        // Told, not polled, exactly like the appearance switch below - and the slideshow's page turn arrives this way too.
        if (wParam.ToInt64() == (long)SPI.SetDeskWallpaper || string.Equals(area, "WindowsThemeElement", StringComparison.Ordinal))
        {
            Core.DesktopWallpaper.RaiseChanged();
        }

        if (!string.Equals(area, "ImmersiveColorSet", StringComparison.Ordinal)) return IntPtr.Zero;

        // Setting this is the whole reaction: SystemAppearance raises its own change, the theme manager re-resolves the
        // application's variant if it is following the system, and the subtrees that asked to follow it are re-styled.
        // A variant switch, so no template is rebuilt - the OS turning night is a color write per palette key.
        Core.Resources.SystemAppearance.PrefersDark = Win32Interop.SystemPrefersDarkAppearance();
        return IntPtr.Zero;
    }

    // wParam packs the new DPI and lParam the suggested rect; the rect is applied here on the owning thread, the scale on
    // the loop thread.
    private IntPtr HandleDpiChanged(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        var packed = wParam.ToInt64();
        var dpiX = (uint)(packed & 0xFFFF);
        var dpiY = (uint)((packed >> 16) & 0xFFFF);

        // Update DpiScale (loop thread) BEFORE SetWindowPos: SetWindowPos synchronously fires WM_SIZE -> HandleResize,
        // which marshals ClientWidth = physical / DpiScale. Queuing the scale update ahead of it (one FIFO) makes that
        // divide use the NEW scale. Setting DpiScale also fires DpiChanged -> the renderer re-scales RenderScale.
        var scale = new Vector2<double>(dpiX / 96.0, dpiY / 96.0);
        DispatchInput(() => window.DpiScale = scale);

        var r = Marshal.PtrToStructure<RECT>(lParam);
        Win32Interop.SetWindowPos(window.Handle, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height,
            SetWindowPosFlags.Nozorder | SetWindowPosFlags.Noactivate);

        if (chromeState != WindowState.Minimized)
        {
            ReportOsSize(null);
        }

        return IntPtr.Zero;
    }

    private IntPtr HandleMonitorChange(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = false;
        if (window == null)
        {
            return IntPtr.Zero;
        }

        var now = Win32Interop.MonitorFromWindow(window.Handle, Win32Interop.MonitorDefaultToNearest);
        if (now != monitor || windowMessage == WindowMessages.Displaychange)
        {
            monitor = now;
            window.DisplayRefreshRate = WindowsDisplays.RefreshRateOf(now);
        }

        return IntPtr.Zero;
    }

    // The window's current-monitor DPI as a per-axis scale (1,1 = 96 DPI / 100%). Falls back to 1,1 if the query fails.
    private static Vector2<double> ReadDpiScale(IntPtr hwnd)
    {
        var monitor = Win32Interop.MonitorFromWindow(hwnd, Win32Interop.MonitorDefaultToNearest);
        if (Win32Interop.GetDpiForMonitor(monitor, Win32Interop.MdtEffectiveDpi, out var dpiX, out var dpiY) == 0 && dpiX > 0)
            return new Vector2<double>(dpiX / 96.0, dpiY / 96.0);
        return new Vector2<double>(1, 1);
    }

    // Decode WM_KEY*'s bit-packed LPARAM HERE, so the neutral input layer receives what the press MEANS (was it already
    // down, how many repeats) instead of a Win32 message parameter it would have to know how to unpack.
    private static KeyPressInfo DecodePress(IntPtr lParam)
    {
        var parameters = Messages.GetKeyParameters(lParam);
        return new KeyPressInfo
        {
            PreviousState = parameters.PreviousState == Adamantium.Win32.KeyStates.Down ? KeyState.Down : KeyState.Up,
            RepeatCount = parameters.RepeatCount,
            PhysicalKey = Win32ScanCodes.ToHidUsage(parameters.ScanCode, parameters.IsExtendedKey)
        };
    }

    private IntPtr HandleKeyDown(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var press = DecodePress(lParam);
        // ...to THIS window when nothing is focused: a window opens with no focused element, and a key dropped there
        // left the keyboard dead until something had been clicked. See KeyboardDevice.ProcessEvent.
        DispatchInput(() => UIContext.Keyboard.ProcessEvent(new RawKeyboardEventArgs((Key)Messages.GetKey(wParam),
            RawKeyboardEventType.KeyDown, press, UIContext.Keyboard.Modifiers, GetTimeStamp()), window));
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleKeyUp(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var press = DecodePress(lParam);
        DispatchInput(() => UIContext.Keyboard.ProcessEvent(new RawKeyboardEventArgs((Key)Messages.GetKey(wParam),
            RawKeyboardEventType.KeyUp, press, UIContext.Keyboard.Modifiers, GetTimeStamp()), window));
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleChar(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var character = Messages.GetChar(wParam);
        handled = true;
        if (char.IsHighSurrogate(character))
        {
            _highSurrogate = character;
            return IntPtr.Zero;
        }

        var text = char.IsLowSurrogate(character) && _highSurrogate != '\0'
            ? string.Concat(_highSurrogate, character)
            : character.ToString();
        _highSurrogate = '\0';
        //Ignoring system keys
        if (character >= 32)
        {
            DispatchText(text);
        }

        return IntPtr.Zero;
    }

    private IntPtr HandleImeStartComposition(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        PlaceInputMethodWindows();
        DispatchComposition(RawTextCompositionEventType.Started, string.Empty, 0);
        handled = false;
        return IntPtr.Zero;
    }

    private IntPtr HandleImeComposition(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var flags = (int)lParam;
        var context = ImmInterop.ImmGetContext(window.Handle);
        if (context != IntPtr.Zero)
        {
            PlaceInputMethodWindows(context);
            if ((flags & ImmInterop.ResultString) != 0)
            {
                var result = ImmInterop.GetString(context, ImmInterop.ResultString);
                if (result.Length > 0)
                {
                    DispatchText(result);
                }
            }

            if ((flags & ImmInterop.CompositionString) != 0)
            {
                var composition = ImmInterop.GetString(context, ImmInterop.CompositionString);
                var cursor = (flags & ImmInterop.CursorPosition) != 0
                    ? ImmInterop.GetCursorPosition(context)
                    : composition.Length;
                DispatchComposition(RawTextCompositionEventType.Changed, composition, Math.Clamp(cursor, 0, composition.Length));
            }

            ImmInterop.ImmReleaseContext(window.Handle, context);
        }

        handled = false;
        return IntPtr.Zero;
    }

    private IntPtr HandleImeEndComposition(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        DispatchComposition(RawTextCompositionEventType.Ended, string.Empty, 0);
        handled = false;
        return IntPtr.Zero;
    }

    private IntPtr HandleImeChar(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        return IntPtr.Zero;
    }

    private void PlaceInputMethodWindows()
    {
        var context = ImmInterop.ImmGetContext(window.Handle);
        if (context == IntPtr.Zero)
        {
            return;
        }

        PlaceInputMethodWindows(context);
        ImmInterop.ImmReleaseContext(window.Handle, context);
    }

    private void PlaceInputMethodWindows(nint context)
    {
        var caret = window.InputMethodCaret;
        if (caret.Width <= 0 && caret.Height <= 0)
        {
            return;
        }

        var scale = window.DpiScale;
        var left = (int)Math.Round(caret.X * scale.X);
        var top = (int)Math.Round(caret.Y * scale.Y);
        var right = (int)Math.Round(caret.Right * scale.X);
        var bottom = (int)Math.Round(caret.Bottom * scale.Y);
        ImmInterop.ImmSetCompositionWindow(context, new ImmCompositionForm { Style = ImmInterop.PointStyle, X = left, Y = top });
        ImmInterop.ImmSetCandidateWindow(context, new ImmCandidateForm
        {
            Style = ImmInterop.ExcludeStyle,
            X = left,
            Y = bottom,
            Left = left,
            Top = top,
            Right = right,
            Bottom = bottom
        });
    }

    private void DispatchText(string text) =>
        DispatchInput(() => UIContext.Keyboard.ProcessEvent(new RawTextInputEventArgs(text,
            UIContext.Keyboard.Modifiers, GetTimeStamp())));

    private void DispatchComposition(RawTextCompositionEventType type, string text, int cursor) =>
        DispatchInput(() => UIContext.Keyboard.ProcessEvent(new RawTextCompositionEventArgs(type, text, cursor,
            UIContext.Keyboard.Modifiers, GetTimeStamp()) { IsShownBySystem = true }));

    private IntPtr HandleMouseMove(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // RELATIVE mouse mode (mouse-look): synthesize a RawMouseMove delta from the physical move and re-center the
        // cursor, so the universe gets unbounded relative motion (the cursor never reaches the window edge). The normal
        // pointer move is suppressed while looking - the cursor is hidden and pinned to the center.
        if (_relativeActive)
        {
            Win32Interop.GetCursorPos(out var cur);
            var dx = cur.X - _recenterScreen.X;
            var dy = cur.Y - _recenterScreen.Y;
            if (dx != 0 || dy != 0)
            {
                Win32Interop.SetCursorPos(_recenterScreen.X, _recenterScreen.Y);
                var rawArgs = new RawMouseDeltaEventArgs(new Vector2<double>(dx, dy), window,
                    WindowsMouseDeviceExtension.GetKeyModifiers(windowMessage, wParam, UIContext.Keyboard), GetTimeStamp());
                DispatchInput(() => UIContext.Pointers.ProcessDelta(rawArgs));
            }
            handled = true;
            return IntPtr.Zero;
        }

        if (!trackMouse)
        {
            var tm = new TRACKMOUSEEVENT
            {
                cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)),
                dwFlags = 2, // we are tracking only MouseLease event
                hwndTrack = window.Handle,
                dwHoverTime = 0,
            };
            trackMouse = true;
            Win32Interop.TrackMouseEvent(ref tm);
        }
        var eventArgs = new RawPointerEventArgs(RawPointerEventType.Move, window, PointerAt(lParam),
            WindowsMouseDeviceExtension.GetKeyModifiers(windowMessage, wParam, UIContext.Keyboard), GetTimeStamp());
        DispatchInput(() => UIContext.Pointers.ProcessEvent(eventArgs));
        // A drag's override cursor: WM_SETCURSOR barely fires while the mouse is captured, so re-assert the override on
        // every move here (the reliable path) - otherwise the drop-effect cursor (Move / Copy / No) never shows.
        if (UIContext.CursorState.Override is { } dragCursor) Cursor.Platform?.Apply(dragCursor);
        handled = true;
        return IntPtr.Zero;
    }

    private Vector2<double> PointerAt(IntPtr lParam)
    {
        // While looking, the messages tell of the center the cursor is pinned to: the pointer stays where it vanished.
        if (!_relativeActive)
        {
            _pointerAt = ToLogical(Messages.PointFromLParam(lParam));
        }

        return _pointerAt;
    }

    private IntPtr HandleMouseLeave(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        trackMouse = false;
        var eventArgs = new RawPointerEventArgs(RawPointerEventType.LeaveWindow, window, Vector2<double>.Zero,
            UIContext.Keyboard.Modifiers, GetTimeStamp());
        DispatchInput(() => UIContext.Pointers.ProcessEvent(eventArgs));
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleMouseLeftButtonDown(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var modifiers = WindowsMouseDeviceExtension.GetKeyModifiers(windowMessage, wParam, UIContext.Keyboard);
        var eventType = WindowsMouseDeviceExtension.EventTypeFromMessage(windowMessage, wParam, out var button);
        var eventArgs = new RawPointerEventArgs(eventType, window, PointerAt(lParam),
            modifiers, GetTimeStamp()) { ChangedButton = button };
        DispatchInput(() => UIContext.Pointers.ProcessEvent(eventArgs));

        // OS capture while any button is down (from wParam), so a release outside the window still arrives; set here on
        // the pump thread, independent of the mouse pointer's capture, which the loop thread sets later.
        var anyButton = InputModifiers.LeftMouseButton | InputModifiers.RightMouseButton |
            InputModifiers.MiddleMouseButton | InputModifiers.X1MouseButton | InputModifiers.X2MouseButton;
        var buttonDown = (modifiers & anyButton) != 0;
        if (buttonDown != osMouseCaptured)
        {
            osMouseCaptured = buttonDown;
            SetMouseCapture(buttonDown);
        }

        handled = true;
        return IntPtr.Zero;
    }

    // Platform-specific OS capture (the shared "when" lives in PointerDevice.SyncOsMouseCapture).
    public void SetMouseCapture(bool capture)
    {
        if (capture) Win32Interop.SetCapture(window.Handle);
        else Win32Interop.ReleaseCapture();
    }

    // The framework shows a long press itself (HoldIndicator, on Gestures.Holding); the system's own ring for it would be
    // a second cue, drawn where the framework does not know.
    private static void SwitchOffSystemHoldCue(IntPtr handle)
    {
        var off = 0;
        Win32Interop.SetWindowFeedbackSetting(handle, FeedbackType.TouchPressAndHold, 0, sizeof(int), ref off);
        Win32Interop.SetWindowFeedbackSetting(handle, FeedbackType.PenPressAndHold, 0, sizeof(int), ref off);
    }

    // A finger or a pen. Handled, the system makes no mouse messages of it; the mouse and a touchpad are left to
    // WM_MOUSE*, which the default handling makes of them.
    private IntPtr HandlePointer(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var eventArgs = WindowsPointerInput.Read(windowMessage, wParam, window, GetTimeStamp());
        handled = eventArgs != null;
        if (handled)
        {
            DispatchInput(() => UIContext.Pointers.ProcessEvent(eventArgs));
        }

        return IntPtr.Zero;
    }

    public PixelPoint ScreenToClient(PixelPoint screen)
    {
        var point = new NativePoint((int)screen.X, (int)screen.Y);
        Win32Interop.ScreenToClient(window.Handle, ref point);
        return new PixelPoint(point.X, point.Y);
    }

    public PixelPoint ClientToScreen(PixelPoint client)
    {
        var point = new NativePoint((int)client.X, (int)client.Y);
        Win32Interop.ClientToScreen(window.Handle, ref point);
        return new PixelPoint(point.X, point.Y);
    }

    // Called on the LOOP thread (from RenderTargetPanel via the window). Posts the enter/exit to the pump thread (cursor
    // hide/show + capture are HWND-thread-affine): enable in wParam; on disable the panel's RESTORE screen point packed
    // into lParam (two 32-bit ints in the 64-bit value), so the worker warps the cursor back without storing any position.
    public void SetRelativeMouseMode(bool enabled, PixelPoint restoreScreen)
    {
        if (window == null || window.Handle == IntPtr.Zero) return;
        var wp = enabled ? (IntPtr)1 : IntPtr.Zero;
        var lp = enabled ? IntPtr.Zero
            : (IntPtr)(((long)(int)restoreScreen.X << 32) | (uint)(int)restoreScreen.Y);
        Messages.PostMessage(window.Handle, RelativeModeMessage, wp, lp);
    }

    // Pump thread. Enter: hide the cursor, hold OS capture (moves keep arriving even at the window edge) and center it;
    // HandleMouseMove then feeds the delta and re-centers. Exit: warp the cursor to the panel's restore point (where it
    // vanished, in screen coords), show it, and drop the capture unless a button drag still owns it.
    private IntPtr HandleRelativeModeMessage(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        if (window == null || window.Handle == IntPtr.Zero) return IntPtr.Zero;
        var enable = wParam != IntPtr.Zero;
        if (enable && !_relativeActive)
        {
            _relativeActive = true;
            Win32Interop.SetCapture(window.Handle);
            Win32Interop.ShowCursor(false);
            _recenterScreen = ClientCenterScreen();
            Win32Interop.SetCursorPos(_recenterScreen.X, _recenterScreen.Y);
            // Held with no button down - by a game, say - the pointer is nobody's: at the center, not over what was
            // clicked last.
            if (!osMouseCaptured)
            {
                var center = ScreenToClient(new PixelPoint(_recenterScreen.X, _recenterScreen.Y));
                _pointerAt = ToLogical(new Vector2<double>(center.X, center.Y));
            }
        }
        else if (!enable && _relativeActive)
        {
            _relativeActive = false;
            var lp = (long)lParam;
            Win32Interop.SetCursorPos((int)(lp >> 32), (int)lp);
            Win32Interop.ShowCursor(true);
            if (!osMouseCaptured) Win32Interop.ReleaseCapture();
        }
        return IntPtr.Zero;
    }

    public void SetInputMethodEnabled(bool enabled)
    {
        _inputMethodOff = !enabled;
        if (window == null || window.Handle == IntPtr.Zero) return;
        Messages.PostMessage(window.Handle, InputMethodMessage, enabled ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
    }

    private IntPtr HandleInputMethodMessage(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        if (window == null || window.Handle == IntPtr.Zero) return IntPtr.Zero;
        ImmInterop.ImmAssociateContextEx(window.Handle, IntPtr.Zero,
            wParam != IntPtr.Zero ? ImmInterop.AssociateDefault : 0);
        return IntPtr.Zero;
    }

    private NativePoint ClientCenterScreen()
    {
        Win32Interop.GetClientRect(window.Handle, out var rc);
        var center = new NativePoint((rc.Right - rc.Left) / 2, (rc.Bottom - rc.Top) / 2);
        Win32Interop.ClientToScreen(window.Handle, ref center);
        return center;
    }

    // Hands a caption drag to the OS move loop; posted, because the handoff must run on the HWND-owning thread.
    public void BeginMoveDrag()
    {
        if (window == null || window.Handle == IntPtr.Zero) return;
        Win32Interop.GetCursorPos(out var cur);
        var lp = (IntPtr)((cur.Y << 16) | (cur.X & 0xFFFF));
        Messages.PostMessage(window.Handle, BeginMoveDragMessage, IntPtr.Zero, lp);
    }

    // Runs on the HWND-owning thread (posted by BeginMoveDrag). ReleaseCapture drops our own button capture, then faking a
    // non-client caption press hands off to the OS modal move loop - in-thread, so it sees the held button and engages. A
    // maximized window is intentionally allowed: the native loop restores it under the cursor and keeps dragging.
    private IntPtr HandleBeginMoveDrag(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = true;
        if (window == null || window.Handle == IntPtr.Zero) return IntPtr.Zero;
        Win32Interop.ReleaseCapture();
        osMouseCaptured = false;
        Win32Interop.SendMessage(window.Handle, WindowMessages.Nclbuttondown, (IntPtr)(int)NcHitTest.Caption, lParam);
        return IntPtr.Zero;
    }

    private IntPtr HandleCaptureChanged(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        // lParam names the window that gained capture; taking our own capture is not losing it.
        if (lParam == window.Handle)
        {
            handled = true;
            return IntPtr.Zero;
        }

        // The OS revoked our capture. Drop the internal capture too so a captured control doesn't stay stuck believing
        // the drag is still live. Capture() re-routes input against the visual tree, so marshal it onto the loop thread
        // (the check runs there too - no cross-thread read of Captured).
        osMouseCaptured = false;
        DispatchInput(() => { if (UIContext.Pointers.MousePointer.Captured != null) UIContext.Pointers.MousePointer.Capture(null); });
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleMouseWheel(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        var eventArgs = new RawPointerWheelEventArgs(
            Messages.GetWheelDelta(wParam),
            window,
            _relativeActive ? _pointerAt : window.PointToClient(ToPixel(Messages.PointFromLParam(lParam))),
            WindowsMouseDeviceExtension.GetKeyModifiers(windowMessage, wParam, UIContext.Keyboard),
            GetTimeStamp(),
            windowMessage == WindowMessages.MouseHwheel);
        DispatchInput(() => UIContext.Pointers.ProcessEvent(eventArgs));
        handled = true;
        return IntPtr.Zero;
    }

    private IntPtr HandleSetCursor(WindowMessages windowMessage, IntPtr wParam, IntPtr lParam, out bool handled)
    {
        handled = false;
        if ((short)(long)lParam == (short)NcHitTest.Error)
        {
            return IntPtr.Zero;
        }
        Cursor.Platform?.Apply(UIContext.CursorState.Shown);   // a drag's override wins
        if (isOverSizeFrame)
        {
            return Win32Interop.DefWindowProc(window.Handle, windowMessage, wParam, lParam);
        }
        else
        {
            handled = true;
            return IntPtr.Zero;
        }
    }

    private static uint GetTimeStamp()
    {
        return unchecked((uint)Win32Interop.GetMessageTime());
    }

    private void HandleActivation() => window.BecomeActive(UIContext.UIApplication);

    private void HandleDeactivation() => window.StopBeingActive(UIContext.UIApplication);

}
