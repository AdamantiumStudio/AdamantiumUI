using System;
using System.Collections.Generic;
using System.Globalization;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Apple.QuartzCore;
using Adamantium.MacOS.AppKit;
using Adamantium.MacOS.CoreGraphics;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Platforms.MacOS.Accessibility;

using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>A window on macOS: an NSWindow whose content view hosts the CAMetalLayer the window is drawn into. AppKit
/// is called on the main thread; what it reports reaches the window on the loop thread.</summary>
public class MacOSWindowWorker : AdamantiumComponent, IWindowWorkerService, ITextInputTarget
{
    private const int DefaultWidth = 800;
    private const int DefaultHeight = 600;
    private const int WheelNotch = 120;
    private const int MinWidth = 320;
    private const int MinHeight = 120;
    private const double SmallestPinch = 0.01;

    private readonly MacOSPlatform _platform;
    private IWindow _window;
    private IntPtr _nsWindow;
    // Whether its resize mode lets AppKit's own control take it to a full screen; asked for one, it takes it anyway.
    private bool _allowsFullScreen;
    // What it comes back to as AppKit takes it off its full screen; null while it is not asked to.
    private WindowState? _afterFullScreen;
    private IntPtr _view;
    private IntPtr _delegate;
    private IntPtr _layer;
    private IntPtr _owner;
    private double _scale = 1;
    private volatile Placement _placement = new(Rect.Empty, default);
    private InputModifiers _buttons;
    private IntPtr _pressEvent;
    private bool _relativeMouse;
    private bool _wantsRelativeMouse;
    private bool _fingersRest;
    private volatile nint _number;
    private double _pinchNotches;
    private CGRect _restoreFrame;
    private bool _topmost;
    private volatile bool _closed;
    private volatile bool _hidesComposition;
    private MacOSModality _modality;

    public MacOSWindowWorker(IUIContext context, IWindowSystem windowSystem)
    {
        UIContext = context;
        _platform = (MacOSPlatform)windowSystem;
    }

    public IUIContext UIContext { get; }

    public Rect RestoreBounds => _placement.RestoreBounds;

    // Read on the main thread, asked for on any.
    private void UpdatePlacement()
    {
        var frame = NSWindow.FrameOf(_nsWindow);
        var client = TopLeftOf(NSWindow.ContentRectForFrame(_nsWindow, frame));
        var restore = IsMaximized && _restoreFrame.Size.Width > 0 ? _restoreFrame : frame;
        var corner = TopLeftOf(restore);
        _placement = new Placement(
            new Rect(corner.X, corner.Y, restore.Size.Width * _scale, restore.Size.Height * _scale),
            new PixelPoint((int)Math.Round(client.X), (int)Math.Round(client.Y)));
    }

    // In physical pixels of the desktop.
    private Vector2<double> TopLeftOf(CGRect frame) =>
        _platform.Screens.ToPixels(frame.Origin.X, frame.Origin.Y + frame.Size.Height);

    private bool IsFullScreen => (NSWindow.StyleMaskOf(_nsWindow) & NSWindowStyleMask.FullScreen) != 0;

    // AppKit calls every window that cannot be resized zoomed.
    private bool IsZoomed => (NSWindow.StyleMaskOf(_nsWindow) & NSWindowStyleMask.Resizable) != 0 &&
                             NSWindow.IsZoomed(_nsWindow);

    private bool IsMaximized => IsFullScreen || IsZoomed;

    // As the window server has it: on a full screen of its own, zoomed, or neither.
    private WindowState StateNow => IsFullScreen ? WindowState.FullScreen
        : IsZoomed ? WindowState.Maximized
        : WindowState.Normal;

    public void SetWindow(IWindow window)
    {
        // AppKit aborts the process over a window made on any other thread.
        if (!_platform.CheckAccess())
            throw new Exceptions.DispatcherException("A window is made on the main thread: use its WindowSystem");

        _window = window;
        _modality = new MacOSModality(_platform, window, Activate, TurnModal);
        TextInput = new MacOSTextInput(this);
        UIContext.Focus.Moved += OnFocusMoved;
        window.Closed += OnWindowClosed;

        var width = InitialExtent(window.ClientWidth, window.Width, DefaultWidth);
        var height = InitialExtent(window.ClientHeight, window.Height, DefaultHeight);
        var corner = _platform.Screens.ToPoints(double.IsNaN(window.Left) ? 0 : window.Left,
            double.IsNaN(window.Top) ? 0 : window.Top);
        var content = new CGRect(corner.X, corner.Y - height, width, height);

        var style = StyleFor(window);
        _nsWindow = NSWindow.Create(content, style);
        _allowsFullScreen = (style & NSWindowStyleMask.Resizable) != 0;
        NSWindow.SetAllowsFullScreen(_nsWindow, _allowsFullScreen);
        MoveTo(corner);
        NSWindow.SetTitle(_nsWindow, window.Title);
        if (window.UseCustomChrome && window.ActivateOnShow)
            NSWindow.HideTitleBar(_nsWindow);
        NSWindow.SetContentMinSize(_nsWindow, new CGSize(MinExtent(window.MinWidth, MinWidth),
            MinExtent(window.MinHeight, MinHeight)));
        NSWindow.SetContentMaxSize(_nsWindow, new CGSize(MaxExtent(window.MaxWidth), MaxExtent(window.MaxHeight)));

        _view = NSView.Create(MacOSContentView.Class, new CGRect(0, 0, width, height));
        ObjCManagedObject.Attach(_view, this);
        NSView.TrackMouse(_view);
        _layer = CAMetalLayer.Create();
        ApplyOverlayTraits(OverlayTraits.Of(window));
        NSView.SetLayer(_view, _layer);
        NSWindow.SetContentView(_nsWindow, _view);
        NSWindow.MakeFirstResponder(_nsWindow, _view);
        // Told before there was a window.
        NSTextInputContext.AllowOnlyRoman(NSTextInputContext.Of(_view), _hidesComposition);
        Report(FindWhetherTextIsTaken);

        _delegate = NSObject.New(MacOSWindowDelegate.Class);
        ObjCManagedObject.Attach(_delegate, this);
        NSWindow.SetDelegate(_nsWindow, _delegate);

        _scale = NSWindow.BackingScaleFactorOf(_nsWindow);
        // The size the window came to, not the one asked for: AppKit aligns a frame placed between pixels to them.
        var made = NSView.BoundsOf(_view).Size;
        SizeLayer(made.Width, made.Height);
        UpdatePlacement();

        window.SetHandle(_nsWindow);
        window.SetSurfaceHandle(_layer);
        window.DpiScale = new Vector2<double>(_scale, _scale);
        window.DisplayRefreshRate = RefreshRate();
        var frame = NSWindow.FrameOf(_nsWindow);
        window.Width = frame.Size.Width * _scale;
        window.Height = frame.Size.Height * _scale;
        window.UpdateClientSizeFromPlatform(made.Width, made.Height);

        if (window.Owner != null)
            ParentTo(window.Owner.Handle);

        // A titled window's corners are the ones the theme's windows follow; a bare one has its own, or none.
        if ((NSWindow.StyleMaskOf(_nsWindow) & NSWindowStyleMask.Titled) != 0)
            _platform.TakeWindowCornerRadius(_nsWindow, UIContext.UIApplication);
        UIContext.ThemeManager.ApplyCurrentTheme(window);
        UIContext.UIApplication.AddWindow(window);
        _platform.Register(this);
        DragDrop.RegisterNativeDropTarget(window);
        _platform.Register(_modality);
        window.OnSourceInitialized();
        window.StateChanged += WindowOnStateChanged;
        window.ResizeModeChanged += WindowOnResizeModeChanged;
    }

    public bool AppliesWindowOpacity => true;

    public void SetOwner(IWindow owner)
    {
        var handle = owner?.Handle ?? IntPtr.Zero;
        OnMainThread(() => ParentTo(handle));
    }

    public void UpdateModal() => _modality.Update();

    // While modal, AppKit's modal window: above the application's other windows, and no child of its owner - a child
    // window steps behind the mouse when dragged.
    private IntPtr _modalSession;

    private void TurnModal(bool modal) => OnMainThread(() =>
    {
        if (modal == (_modalSession != IntPtr.Zero))
            return;

        if (modal)
        {
            LeaveOwner();
            _modalSession = NSApplication.BeginModalSession(_nsWindow);
            return;
        }

        NSApplication.EndModalSession(_modalSession);
        _modalSession = IntPtr.Zero;
        JoinOwner();
    });

    public void SetTitle(string title) => OnMainThread(() => NSWindow.SetTitle(_nsWindow, title));

    public void SetPosition(double left, double top) => OnMainThread(() => MoveTo(_platform.Screens.ToPoints(left, top)));

    private void MoveTo(CGPoint topLeft)
    {
        var frame = NSWindow.FrameOf(_nsWindow);
        NSWindow.SetFrame(_nsWindow, frame with { Origin = new CGPoint(topLeft.X, topLeft.Y - frame.Size.Height) });
    }

    public void SetSize(double clientWidth, double clientHeight) => OnMainThread(() =>
    {
        var frame = NSWindow.FrameOf(_nsWindow);
        var content = NSWindow.ContentRectForFrame(_nsWindow, frame);
        var top = content.Origin.Y + content.Size.Height;
        var resized = new CGRect(content.Origin.X, top - clientHeight, clientWidth, clientHeight);
        NSWindow.SetFrame(_nsWindow, NSWindow.FrameRectForContent(_nsWindow, resized));
    });

    public void UpdateOverlayTraits()
    {
        var traits = OverlayTraits.Of(_window);
        OnMainThread(() => ApplyOverlayTraits(traits));
    }

    public void ShowWindow(WindowState windowState)
    {
        var activate = _window.ActivateOnShow;
        OnMainThread(() =>
        {
            // A newer ask than the one the window is leaving its full screen for: that one is not carried out after.
            if (windowState != WindowState.Minimized)
                _afterFullScreen = null;

            switch (windowState)
            {
                case WindowState.Minimized:
                    Minimize();
                    return;
                case WindowState.Maximized:
                    if (NSWindow.IsMiniaturized(_nsWindow))
                        NSWindow.Deminiaturize(_nsWindow);
                    Present(activate);
                    // Off its full screen, zoomed once AppKit is done taking it off.
                    if (IsFullScreen)
                        LeaveFullScreen(WindowState.Maximized);
                    else if (!IsZoomed)
                        NSWindow.Zoom(_nsWindow);
                    return;
                case WindowState.FullScreen:
                    if (NSWindow.IsMiniaturized(_nsWindow))
                        NSWindow.Deminiaturize(_nsWindow);
                    Present(activate);
                    if (!IsFullScreen)
                    {
                        // Whatever its resize mode, as on the other systems: a fixed window takes a full screen too.
                        NSWindow.SetAllowsFullScreen(_nsWindow, true);
                        NSWindow.ToggleFullScreen(_nsWindow);
                    }

                    return;
                default:
                    // From the Dock the window comes back as it went, zoomed or not, as a click on its Dock tile brings it.
                    if (NSWindow.IsMiniaturized(_nsWindow))
                        NSWindow.Deminiaturize(_nsWindow);
                    else if (IsFullScreen)
                        LeaveFullScreen(WindowState.Normal);
                    else if (IsZoomed)
                        NSWindow.Zoom(_nsWindow);
                    Present(activate);
                    return;
            }
        });
    }

    // On the main thread: off its full screen, to <paramref name="to"/> once AppKit has taken it off.
    private void LeaveFullScreen(WindowState to)
    {
        _afterFullScreen = to;
        NSWindow.ToggleFullScreen(_nsWindow);
    }

    /// <summary>AppKit has taken the window off its full screen: zoomed or not, or to the Dock, as it was asked to come
    /// back; allowed one again as its resize mode has it.</summary>
    internal void OnExitedFullScreen()
    {
        NSWindow.SetAllowsFullScreen(_nsWindow, _allowsFullScreen);
        var to = _afterFullScreen;
        _afterFullScreen = null;
        // To the Dock as it is, zoomed or not, so it comes back from there as it was.
        if (to is { } state && state != WindowState.Minimized && state == WindowState.Maximized != IsZoomed)
        {
            NSWindow.Zoom(_nsWindow);
        }

        OnResized();
        if (to == WindowState.Minimized)
        {
            // Once AppKit is done with the full screen it left, not from within its telling of it.
            _platform.InvokeAsync(() => OnMainThread(() =>
            {
                if (!NSWindow.IsMiniaturized(_nsWindow))
                    GoToDock();
            }));
        }
    }

    /// <summary>Whether the window server's number of the window is this; its handle when so.</summary>
    internal bool IsNumbered(nint number, out IntPtr handle)
    {
        handle = _nsWindow;
        return number > 0 && number == _number && handle != IntPtr.Zero;
    }

    private void Minimize()
    {
        // AppKit sends no window on a full screen of its own to the Dock: it comes off it first, as on the other systems a
        // minimized full screen window comes back as a window.
        if (IsFullScreen)
        {
            LeaveFullScreen(WindowState.Minimized);
            return;
        }

        GoToDock();
    }

    private void GoToDock()
    {
        LeaveOwner();
        NSWindow.OrderFront(_nsWindow);
        NSWindow.Miniaturize(_nsWindow);
        // At once, not when the delegate is told the window has arrived in the Dock.
        MacOSPlatform.DispatchInput(StopBeingActive);
    }

    private void Present(bool activate)
    {
        if (activate)
            NSWindow.MakeKeyAndOrderFront(_nsWindow);
        else
            NSWindow.OrderFront(_nsWindow);
        // It has one once it is on screen.
        _number = NSWindow.NumberOf(_nsWindow);
        JoinOwner();
        _platform.JoinOwned(_nsWindow);
    }

    internal void JoinIfOwnedBy(IntPtr owner)
    {
        if (_owner == owner && _nsWindow != IntPtr.Zero && NSWindow.IsVisible(_nsWindow) &&
            NSWindow.ParentOf(_nsWindow) != owner)
        {
            JoinOwner();
        }
    }

    internal void LeaveIfOwnedBy(IntPtr owner)
    {
        if (_owner == owner && _nsWindow != IntPtr.Zero)
            LeaveOwner();
    }

    public void HideWindow() => OnMainThread(() =>
    {
        LeaveRelativeMouse();
        LeaveOwner();
        _platform.LeaveOwned(_nsWindow);
        NSWindow.OrderOut(_nsWindow);
    });

    public void Activate() => OnMainThread(() =>
    {
        if (NSWindow.IsMiniaturized(_nsWindow))
            NSWindow.Deminiaturize(_nsWindow);
        NSApplication.Activate();
        NSWindow.MakeKeyAndOrderFront(_nsWindow);
        _platform.JoinOwned(_nsWindow);
    });

    public void RaiseWithoutActivation() => OnMainThread(() => NSWindow.OrderFront(_nsWindow));

    public void SetMouseCapture(bool capture)
    {
    }

    public PixelPoint ScreenToClient(PixelPoint screen)
    {
        var origin = _placement.ClientOrigin;
        return new PixelPoint(screen.X - origin.X, screen.Y - origin.Y);
    }

    public PixelPoint ClientToScreen(PixelPoint client)
    {
        var origin = _placement.ClientOrigin;
        return new PixelPoint(client.X + origin.X, client.Y + origin.Y);
    }

    // The cursor stays where it was let go of, so it comes back there by itself.
    public void SetRelativeMouseMode(bool enabled, PixelPoint restoreScreen) => OnMainThread(() =>
    {
        _wantsRelativeMouse = enabled;
        if (!enabled)
            LeaveRelativeMouse();
        else
            EnterRelativeMouse();
    });

    // The window takes the keyboard for it: a right press gives none, and it is by losing it that the cursor is let go of.
    // In an application that is not active it waits for that.
    private void EnterRelativeMouse()
    {
        if (_relativeMouse || !_wantsRelativeMouse || !NSApplication.IsActive)
            return;

        if (!NSWindow.IsKeyWindow(_nsWindow))
            NSWindow.MakeKeyAndOrderFront(_nsWindow);
        if (_relativeMouse || !NSWindow.IsKeyWindow(_nsWindow))
            return;

        BringCursorIn();
        _relativeMouse = true;
        _platform.IsMouseRelative = true;
        CGMouseCursor.AssociateWithMouse(false);
        NSCursor.Hide();
    }

    // The mouse's moves come to what the cursor is over, and it may be elsewhere when looking begins from the keyboard.
    private void BringCursorIn()
    {
        var client = NSWindow.ContentRectForFrame(_nsWindow, NSWindow.FrameOf(_nsWindow));
        var cursor = NSEvent.MouseLocation;
        var screens = NSScreen.All;
        if (screens.Length == 0 ||
            cursor.X >= client.Origin.X && cursor.X < client.Origin.X + client.Size.Width &&
            cursor.Y >= client.Origin.Y && cursor.Y < client.Origin.Y + client.Size.Height)
        {
            return;
        }

        var fromTop = NSScreen.FrameOf(screens[0]).Size.Height - (client.Origin.Y + client.Size.Height / 2);
        CGMouseCursor.Warp(new CGPoint(client.Origin.X + client.Size.Width / 2, fromTop));
    }

    private void LeaveRelativeMouse()
    {
        if (!_relativeMouse)
            return;

        _relativeMouse = false;
        _platform.IsMouseRelative = false;
        CGMouseCursor.AssociateWithMouse(true);
        NSCursor.Unhide();
    }

    public void SetInputMethodEnabled(bool enabled)
    {
        _hidesComposition = !enabled;
        OnMainThread(() =>
        {
            LeaveComposition(TextInput.Discard);
            // What types letters by composing them, as Chinese, is left out; dead keys are not.
            NSTextInputContext.AllowOnlyRoman(NSTextInputContext.Of(_view), !enabled);
        });
    }

    public void BeginMoveDrag() => OnMainThread(() =>
    {
        // Followed - a docking host aims by where the window is carried: it is carried here, so each step is told of.
        // The button may be held in another window - a tab torn out of it - which hands on what the mouse does.
        if (_window is Controls.WindowBase { IsMoveTracked: true })
        {
            if (_platform.Carried != null || !_platform.IsAnyWindowPressed())
                return;

            var at = NSEvent.MouseLocation;
            var origin = NSWindow.FrameOf(_nsWindow).Origin;
            _moveGrab = new CGPoint(at.X - origin.X, at.Y - origin.Y);
            _platform.Carried = this;
            return;
        }

        if (_pressEvent == IntPtr.Zero)
            return;

        // The drag keeps the mouse's release to itself, so the window is told of it here.
        NSWindow.PerformWindowDrag(_nsWindow, _pressEvent);
        OnPointer(_pressEvent, RawPointerEventType.Up, MouseButtons.Left);
    });

    // Where the pointer holds the window it carries, from the window's bottom-left in points; null when it carries none.
    private CGPoint? _moveGrab;

    // The window under the pointer, held where it was taken, and the followers told; main thread.
    internal void CarryUnderPointer()
    {
        var at = NSEvent.MouseLocation;
        var grab = _moveGrab.Value;
        var frame = NSWindow.FrameOf(_nsWindow);
        NSWindow.SetFrame(_nsWindow, frame with { Origin = new CGPoint(at.X - grab.X, at.Y - grab.Y) });
        Report(() => (_window as Controls.WindowBase)?.RaiseWindowMoving());
    }

    internal void EndCarrying()
    {
        _moveGrab = null;
        if (ReferenceEquals(_platform.Carried, this))
            _platform.Carried = null;
        Report(() => (_window as Controls.WindowBase)?.RaiseWindowMoveCompleted());
    }

    private MacOSDragDrop _dragDrop;

    internal IWindow Window => _window;

    /// <summary>Has the window told of drags that carry data of any of <paramref name="types"/>; main thread.</summary>
    internal void TakeDrops(MacOSDragDrop dragDrop, string[] types)
    {
        _dragDrop = dragDrop;
        NSDragging.Register(_view, types);
    }

    /// <summary>Starts a drag out of the window, with the button still down; the view it is from, zero when it does not
    /// start. Main thread.</summary>
    internal IntPtr BeginDrag(MacOSDragDrop dragDrop, IntPtr[] items, IntPtr image, CGSize size)
    {
        if (_nsWindow == IntPtr.Zero || _pressEvent == IntPtr.Zero)
            return IntPtr.Zero;

        _dragDrop = dragDrop;
        return NSDragging.Begin(_view, items, _pressEvent, image, size) ? _view : IntPtr.Zero;
    }

    /// <summary>Whether the left button is held since it was pressed in the window; main thread.</summary>
    internal bool IsPressed => _pressEvent != IntPtr.Zero;

    internal NSDragOperation AllowedDragOperations(bool withinApplication) =>
        _dragDrop?.AllowedOperations(withinApplication) ?? NSDragOperation.None;

    internal void OnDragEnded(NSDragOperation operation)
    {
        // The drag kept the mouse's release to itself.
        if (_pressEvent != IntPtr.Zero)
            OnPointer(_pressEvent, RawPointerEventType.Up, MouseButtons.Left);
        _dragDrop?.Ended(operation);
    }

    internal NSDragOperation OnDragOver(IntPtr info, bool entered)
    {
        if (!_closed && !_modality.IsBlocked && _dragDrop != null)
            return _dragDrop.Over(_window, info, entered);

        OnDragLeft();
        return NSDragOperation.None;
    }

    internal void OnDragLeft() => _dragDrop?.Leave(_window);

    internal bool OnDropped(IntPtr info)
    {
        if (!_closed && !_modality.IsBlocked && _dragDrop != null)
            return _dragDrop.Drop(_window, info);

        OnDragLeft();
        return false;
    }

    internal void OnPointer(IntPtr nsEvent, RawPointerEventType type, MouseButtons button)
    {
        var window = _window;
        if (window == null || _closed)
            return;

        var held = ButtonModifier(button);
        if (type == RawPointerEventType.Down)
            _buttons |= held;
        else if (type == RawPointerEventType.Up)
        {
            if (held != InputModifiers.None && (_buttons & held) == 0)
                return;   // told of already, when the window's drag began

            _buttons &= ~held;
        }

        // A release still goes to the window: what was pressed before the modal one opened is let go of.
        if (_modality.IsBlocked && type != RawPointerEventType.Up && type != RawPointerEventType.LeaveWindow)
        {
            if (type == RawPointerEventType.Down)
                _modality.ActivateBlocker();
            return;
        }

        if (_relativeMouse && type is RawPointerEventType.Move or RawPointerEventType.LeaveWindow)
        {
            if (type == RawPointerEventType.Move)
                ReportDelta(window, nsEvent);
            return;
        }

        if (type == RawPointerEventType.Down)
            LeaveComposition();

        if (type == RawPointerEventType.Down && button == MouseButtons.Left)
        {
            NSObject.Release(_pressEvent);
            _pressEvent = NSObject.Retain(nsEvent);
        }

        var args = new RawPointerEventArgs(type, window, PositionOf(nsEvent), Modifiers(nsEvent), TimeOf(nsEvent))
        {
            ChangedButton = button
        };
        if (type == RawPointerEventType.Up && button == MouseButtons.Left)
        {
            NSObject.Release(_pressEvent);
            _pressEvent = IntPtr.Zero;
        }

        Report(() =>
        {
            UIContext.Pointers.ProcessEvent(args);
            FindWhetherTextIsTaken();
        });
    }

    // What was on its way when the window closed goes nowhere.
    private void Report(Action raise) => MacOSPlatform.DispatchInput(() =>
    {
        if (!_closed)
            raise();
    });

    internal void OnScroll(IntPtr nsEvent)
    {
        var window = _window;
        if (window == null || _closed)
            return;

        var precise = NSEvent.HasPreciseScrollingDeltas(nsEvent);
        var perNotch = precise ? WheelNotch / 40.0 : WheelNotch;
        var position = PositionOf(nsEvent);
        var modifiers = Modifiers(nsEvent);
        var time = TimeOf(nsEvent);
        var across = NSEvent.ScrollingDeltaXOf(nsEvent);
        var down = NSEvent.ScrollingDeltaYOf(nsEvent);
        var vertical = (int)Math.Round(down * perNotch);
        var horizontal = (int)Math.Round(-across * perNotch);
        var pan = precise ? PanOf(nsEvent, window, position, modifiers, time, new Vector2<double>(across, down)) : null;
        if (pan == null && vertical == 0 && horizontal == 0)
            return;

        var blocked = _modality.IsBlocked;
        if (blocked && (pan == null || IsKeptFrom(pan.Type)))
            return;

        Report(() =>
        {
            if (pan != null && UIContext.Pointers.ProcessTrackpad(pan) || blocked)
                return;

            if (vertical != 0)
                UIContext.Pointers.ProcessEvent(
                    new RawPointerWheelEventArgs(vertical, window, position, modifiers, time, false));
            if (horizontal != 0 && !_closed)
                UIContext.Pointers.ProcessEvent(
                    new RawPointerWheelEventArgs(horizontal, window, position, modifiers, time, true));
        });
    }

    // The end of a gesture still goes to a window a modal one has come over, as a release does.
    private bool IsKeptFrom(RawTrackpadEventType type) => _modality.IsBlocked && type != RawTrackpadEventType.Completed;

    // Null for a wheel, which has no phases. Fingers put down begin the pan already: they stop what coasts under them.
    private RawTrackpadEventArgs PanOf(IntPtr nsEvent, IWindow window, Vector2<double> position,
        InputModifiers modifiers, uint time, Vector2<double> delta)
    {
        var phase = NSEvent.PhaseOf(nsEvent);
        var type = NSEvent.MomentumPhaseOf(nsEvent) != NSEventPhase.None ? RawTrackpadEventType.Inertia
            : phase == NSEventPhase.MayBegin ? RawTrackpadEventType.Started
            : phase == NSEventPhase.Began && _fingersRest ? RawTrackpadEventType.Delta
            : TypeOf(phase);
        _fingersRest = phase == NSEventPhase.MayBegin;
        if (type is not { } known)
            return null;

        // With the fingers, whichever way the system scrolls.
        return new RawTrackpadEventArgs(known, ManipulationKinds.Pan, window, position, modifiers, time)
        {
            Translation = NSEvent.IsDirectionInvertedFromDevice(nsEvent) ? delta : -delta
        };
    }

    private static RawTrackpadEventType? TypeOf(NSEventPhase phase) => phase switch
    {
        NSEventPhase.Began => RawTrackpadEventType.Started,
        NSEventPhase.Changed or NSEventPhase.Stationary => RawTrackpadEventType.Delta,
        NSEventPhase.Ended or NSEventPhase.Cancelled => RawTrackpadEventType.Completed,
        _ => null
    };

    internal void OnMagnify(IntPtr nsEvent)
    {
        var window = _window;
        if (window == null || _closed || TypeOf(NSEvent.PhaseOf(nsEvent)) is not { } type || IsKeptFrom(type))
            return;

        var scale = Math.Max(1 + NSEvent.MagnificationOf(nsEvent), SmallestPinch);
        var args = new RawTrackpadEventArgs(type, ManipulationKinds.Pinch, window, PositionOf(nsEvent),
            Modifiers(nsEvent), TimeOf(nsEvent)) { Scale = scale };
        Report(() =>
        {
            if (!UIContext.Pointers.ProcessTrackpad(args))
                TurnWheelByPinch(args);
        });
    }

    // What takes no pinch is zoomed by it as by the wheel with Control: a whole notch for every tenth, as some step once for
    // every event, however small.
    private void TurnWheelByPinch(RawTrackpadEventArgs e)
    {
        if (e.Type == RawTrackpadEventType.Started)
            _pinchNotches = 0;

        _pinchNotches += Math.Log(e.Scale) / Math.Log(1.1);
        var notches = (int)Math.Truncate(_pinchNotches);
        if (notches == 0)
            return;

        _pinchNotches -= notches;
        UIContext.Pointers.ProcessEvent(new RawPointerWheelEventArgs(notches * WheelNotch, e.RootComponent, e.Position,
            e.InputModifiers | InputModifiers.LeftControl, e.Timestamp));
    }

    internal void OnRotate(IntPtr nsEvent)
    {
        var window = _window;
        if (window == null || _closed || TypeOf(NSEvent.PhaseOf(nsEvent)) is not { } type || IsKeptFrom(type))
            return;

        var args = new RawTrackpadEventArgs(type, ManipulationKinds.Rotate, window, PositionOf(nsEvent),
            Modifiers(nsEvent), TimeOf(nsEvent)) { Rotation = -NSEvent.RotationOf(nsEvent) };
        Report(() => UIContext.Pointers.ProcessTrackpad(args));
    }

    private void ReportDelta(IWindow window, IntPtr nsEvent)
    {
        var moved = new Vector2<double>(NSEvent.DeltaXOf(nsEvent), NSEvent.DeltaYOf(nsEvent)) * _scale;
        if (moved == Vector2<double>.Zero)
            return;

        var args = new RawMouseDeltaEventArgs(moved, window, Modifiers(nsEvent), TimeOf(nsEvent));
        Report(() => UIContext.Pointers.ProcessDelta(args));
    }

    internal void OnKey(IntPtr nsEvent, bool down)
    {
        var window = _window;
        if (window == null || _closed || _modality.IsBlocked)
            return;

        var flags = NSEvent.ModifierFlagsOf(nsEvent);
        if (IsFullScreenShortcut(nsEvent, flags))
        {
            if (down && !NSEvent.IsRepeat(nsEvent) &&
                (NSWindow.StyleMaskOf(_nsWindow) & NSWindowStyleMask.Resizable) != 0)
            {
                NSWindow.ToggleFullScreen(_nsWindow);
            }

            return;
        }

        if (!down)
        {
            ReportKey(window, nsEvent, false, false);
            return;
        }

        if (IsEmojiShortcut(nsEvent, flags) && _takesText)
        {
            if (!NSEvent.IsRepeat(nsEvent))
                NSTextInputContext.ShowCharacters();
            return;
        }

        if (!_takesText || (flags & NSEventModifierFlags.Command) != 0 ||
            (flags & NSEventModifierFlags.Control) != 0 && !TextInput.IsComposing)
        {
            LeaveComposition();
            ReportKey(window, nsEvent, true, NSEvent.IsRepeat(nsEvent));
            ReportText(window, nsEvent, flags);
            return;
        }

        if (_focusMoved)
        {
            _focusMoved = false;
            TextInput.ForgetTyped();
        }

        var context = NSTextInputContext.Of(_view);
        if (!TextInput.Press(() => NSTextInputContext.HandleEvent(context, nsEvent),
                () => ReportKey(window, nsEvent, true, NSEvent.IsRepeat(nsEvent))))
        {
            ReportText(window, nsEvent, flags);
        }
    }

    // Straight from the key, past the input method.
    private void ReportText(IWindow window, IntPtr nsEvent, NSEventModifierFlags flags)
    {
        if ((flags & (NSEventModifierFlags.Command | NSEventModifierFlags.Control)) != 0)
            return;

        var text = NSEvent.CharactersOf(nsEvent);
        if (string.IsNullOrEmpty(text) || char.IsControl(text[0]) || (text[0] >= 0xF700 && text[0] <= 0xF8FF))
            return;

        var modifiers = Modifiers(nsEvent);
        var time = TimeOf(nsEvent);
        Report(() => UIContext.Keyboard.ProcessEvent(
            new RawTextInputEventArgs(text, modifiers, time), window));
    }

    /// <summary>What the input method makes of the keys; main thread.</summary>
    internal MacOSTextInput TextInput { get; private set; }

    private MacOSAccessibility _accessibility;

    /// <summary>The window's elements as the Mac's accessibility sees them, made when it first asks - on the main
    /// thread, as all it asks.</summary>
    internal MacOSAccessibility Accessibility => _view == IntPtr.Zero
        ? null
        : _accessibility ??= new MacOSAccessibility(
            () => (_window as UIComponent)?.GetAutomationPeer(), _view, ToAppKitPoints, ToDesktopPixels,
            _window.Dispatcher, onMainThread: _platform.RunOnMainThread);

    // A rectangle on the desktop in pixels from the top, as AppKit takes it: in points, from the bottom.
    private CGRect ToAppKitPoints(Rect pixels)
    {
        if (pixels.IsEmpty)
            return default;

        // Both corners, each on its own monitor: one spanning two of different scales is measured on both.
        var bottomLeft = _platform.Screens.ToPoints(pixels.X, pixels.Bottom);
        var topRight = _platform.Screens.ToPoints(pixels.Right, pixels.Y);
        return new CGRect(bottomLeft.X, bottomLeft.Y, Math.Max(0, topRight.X - bottomLeft.X), Math.Max(0, topRight.Y - bottomLeft.Y));
    }

    private PixelPoint ToDesktopPixels(CGPoint point)
    {
        var pixel = _platform.Screens.ToPixels(point.X, point.Y);
        return new PixelPoint((int)Math.Floor(pixel.X), (int)Math.Floor(pixel.Y));
    }

    // A letter held down where no text is typed - in a scene - repeats, with no accents offered for it.
    // Told on the loop thread, which the focus is on.
    private volatile bool _takesText;

    // Since the last key: what was typed is not before the caret.
    private volatile bool _focusMoved;

    // The composition the focused element was told of; loop thread.
    private int? _toldComposition;

    private void FindWhetherTextIsTaken() =>
        _takesText = CommandManager.EntryAround(UIContext.Focus.Focused as IUIComponent) != null;

    private void OnFocusMoved(object sender, FocusMovedEventArgs e)
    {
        FindWhetherTextIsTaken();
        _focusMoved = true;
        // What was composed was for where the focus was - and what may have been begun since is not.
        if (_toldComposition is not { } told)
            return;

        _toldComposition = null;
        Discard(told);
    }

    private void Discard(int composition) => OnMainThread(() =>
    {
        if (TextInput.CompositionNumber == composition)
            LeaveComposition(TextInput.Discard);
    });

    /// <summary>Where the input method puts its windows; main thread.</summary>
    internal CGRect CaretOnScreen
    {
        get
        {
            var caret = _window?.InputMethodCaret ?? default;
            var height = NSView.BoundsOf(_view).Size.Height;
            return NSTextInputContext.ToScreen(_view, new CGRect(caret.X, height - caret.Bottom, caret.Width, caret.Height));
        }
    }

    void ITextInputTarget.Type(string text)
    {
        var window = _window;
        if (_modality.IsBlocked)
            return;

        Report(() => UIContext.Keyboard.ProcessEvent(
            new RawTextInputEventArgs(text, InputModifiers.None, Now), window));
    }

    void ITextInputTarget.Compose(RawTextCompositionEventType type, string text, int cursor)
    {
        var window = _window;
        var number = TextInput.CompositionNumber;
        // What is typed into a password is not shown.
        var isShown = !_hidesComposition && (type == RawTextCompositionEventType.Ended || !_modality.IsBlocked);
        Report(() =>
        {
            _toldComposition = type == RawTextCompositionEventType.Ended ? null : number;
            if (isShown)
            {
                UIContext.Keyboard.ProcessEvent(
                    new RawTextCompositionEventArgs(type, text, cursor, InputModifiers.None, Now), window);
            }
        });
    }

    void ITextInputTarget.Erase(string text)
    {
        var window = _window;
        if (_modality.IsBlocked)
            return;

        Report(() =>
        {
            if (CommandManager.EntryAround(UIContext.Focus.Focused as IUIComponent)?.IsBeforeCaret(text) != true)
                return;

            var count = new StringInfo(text).LengthInTextElements;
            for (var i = 0; i < count; i++)
            {
                UIContext.Keyboard.ProcessEvent(BackspaceOf(RawKeyboardEventType.KeyDown), window);
                UIContext.Keyboard.ProcessEvent(BackspaceOf(RawKeyboardEventType.KeyUp), window);
            }
        });
    }

    private static RawKeyboardEventArgs BackspaceOf(RawKeyboardEventType type) => new(Key.BackSpace, type,
        new KeyPressInfo { RepeatCount = 1 }, InputModifiers.None, Now);

    private static uint Now => unchecked((uint)Environment.TickCount64);

    // What is composed stays as it is when the caret is about to go elsewhere.
    private void LeaveComposition() => LeaveComposition(TextInput.Commit);

    private void LeaveComposition(Action end)
    {
        if (TextInput.IsComposing)
        {
            end();
            NSTextInputContext.DiscardMarkedText(NSTextInputContext.Of(_view));
        }

        TextInput.ForgetTyped();
    }

    // ⌃⌘F, as every Mac application has it.
    private bool IsFullScreenShortcut(IntPtr nsEvent, NSEventModifierFlags flags) =>
        IsHeldWithControlAndCommand(flags) && _platform.Keyboard.KeyOf(nsEvent) == Key.F;

    // ⌃⌘Space.
    private bool IsEmojiShortcut(IntPtr nsEvent, NSEventModifierFlags flags) =>
        IsHeldWithControlAndCommand(flags) && _platform.Keyboard.KeyOf(nsEvent) == Key.Space;

    private static bool IsHeldWithControlAndCommand(NSEventModifierFlags flags)
    {
        const NSEventModifierFlags shortcut = NSEventModifierFlags.Command | NSEventModifierFlags.Control;
        const NSEventModifierFlags held = shortcut | NSEventModifierFlags.Shift | NSEventModifierFlags.Option;
        return (flags & held) == shortcut;
    }

    internal void OnFlagsChanged(IntPtr nsEvent)
    {
        var window = _window;
        if (window == null || _closed)
            return;

        var held = HeldBy(MacOSKeys.ToKey(NSEvent.KeyCodeOf(nsEvent)));
        var down = (NSEvent.ModifierFlagsOf(nsEvent) & held) != 0;
        if (held != 0 && !(down && _modality.IsBlocked))
            ReportKey(window, nsEvent, down, false);
    }

    // The flag of the one key, left or right: the event says which key changed, the flag whether it is held now.
    private static NSEventModifierFlags HeldBy(Key key) => key switch
    {
        Key.LeftShift => NSEventModifierFlags.LeftShift,
        Key.RightShift => NSEventModifierFlags.RightShift,
        Key.LeftCtrl => NSEventModifierFlags.LeftCommand,
        Key.RightCtrl => NSEventModifierFlags.RightCommand,
        Key.LeftWin => NSEventModifierFlags.LeftControl,
        Key.RightWin => NSEventModifierFlags.RightControl,
        Key.LeftAlt => NSEventModifierFlags.LeftOption,
        Key.RightAlt => NSEventModifierFlags.RightOption,
        Key.CapsLock => NSEventModifierFlags.CapsLock,
        _ => 0
    };

    private void ReportKey(IWindow window, IntPtr nsEvent, bool down, bool repeated)
    {
        var code = NSEvent.KeyCodeOf(nsEvent);
        var modifiers = Modifiers(nsEvent);
        var time = TimeOf(nsEvent);
        var press = new KeyPressInfo
        {
            PreviousState = down && !repeated ? KeyState.Up : KeyState.Down,
            CurrentState = down ? KeyState.Down : KeyState.Up,
            RepeatCount = 1,
            PhysicalKey = MacOSKeys.ToHidUsage(code),
            PressTime = time
        };
        var key = _platform.Keyboard.KeyOf(nsEvent, down);
        var type = down ? RawKeyboardEventType.KeyDown : RawKeyboardEventType.KeyUp;
        var beginsAccent = NSEvent.TypeOf(nsEvent) == NSEventType.KeyDown && TextInput.IsComposing &&
            (NSEvent.ModifierFlagsOf(nsEvent) & NSEventModifierFlags.Option) != 0;
        var composition = TextInput.CompositionNumber;
        Report(() =>
        {
            var args = new RawKeyboardEventArgs(key, type, press, modifiers, time);
            UIContext.Keyboard.ProcessEvent(args, window);
            // A shortcut that is a dead key as well begins no accent.
            if (beginsAccent && args.IsHandled)
                Discard(composition);
            // A web page goes from field to field within the focus.
            FindWhetherTextIsTaken();
        });
    }

    internal void OnCloseRequested()
    {
        if (!_modality.IsBlocked)
            MacOSPlatform.DispatchInput(() => _window?.Close());
    }

    /// <summary>The window is about to be zoomed or to take a full screen: where it is now is where it comes back to.
    /// </summary>
    internal void OnLeavingNormal()
    {
        if (!IsMaximized)
            _restoreFrame = NSWindow.FrameOf(_nsWindow);
    }

    // Over a full screen AppKit brings the window's own title bar down under the menu bar: a window drawing its caption
    // itself shows the system's there, and hides it again as it leaves.
    internal void OnEnteringFullScreen()
    {
        OnLeavingNormal();
        if (DrawsItsCaption)
        {
            MacOSSystemCaption.Show(_nsWindow);
        }
    }

    internal void OnExitingFullScreen()
    {
        if (DrawsItsCaption)
        {
            NSWindow.HideTitleBar(_nsWindow);
        }
    }

    private bool DrawsItsCaption => _window.UseCustomChrome && _window.ActivateOnShow;

    internal void OnResized()
    {
        var bounds = NSView.BoundsOf(_view);
        SizeLayer(bounds.Size.Width, bounds.Size.Height);
        UpdatePlacement();
        var state = StateNow;
        var frame = NSWindow.FrameOf(_nsWindow);
        var width = frame.Size.Width * _scale;
        var height = frame.Size.Height * _scale;
        MacOSPlatform.DispatchInput(() =>
        {
            if (_closed)
                return;

            _window.Width = width;
            _window.Height = height;
            if (_window.State != WindowState.Minimized)
                SetStateFromPlatform(state);
            _window.UpdateClientSizeFromPlatform(bounds.Size.Width, bounds.Size.Height);
        });
    }

    internal void OnMoved()
    {
        UpdatePlacement();
        var corner = TopLeftOf(NSWindow.FrameOf(_nsWindow));
        MacOSPlatform.DispatchInput(() =>
        {
            if (!_closed)
                _window.UpdatePositionFromPlatform(corner.X, corner.Y);
        });
    }

    internal void OnScaleChanged()
    {
        _scale = NSWindow.BackingScaleFactorOf(_nsWindow);
        var bounds = NSView.BoundsOf(_view);
        SizeLayer(bounds.Size.Width, bounds.Size.Height);
        UpdatePlacement();
        var scale = new Vector2<double>(_scale, _scale);
        var rate = RefreshRate();
        var frame = NSWindow.FrameOf(_nsWindow);
        var width = frame.Size.Width * _scale;
        var height = frame.Size.Height * _scale;
        MacOSPlatform.DispatchInput(() =>
        {
            if (_closed)
                return;

            _window.DpiScale = scale;
            _window.Width = width;
            _window.Height = height;
            _window.DisplayRefreshRate = rate;
        });
    }

    internal void OnKeyWindowChanged(bool isKey)
    {
        // Another application gets its mouse back, whatever the window still thinks it looks by.
        if (isKey)
            EnterRelativeMouse();
        else
        {
            LeaveRelativeMouse();
            LeaveComposition();
        }

        // A window a modal one keeps from input is not the active one: the keyboard coming to it is handed on.
        if (isKey && _modality.IsBlocked)
        {
            _modality.ActivateBlocker();
            return;
        }

        MacOSPlatform.DispatchInput(() =>
        {
            if (_closed)
                return;

            if (isKey)
                _window.BecomeActive(UIContext.UIApplication);
            else
                _window.StopBeingActive(UIContext.UIApplication);
        });
    }

    internal void OnMiniaturized(bool miniaturized)
    {
        ((UIApplication)UIContext.UIApplication).SetWindowHidden(_window, miniaturized);
        if (miniaturized)
            LeaveRelativeMouse();
        else
        {
            _number = NSWindow.NumberOf(_nsWindow);
            JoinOwner();
            _platform.JoinOwned(_nsWindow);
        }

        var restored = StateNow;
        MacOSPlatform.DispatchInput(() =>
        {
            if (_closed)
                return;

            SetStateFromPlatform(miniaturized ? WindowState.Minimized : restored);
            if (miniaturized)
                StopBeingActive();
        });
    }

    // The application's only window goes to the Dock without its delegate hearing it resign.
    private void StopBeingActive()
    {
        if (!_closed && _window.IsActive)
            _window.StopBeingActive(UIContext.UIApplication);
    }

    // What AppKit did reaches the window without being sent back to AppKit as a request.
    private void SetStateFromPlatform(WindowState state)
    {
        if (_window.State == state)
            return;

        _window.StateChanged -= WindowOnStateChanged;
        _window.State = state;
        _window.StateChanged += WindowOnStateChanged;
    }

    private void WindowOnStateChanged(object sender, StateChangedEventArgs e) => ShowWindow(e.State);

    private void WindowOnResizeModeChanged(object sender, EventArgs e)
    {
        var style = StyleFor(_window);
        var hidesTitleBar = _window.UseCustomChrome && _window.ActivateOnShow;
        OnMainThread(() =>
        {
            // The full screen bit is AppKit's: it throws when a style set from outside changes it.
            NSWindow.SetStyleMask(_nsWindow, style | (NSWindow.StyleMaskOf(_nsWindow) & NSWindowStyleMask.FullScreen));
            _allowsFullScreen = (style & NSWindowStyleMask.Resizable) != 0;
            // Over its screen now it stays allowed, as it was asked to take it: the mode's is set as it leaves.
            if (!IsFullScreen)
                NSWindow.SetAllowsFullScreen(_nsWindow, _allowsFullScreen);
            if (hidesTitleBar)
                NSWindow.HideTitleBar(_nsWindow);
        });
    }

    // A window that takes no activation - a menu, a drag's compass - is bare: AppKit gives such a window no keyboard.
    private static NSWindowStyleMask StyleFor(IWindow window)
    {
        if (window.UseCustomChrome && !window.ActivateOnShow)
            return NSWindowStyleMask.Borderless;

        var style = NSWindowStyleMask.Titled | NSWindowStyleMask.Closable;
        if (window.ResizeMode != WindowResizeMode.NoResize)
            style |= NSWindowStyleMask.Miniaturizable;
        if (window.ResizeMode is WindowResizeMode.CanResize or WindowResizeMode.CanResizeWithGrip)
            style |= NSWindowStyleMask.Resizable;
        if (window.UseCustomChrome)
            style |= NSWindowStyleMask.FullSizeContentView;

        return style;
    }

    private void ApplyOverlayTraits(OverlayTraits traits)
    {
        _topmost = traits.Topmost;
        ApplyLevel();
        NSWindow.SetAlphaValue(_nsWindow, double.IsNaN(traits.Opacity) ? 1 : Math.Clamp(traits.Opacity, 0, 1));
        NSWindow.SetIgnoresMouseEvents(_nsWindow, traits.TransparentToInput);
        if (traits.SeeThrough)
        {
            // Before the first frame; the layer is never made opaque again, which slows the frames of Metal 4.
            CAMetalLayer.SetOpaque(_layer, false);
            NSWindow.MakeTransparent(_nsWindow);
        }
        else
        {
            NSWindow.MakeOpaque(_nsWindow);
        }
        NSWindow.SetHasShadow(_nsWindow, traits.HasShadow);
        if (NSWindow.IsVisible(_nsWindow))
        {
            LeaveOwner();
            JoinOwner();
        }
    }

    private void ParentTo(IntPtr owner)
    {
        if (_owner == owner)
            return;

        LeaveOwner();
        if (owner != IntPtr.Zero)
            NSObject.Retain(owner);
        NSObject.Release(_owner);
        _owner = owner;
        if (NSWindow.IsVisible(_nsWindow))
            JoinOwner();
    }

    internal void JoinOwned()
    {
        if (_nsWindow != IntPtr.Zero && NSWindow.IsVisible(_nsWindow))
            _platform.JoinOwned(_nsWindow);
    }

    // Only once both are shown: a child window is put on screen, or off it, with its owner.
    private void JoinOwner()
    {
        if (_owner == IntPtr.Zero || !NSWindow.IsVisible(_owner) || !NSWindow.IsVisible(_nsWindow) ||
            _modalSession != IntPtr.Zero)
            return;

        // It takes its owner's level, and floats over an ordinary owner only when it is itself on top.
        NSWindow.AddChildWindow(_owner, _nsWindow);
        if (_topmost)
            ApplyLevel();
    }

    private void LeaveOwner()
    {
        if (_owner == IntPtr.Zero)
            return;

        NSWindow.RemoveChildWindow(_owner, _nsWindow);
        ApplyLevel();
    }

    // Floating when on top; a modal window, no child of its owner, no lower than the owner - a dialog of a window on top
    // floats with it.
    private void ApplyLevel()
    {
        var level = _topmost ? NSWindow.FloatingLevel : NSWindow.NormalLevel;
        if (_window.IsModal && _owner != IntPtr.Zero)
            level = Math.Max(level, NSWindow.LevelOf(_owner));
        NSWindow.SetLevel(_nsWindow, level);
    }

    private static double MinExtent(double extent, double fallback) =>
        !double.IsNaN(extent) && extent > 0 ? extent : fallback;

    private static double MaxExtent(double extent) =>
        !double.IsNaN(extent) && !double.IsInfinity(extent) && extent > 0 ? extent : float.MaxValue;

    private void OnWindowClosed(object sender, EventArgs e)
    {
        if (_closed)
            return;

        _closed = true;
        UIContext.Focus.Moved -= OnFocusMoved;
        _window.StateChanged -= WindowOnStateChanged;
        _window.ResizeModeChanged -= WindowOnResizeModeChanged;
        _platform.Unregister(this);
        _platform.Unregister(_modality);
        _modality.Close();

        DragDrop.UnregisterNativeDropTarget(_window);
        UIContext.UIApplication.RemoveWindow(_window);
        _window.SetHandle(IntPtr.Zero);
        OnMainThread(() =>
        {
            if (ReferenceEquals(_platform.Carried, this))
                _platform.Carried = null;
            LeaveRelativeMouse();
            _dragDrop?.SourceClosed(_view);
            NSWindow.SetDelegate(_nsWindow, IntPtr.Zero);
            ParentTo(IntPtr.Zero);
            _platform.LeaveOwned(_nsWindow);
            NSWindow.Close(_nsWindow);
            _accessibility?.Dispose();
            _accessibility = null;
            ObjCManagedObject.Release(_view);
            ObjCManagedObject.Release(_delegate);
            NSObject.Release(_delegate);
            NSObject.Release(_view);
            NSObject.Release(_pressEvent);
            NSObject.Release(_nsWindow);
            _pressEvent = IntPtr.Zero;
            _view = IntPtr.Zero;
            _delegate = IntPtr.Zero;
            _nsWindow = IntPtr.Zero;
        });
    }

    private void SizeLayer(double width, double height)
    {
        CAMetalLayer.SetContentsScale(_layer, _scale);
        CAMetalLayer.SetDrawableSize(_layer, new CGSize(width * _scale, height * _scale));
    }

    private double RefreshRate()
    {
        var screen = NSWindow.ScreenOf(_nsWindow);
        return NSScreen.MaximumFramesPerSecondOf(screen != IntPtr.Zero ? screen : NSScreen.Main);
    }

    private Vector2<double> PositionOf(IntPtr nsEvent)
    {
        var location = NSEvent.LocationInWindowOf(nsEvent);
        var height = NSView.BoundsOf(_view).Size.Height;
        return new Vector2<double>(location.X, height - location.Y);
    }

    private static InputModifiers ButtonModifier(MouseButtons button) => button switch
    {
        MouseButtons.Left => InputModifiers.LeftMouseButton,
        MouseButtons.Right => InputModifiers.RightMouseButton,
        MouseButtons.Middle => InputModifiers.MiddleMouseButton,
        _ => InputModifiers.None
    };

    private InputModifiers Modifiers(IntPtr nsEvent)
    {
        var flags = NSEvent.ModifierFlagsOf(nsEvent);
        var modifiers = _buttons;
        Add(NSEventModifierFlags.Shift, NSEventModifierFlags.LeftShift, NSEventModifierFlags.RightShift,
            InputModifiers.LeftShift, InputModifiers.RightShift);
        Add(NSEventModifierFlags.Command, NSEventModifierFlags.LeftCommand, NSEventModifierFlags.RightCommand,
            InputModifiers.LeftControl, InputModifiers.RightControl);
        Add(NSEventModifierFlags.Control, NSEventModifierFlags.LeftControl, NSEventModifierFlags.RightControl,
            InputModifiers.LeftWindows, InputModifiers.RightWindows);
        Add(NSEventModifierFlags.Option, NSEventModifierFlags.LeftOption, NSEventModifierFlags.RightOption,
            InputModifiers.LeftAlt, InputModifiers.RightAlt);
        return modifiers;

        // An event that does not say which side - one made, not pressed - is the left one's.
        void Add(NSEventModifierFlags either, NSEventModifierFlags leftFlag, NSEventModifierFlags rightFlag,
            InputModifiers left, InputModifiers right)
        {
            if ((flags & either) == 0)
                return;

            if ((flags & rightFlag) != 0)
                modifiers |= right;
            if ((flags & leftFlag) != 0 || (flags & rightFlag) == 0)
                modifiers |= left;
        }
    }

    // Wraps after 49 days of the system up, as every platform's does: a double cast straight to uint would stay at the last.
    private static uint TimeOf(IntPtr nsEvent) => unchecked((uint)(ulong)(NSEvent.TimestampOf(nsEvent) * 1000));

    private static double InitialExtent(double preferred, double fallback, int defaultExtent)
    {
        if (!double.IsNaN(preferred) && preferred > 0)
            return preferred;

        return !double.IsNaN(fallback) && fallback > 0 ? fallback : defaultExtent;
    }

    // The window may be gone by the time the main thread comes to it: it is let go of there.
    private void OnMainThread(Action action)
    {
        if (_nsWindow == IntPtr.Zero)
            return;

        _platform.RunOnMainThread(() =>
        {
            if (_nsWindow != IntPtr.Zero)
                action();
        });
    }

    private sealed record Placement(Rect RestoreBounds, PixelPoint ClientOrigin);

    private readonly record struct OverlayTraits(bool Topmost, double Opacity, bool TransparentToInput, bool SeeThrough,
        bool HasShadow)
    {
        internal static OverlayTraits Of(IWindow window) => new(window.Topmost, window.WindowOpacity,
            window.TransparentToInput, window.UseTransparentComposition,
            window.ShowWindowBorder && !window.UseTransparentComposition);
    }
}
