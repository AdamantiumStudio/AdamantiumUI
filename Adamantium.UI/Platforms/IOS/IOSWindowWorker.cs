using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Apple.QuartzCore;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>A window on an iPad: a UIWindow over the whole scene, or a smaller one that floats over it. UIKit is called
/// on the main thread, the application's own; what it tells reaches the window as the next frame begins.</summary>
internal sealed class IOSWindowWorker(IUIContext context, IOSPlatform platform) : IWindowWorkerService
{
    // How the window follows a caret that goes under the keyboard, or from under it; the curve is UIViewAnimationCurve's.
    private const double CaretSlideSeconds = 0.2;
    private const nint EaseInOut = 0;

    // The shadow of a floating window, and how much is seen of it while it is carried over where it may be put.
    private const double ShadowDrop = 8;
    private const double ShadowRadius = 14;
    private const float ShadowOpacity = 0.4f;
    private const double CarriedAlpha = 0.7;

    private IWindow _window;
    private IntPtr _root;
    private IntPtr _belowStatusBar;
    private IntPtr _content;
    private IntPtr _layer;
    private double _scale = 1;
    private CGPoint _corner;
    private Thickness _buttonsRoom;
    private IntPtr _text;
    private IntPtr _pointerInteraction;
    private IOSBackdrop _backdrop;
    private bool _isTextSecret;

    // Where a floating window was put, in points of the scene; how near it can be there, the scene decides.
    private Rect _wanted;

    // How far what the window draws is slid up for the keyboard, in points.
    private double _raised;
    private bool _slidesOnceReleased;
    private bool _slidesOnceLaidOut;

    public IUIContext UIContext => context;

    public Rect RestoreBounds => Rect.Empty;

    /// <summary>The UIWindow; null once closed.</summary>
    internal IntPtr Handle { get; private set; }

    internal bool IsShown { get; private set; }

    /// <summary>Whether the window lies over the others as large as it is, and not over the whole scene.</summary>
    internal bool Floats { get; private set; }

    internal IOSTouches Touches { get; private set; }

    internal IOSPointer Pointer { get; private set; }

    internal IOSTrackpad Trackpad { get; private set; }

    internal IOSPresses Presses { get; private set; }

    internal IOSTextInput TextInput { get; private set; }

    public void SetWindow(IWindow window)
    {
        _window = window;
        Floats = window is WindowBase { FloatsOverOthers: true };
        TextInput = new IOSTextInput(window, context);
        TextInput.SetSecret(_isTextSecret);
        TextInput.CaretMoved += FollowCaret;
        Touches = new IOSTouches(window, context, platform.Input, platform.Carrier, TextInput);
        Pointer = new IOSPointer(window, context, platform.Input, platform.Carrier, TextInput);
        Trackpad = new IOSTrackpad(window, context, platform.Input);
        Presses = new IOSPresses(window, context, platform.Input, platform.KeyRepeat, TextInput);
        window.Closed += OnWindowClosed;

        // Not the one the application began with: only its own caption can close it.
        if (window is WindowBase { ActivateOnShow: true } another &&
            context.UIApplication.MainWindow is { } main && !ReferenceEquals(main, window))
        {
            another.ShowCaption();
        }

        platform.RunOnMainThread(Open);
        platform.Register(this);
        window.SetHandle(Handle);
        window.SetSurfaceHandle(_layer);
        TakeSize();
        context.ThemeManager.ApplyCurrentTheme(window);
        context.UIApplication.AddWindow(window);
        FollowSight();
        window.OnSourceInitialized();
        window.StateChanged += OnStateChanged;
        LayoutManager.GetOrCreate(window).LayoutUpdated += OnLayoutUpdated;
    }

    /// <summary>Lays what the window draws below the status bar, and has the window take the size that leaves.</summary>
    internal void LayOut()
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        var frame = Floats ? UIView.BoundsOf(Handle) : FindBelowStatusBar();
        if (frame == UIView.FrameOf(_belowStatusBar) || frame.Size.Width <= 0 || frame.Size.Height <= 0)
        {
            return;
        }

        UIView.SetFrame(_belowStatusBar, frame);
        if (!Floats)
        {
            _corner = frame.Origin;
            _raised = Math.Min(_raised, MeasureCovered());
            platform.PlaceFloating();
        }

        UIView.SetFrame(_content, FindPlace());
        UIView.SetFrame(_text, FindPlace());
        SizeLayer(frame.Size);
        context.Dispatcher.Post(() =>
        {
            TakeSize();
            _slidesOnceLaidOut = true;
        });
    }

    /// <summary>Puts a floating window where it is wanted, or as near to there as the scene has room.</summary>
    internal void PlaceFloating()
    {
        if (!Floats || Handle == IntPtr.Zero || platform.FindFilling() is not { } filling)
        {
            return;
        }

        var place = FloatingWindowPlace.Fit(_wanted, filling.Room);
        _corner = new CGPoint(place.X, place.Y);
        UIView.SetFrame(Handle, new CGRect(place.X, place.Y - _raised, place.Width, place.Height));
        context.Dispatcher.Post(TellPosition);
    }

    /// <summary>Moves a floating window as its user carries it, in pixels.</summary>
    internal void MoveTo(double left, double top)
    {
        UpdateOverlayTraits();
        SetPosition(left, top);
        TellPosition();
        ((WindowBase)_window).RaiseWindowMoving();
    }

    /// <summary>The user let go of the window they carried.</summary>
    internal void EndMove()
    {
        UpdateOverlayTraits();
        ((WindowBase)_window).RaiseWindowMoveCompleted();

        // Where it lies now its entry may be under the keyboard.
        FollowKeyboard(CaretSlideSeconds, EaseInOut);
    }

    /// <summary>Whether the window is at a point of the display, in pixels.</summary>
    internal bool IsAt(PixelPoint point)
    {
        if (!Floats)
        {
            return true;
        }

        var frame = UIView.FrameOf(Handle);
        var (x, y) = (point.X / _scale - frame.Origin.X, point.Y / _scale - frame.Origin.Y);
        return x >= 0 && y >= 0 && x < frame.Size.Width && y < frame.Size.Height;
    }

    /// <summary>Slides what the window draws, its size as it was, no further than the entry typed into needs to be above
    /// the keyboard: in <paramref name="seconds"/>, along <paramref name="curve"/>. A floating one slides itself.
    /// </summary>
    internal void FollowKeyboard(double seconds, nint curve) =>
        context.Dispatcher.Post(() => Slide(seconds, curve));

    /// <summary>A finger or a button was let go: the window slides if it had to wait for that.</summary>
    internal void SlideAfterRelease() => context.Dispatcher.Post(() =>
    {
        if (_slidesOnceReleased)
        {
            Slide(CaretSlideSeconds, EaseInOut);
        }
    });

    /// <summary>Draws at the pixels of the display the scene is on: the window's size in points stays, its place in
    /// pixels does not.</summary>
    internal void TakeDisplay()
    {
        _scale = platform.Scale;
        UIView.SetContentScale(_content, _scale);
        SizeLayer(UIView.BoundsOf(_content).Size);
        _window.DisplayRefreshRate = platform.RefreshRate;
        context.Dispatcher.Post(() =>
        {
            TakeSize();
            if (Floats)
            {
                TellPosition();
            }
        });
    }

    /// <summary>Goes into the scene the user opened after closing the one before.</summary>
    internal void JoinScene()
    {
        UIWindow.SetScene(Handle, platform.Scene);
        TakeDisplay();
        UIWindow.SetHidden(Handle, !IsShown);
        SetTitle(_window.Title);
        FollowCaret();
    }

    internal void LeaveScene() => UIWindow.SetScene(Handle, IntPtr.Zero);

    /// <summary>How the pointer looks over the window now, autoreleased.</summary>
    internal IntPtr CreatePointerStyle() => platform.Cursors.CreateStyle();

    /// <summary>Has the window drawn while the user can see the scene, shown or not: its first frame shows it.</summary>
    internal void FollowSight() =>
        ((UIApplication)context.UIApplication).SetWindowHidden(_window, !platform.IsSceneInSight);

    internal void BecomeActive() => context.Dispatcher.Post(() =>
    {
        // Another window may have the keyboard by now, and is told of it next.
        if (!_window.IsClosed && !_window.IsActive && UIWindow.IsKey(Handle))
        {
            _window.BecomeActive(context.UIApplication);
            TextInput.TakeKeys();
            if (Floats)
            {
                // UIKit gave it the keyboard for a touch, and left it under the other floating ones.
                Activate();
            }
        }
    });

    internal void StopBeingActive() => context.Dispatcher.Post(() =>
    {
        if (!_window.IsClosed && _window.IsActive)
        {
            TextInput.LeaveKeys();
            _window.StopBeingActive(context.UIApplication);
        }
    });

    public void SetTitle(string title) => platform.RunOnMainThread(() =>
    {
        if (ReferenceEquals(context.UIApplication.MainWindow, _window) && platform.Scene != IntPtr.Zero)
        {
            UIScene.SetTitle(platform.Scene, title);
        }
    });

    public void ShowWindow(WindowState windowState) => Show(windowState != WindowState.Minimized);

    public void HideWindow() => Show(false);

    public void Activate() => platform.RunOnMainThread(() =>
    {
        if (!IsShown)
        {
            return;
        }

        if (platform.IsUnderFloatingAlone(this))
        {
            UIWindow.MakeKey(Handle);
            return;
        }

        platform.PutInFront(this);
        UIWindow.MakeKeyAndVisible(Handle);
    });

    public PixelPoint ScreenToClient(PixelPoint screen)
    {
        var corner = FindCorner();
        return new PixelPoint(screen.X - corner.X, screen.Y - corner.Y);
    }

    public PixelPoint ClientToScreen(PixelPoint client)
    {
        var corner = FindCorner();
        return new PixelPoint(client.X + corner.X, client.Y + corner.Y);
    }

    /// <summary>Of a floating window alone: the system places any other.</summary>
    public void SetPosition(double left, double top)
    {
        if (Floats && double.IsFinite(left) && double.IsFinite(top))
        {
            _wanted = new Rect(left / _scale, top / _scale, _wanted.Width, _wanted.Height);
            platform.RunOnMainThread(PlaceFloating);
        }
    }

    /// <summary>The scene has the last word: a floating window grows no larger, any other stays as large as it is.
    /// </summary>
    public void SetSize(double clientWidth, double clientHeight)
    {
        if (Floats && double.IsFinite(clientWidth) && double.IsFinite(clientHeight))
        {
            _wanted = new Rect(_wanted.X, _wanted.Y, clientWidth, clientHeight);
            platform.RunOnMainThread(PlaceFloating);

            // UIKit lays out no window that is hidden, as one is until its first frame, and no frame is of no size.
            platform.RunOnMainThread(LayOut);
        }
        else if (_window is WindowBase window)
        {
            window.StopFitting();
        }

        context.Dispatcher.Post(TakeSize);
    }

    /// <summary>By UIKit: its shadow and what lies around the frames fade with them.</summary>
    public bool AppliesWindowOpacity => true;

    /// <summary>How much is seen of the window: less while it is carried.</summary>
    public void UpdateOverlayTraits() => platform.RunOnMainThread(() =>
    {
        if (Handle != IntPtr.Zero)
        {
            var opacity = double.IsNaN(_window.WindowOpacity) ? 1 : Math.Clamp(_window.WindowOpacity, 0, 1);
            UIView.SetAlpha(Handle, platform.Carrier.IsCarrying(this) ? opacity * CarriedAlpha : opacity);
        }
    });

    /// <summary>Activates it too: the keys are for the window the user sees in front.</summary>
    public void RaiseWithoutActivation() => Activate();

    public void SetMouseCapture(bool capture)
    {
    }

    public void SetRelativeMouseMode(bool enabled, PixelPoint restoreScreen)
    {
    }

    /// <summary>Turned off by what takes a secret: the keyboard then remembers nothing and suggests nothing.</summary>
    public void SetInputMethodEnabled(bool enabled)
    {
        _isTextSecret = !enabled;
        TextInput?.SetSecret(_isTextSecret);
    }

    public void BeginMoveDrag()
    {
        var corner = FindCorner();
        var pointer = platform.Input.Position;
        Carry(new Vector2<double>(pointer.X - corner.X, pointer.Y - corner.Y));
    }

    public void BeginMoveDrag(Vector2<double> grab) => Carry(grab * _scale);

    // From where it is seen: one slid up for the keyboard stays there.
    private void Carry(Vector2<double> grab)
    {
        if (Floats && platform.Carrier.Carry(this, grab))
        {
            _wanted = new Rect(_corner.X, _corner.Y - _raised, _wanted.Width, _wanted.Height);
            _raised = 0;
            PlaceFloating();
        }
    }

    private void Open()
    {
        Handle = UIWindow.Create(platform.Scene);
        UpdateOverlayTraits();
        if (Floats)
        {
            _wanted = new Rect(FiniteOrZero(_window.Left) / platform.Scale, FiniteOrZero(_window.Top) / platform.Scale,
                FiniteOrZero(_window.ClientWidth), FiniteOrZero(_window.ClientHeight));
            CALayer.SetShadow(UIView.LayerOf(Handle), ShadowDrop, ShadowRadius, ShadowOpacity);
            PlaceFloating();
        }

        var bounds = UIView.BoundsOf(Handle);
        _root = IOSRootView.Create(this, bounds);
        _belowStatusBar = UIView.Create(ObjCRuntime.GetClass("UIView"), bounds);
        UIView.SetClipsToBounds(_belowStatusBar, true);
        _content = IOSContentView.Create(this, bounds);
        _pointerInteraction = platform.Cursors.Follow(_content);
        _layer = UIView.LayerOf(_content);
        CALayer.PinContentsToTopLeft(_layer);
        CAMetalLayer.SetOpaque(_layer, true);
        _text = IOSTextView.Create(this, bounds);
        UIView.AddSubview(_root, _belowStatusBar);
        UIView.AddSubview(_belowStatusBar, _content);
        UIView.AddSubview(_belowStatusBar, _text);
        UIWindow.SetContent(Handle, _root);
        TextInput.Attach(_text, _content);
        if (_window is WindowBase window)
        {
            _backdrop = new IOSBackdrop(window, _root);
        }

        TakeDisplay();
    }

    private void SizeLayer(CGSize points) => CAMetalLayer.SetDrawableSize(_layer,
        new CGSize(Math.Round(points.Width * _scale), Math.Round(points.Height * _scale)));

    private void TakeSize()
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        var size = UIView.BoundsOf(_content).Size;
        _window.DpiScale = new Vector2<double>(_scale, _scale);
        _window.Width = size.Width * _scale;
        _window.Height = size.Height * _scale;
        _window.UpdateClientSizeFromPlatform(size.Width, size.Height);
    }

    // The room for floating windows: all that is below the status bar.
    private Rect Room
    {
        get
        {
            var frame = UIView.FrameOf(_belowStatusBar);
            return new Rect(frame.Origin.X, frame.Origin.Y, frame.Size.Width, frame.Size.Height);
        }
    }

    private static double FiniteOrZero(double value) => double.IsFinite(value) ? value : 0;

    // Where it was put, not where the keyboard has it slid to for a while.
    private void TellPosition()
    {
        if (!_window.IsClosed)
        {
            _window.UpdatePositionFromPlatform((int)Math.Round(_corner.X * _scale),
                (int)Math.Round(_corner.Y * _scale));
        }
    }

    private CGRect FindBelowStatusBar()
    {
        var bounds = UIView.BoundsOf(_root);
        var insets = UIView.SafeAreaInsetsOf(_root);
        LeaveRoomForButtons(insets);
        var top = _window.UseCustomChrome ? insets.Top : FindTopBelowButtons(insets);
        return new CGRect(insets.Left, top, bounds.Size.Width - insets.Left - insets.Right, bounds.Size.Height - top);
    }

    // Over a window smaller than the screen the system lays buttons of its own, from iPadOS 26 on: the window's caption
    // goes on beside them.
    private void LeaveRoomForButtons(UIEdgeInsets safeArea)
    {
        var room = default(Thickness);
        if (_window.UseCustomChrome && OperatingSystem.IsIOSVersionAtLeast(26))
        {
            var beside = UIView.InsetsOf(_root, UIViewLayoutRegion.CreateBesideCorners());
            var left = beside.Left - safeArea.Left;
            var right = beside.Right - safeArea.Right;
            // The same on both sides is the screen's round corners alone: the buttons are at one side.
            room = left == right ? default : new Thickness(left, 0, right, 0);
        }

        if (_buttonsRoom != room)
        {
            _buttonsRoom = room;
            context.Dispatcher.Post(() => _window.SystemButtonsInset = room);
        }
    }

    // A window without a caption has nothing to lay beside them.
    private double FindTopBelowButtons(UIEdgeInsets safeArea) => OperatingSystem.IsIOSVersionAtLeast(26)
        ? UIView.InsetsOf(_root, UIViewLayoutRegion.CreateBelowCorners()).Top
        : safeArea.Top;

    private void Show(bool isShown) => platform.RunOnMainThread(() =>
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        var wasShown = IsShown;
        IsShown = isShown;
        if (!isShown)
        {
            Disappear();
            return;
        }

        UIWindow.SetHidden(Handle, false);
        if (!wasShown)
        {
            platform.PutInFront(this);
        }

        if (_window.ActivateOnShow)
        {
            Activate();
        }
    });

    // The keys go to the window seen next.
    private void Disappear()
    {
        var hadKeys = UIWindow.IsKey(Handle);
        UIWindow.SetHidden(Handle, true);
        if (hadKeys)
        {
            platform.ReleaseKeys();
            platform.ActivateFront();
        }
    }

    // How much of the window's bottom the keyboard covers: one that stands there, not one the user floats over it.
    private double MeasureCovered()
    {
        if (platform.KeyboardFrame.Size.Height <= 0)
        {
            return 0;
        }

        var height = UIView.BoundsOf(_root).Size.Height;
        var keyboard = UIView.ConvertFromScreen(_root, platform.KeyboardFrame, UIScene.ScreenOf(platform.Scene));
        return keyboard.Origin.Y + keyboard.Size.Height >= height
            ? Math.Clamp(height - keyboard.Origin.Y, 0, UIView.BoundsOf(_belowStatusBar).Size.Height)
            : 0;
    }

    // Of a floating window, as an entry of the one that fills the scene under it.
    private double FindRaise()
    {
        var filling = Floats ? platform.FindFilling() : this;
        if (filling == null)
        {
            return 0;
        }

        var room = filling.Room;
        var shown = TextInput.FindShown();
        if (Floats && !shown.IsEmpty)
        {
            shown = new Rect(shown.X, shown.Y + _corner.Y - room.Y, shown.Width, shown.Height);
        }

        return Math.Round(EntryAboveKeyboard.FindRaise(_raised, shown, room.Height, filling.MeasureCovered()));
    }

    private CGRect FindPlace()
    {
        var size = UIView.BoundsOf(_belowStatusBar).Size;
        return new CGRect(0, Floats ? 0 : -_raised, size.Width, size.Height);
    }

    private PixelPoint FindCorner() =>
        new((int)Math.Round(_corner.X * _scale), (int)Math.Round((_corner.Y - _raised) * _scale));

    // One not shown yet, or hidden, is shown in its state later.
    private void OnStateChanged(object sender, StateChangedEventArgs e)
    {
        if (_window.IsDisplayed)
        {
            ShowWindow(e.State);
        }
    }

    private void OnLayoutUpdated(object sender, EventArgs e)
    {
        if (_slidesOnceLaidOut)
        {
            _slidesOnceLaidOut = false;
            FollowKeyboard(CaretSlideSeconds, EaseInOut);
        }
    }

    // Again once laid out: what was typed may have moved the entry.
    private void FollowCaret()
    {
        _slidesOnceLaidOut = true;
        FollowKeyboard(CaretSlideSeconds, EaseInOut);
    }

    // Not under a finger: what it pressed would no longer be where it lifts.
    private void Slide(double seconds, nint curve)
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        _slidesOnceReleased = Touches.AreDown || Pointer.IsDown || platform.Carrier.IsCarrying(this);
        var raise = _slidesOnceReleased ? _raised : FindRaise();
        if (raise == _raised)
        {
            return;
        }

        _raised = raise;
        if (Floats)
        {
            var size = UIView.BoundsOf(Handle).Size;
            UIView.AnimateFrame(Handle, new CGRect(_corner.X, _corner.Y - _raised, size.Width, size.Height), seconds,
                curve);
            return;
        }

        UIView.AnimateFrame(_content, FindPlace(), seconds, curve);
        UIView.AnimateFrame(_text, FindPlace(), seconds, curve);
    }

    private void OnWindowClosed(object sender, EventArgs e)
    {
        _window.Closed -= OnWindowClosed;
        _window.StateChanged -= OnStateChanged;
        LayoutManager.GetOrCreate(_window).LayoutUpdated -= OnLayoutUpdated;
        _backdrop?.Detach();
        TextInput.CaretMoved -= FollowCaret;
        TextInput.Detach();
        platform.Carrier.Forget(this);
        Touches.LetGo();
        Pointer.LetGo();
        platform.Unregister(this);
        context.UIApplication.RemoveWindow(_window);
        _window.SetHandle(IntPtr.Zero);
        platform.RunOnMainThread(Close);
    }

    private void Close()
    {
        IsShown = false;
        Trackpad.StopGliding();
        Disappear();
        LeaveScene();
        platform.Cursors.Forget(_pointerInteraction);
        ObjCManagedObject.Release(_root);
        ObjCManagedObject.Release(_content);
        IOSTextView.Release(_text);
        NSObject.Release(_content);
        NSObject.Release(_belowStatusBar);
        NSObject.Release(_root);
        NSObject.Release(Handle);
        Handle = IntPtr.Zero;
    }
}
