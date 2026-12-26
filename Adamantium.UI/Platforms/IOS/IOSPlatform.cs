using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Core.DependencyInjection;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Threading;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>iPadOS through UIKit, which keeps the main thread for itself: the application runs its loop there from
/// within UIKit's own, and lets UIKit's go on whenever it waits. One scene holds all its windows.</summary>
internal sealed class IOSPlatform : IApplicationPlatform
{
    // Core Foundation takes no infinity.
    private const double Endless = 1e10;

    private static readonly IntPtr TrackingMode = NSString.Create(Adamantium.IOS.UIKit.UIApplication.TrackingMode);

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly WindowSystemQueue _work;
    private readonly CFRunLoopSource _wake;
    private readonly List<IOSWindowWorker> _windows = [];
    private IntPtr _observer;
    private Action _run;
    private bool _isStarted;
    private bool _isSceneActive;

    public IOSPlatform()
    {
        _work = new WindowSystemQueue(Wake);
        _wake = new CFRunLoopSource(_work.Execute);
        KeyRepeat = new IOSKeyRepeat(Input.KeyRepeatDelay, Input.KeyRepeatInterval);
        Clipboard.Current = new IOSClipboard();
        Mouse.Platform = Input;
        Keyboard.Platform = Input;
        PlatformSettings.Platform = Input;
        Cursor.Platform = Cursors;
        Displays.Platform = new NoDesktop();
    }

    public event Action ModalLoopTick
    {
        add { }
        remove { }
    }

    public TimeSpan ModalLoopTickPeriod { get; set; }

    public bool HasPendingWork => _work.HasPending;

    internal IOSInput Input { get; } = new();

    internal IOSCursors Cursors { get; } = new();

    /// <summary>What carries a floating window: the pointer that does may have gone down in another.</summary>
    internal IOSWindowCarrier Carrier { get; } = new();

    /// <summary>The key held down on an attached keyboard, of which there is one for all windows.</summary>
    internal IOSKeyRepeat KeyRepeat { get; }

    /// <summary>The scene the windows are in; null while the user has it closed.</summary>
    internal IntPtr Scene { get; private set; }

    /// <summary>Whether the user can see the scene. Out of sight nothing is drawn: iPadOS ends an application that
    /// gives the GPU work there.</summary>
    internal bool IsSceneInSight { get; private set; }

    /// <summary>Where the keyboard on the display is or is about to be, in its points; empty for none.</summary>
    internal CGRect KeyboardFrame { get; private set; }

    /// <summary>The pixels per point of the display the scene is on.</summary>
    internal double Scale { get; private set; } = 1;

    /// <summary>The frames a second that display shows.</summary>
    internal double RefreshRate { get; private set; }

    public static void Initialize(IContainerRegistry container)
    {
        var platform = new IOSPlatform();
        container.RegisterInstance<IApplicationPlatform>(platform);
        container.RegisterInstance<IDragGhost>(new IOSDragGhost(platform));
    }

    /// <summary>Hands the main thread to UIKit for good; <paramref name="run"/> is called there once there is a scene,
    /// and the process ends with it.</summary>
    public void Launch(Action run)
    {
        _run = run;
        _observer = IOSSceneObserver.Create(this);
        Adamantium.IOS.UIKit.UIApplication.Main();
    }

    public void Run(CancellationToken token)
    {
        using var wake = token.Register(Wake);
        while (!token.IsCancellationRequested)
        {
            WaitForMessages(Timeout.InfiniteTimeSpan);
        }
    }

    public void PumpPending()
    {
        while (Answer(0) == CFRunLoopResult.HandledSource)
        {
        }

        CFRunLoop.RunInMode(TrackingMode, 0, true);
        KeyRepeat.RepeatIfDue();
    }

    public void WaitForMessages(TimeSpan timeout)
    {
        var wait = KeyRepeat.Shorten(timeout);
        Answer(wait == Timeout.InfiniteTimeSpan ? Endless : wait.TotalSeconds);
        PumpPending();
    }

    public void Wake() => _wake.Signal();

    // What ends the application may need this thread: UIKit's calls are made on it alone.
    public bool WaitAnswering(Task task, TimeSpan timeout)
    {
        if (!CheckAccess())
        {
            return Task.WaitAny([task], timeout) == 0;
        }

        var due = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        task.ContinueWith(_ => Wake(), TaskScheduler.Default);
        while (!task.IsCompleted && Environment.TickCount64 < due)
        {
            Answer((due - Environment.TickCount64) / 1000.0);
        }

        return task.IsCompleted;
    }

    public IntPtr WindowFromScreenPoint(PixelPoint point)
    {
        for (var index = _windows.Count - 1; index >= 0; index--)
        {
            if (_windows[index].IsShown && _windows[index].IsAt(point))
            {
                return _windows[index].Handle;
            }
        }

        return IntPtr.Zero;
    }

    public bool CheckAccess() => Environment.CurrentManagedThreadId == _threadId;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        _work.Invoke(action, priority);

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        _work.InvokeAsync(action, priority);

    internal void Register(IOSWindowWorker window) => _windows.Add(window);

    internal void Unregister(IOSWindowWorker window) => _windows.Remove(window);

    /// <summary>Notes that <paramref name="window"/> lies over the others from now on.</summary>
    internal void PutInFront(IOSWindowWorker window)
    {
        if (_windows.Remove(window))
        {
            _windows.Add(window);
        }
    }

    /// <summary>Whether floating windows lie over <paramref name="window"/>, which they stay over, and nothing else
    /// does.</summary>
    internal bool IsUnderFloatingAlone(IOSWindowWorker window) =>
        _windows.FindLast(shown => shown.IsShown) != window &&
        _windows.FindLast(shown => shown.IsShown && !shown.Floats) == window;

    /// <summary>The window that fills the scene, over which the others float; null while none is shown.</summary>
    internal IOSWindowWorker FindFilling() => _windows.Find(window => window.IsShown && !window.Floats);

    /// <summary>The scene has another size: keeps the floating windows where they can be reached.</summary>
    internal void PlaceFloating()
    {
        foreach (var window in _windows)
        {
            window.PlaceFloating();
        }
    }

    /// <summary>Gives the keyboard to the window the user sees, if any is shown.</summary>
    internal void ActivateFront() => _windows.FindLast(window => window.IsShown)?.Activate();

    /// <summary>Runs <paramref name="action"/> on the main thread, the only one UIKit may be called from: at once when
    /// called there, else queued.</summary>
    internal void RunOnMainThread(Action action)
    {
        if (!CheckAccess())
        {
            Invoke(action);
            return;
        }

        var pool = ObjCRuntime.PushAutoreleasePool();
        try
        {
            action();
        }
        finally
        {
            ObjCRuntime.PopAutoreleasePool(pool);
        }
    }

    /// <summary>The user opened the application, or opened it again: its windows go into <paramref name="scene"/>, and
    /// the first starts it.</summary>
    internal void TakeScene(IntPtr scene)
    {
        if (Scene != IntPtr.Zero || !UIScene.TakesWindows(scene))
        {
            return;
        }

        Scene = NSObject.Retain(scene);
        IOSSceneObserver.Follow(_observer, scene);
        ReadDisplay();
        TakeAppearance();
        foreach (var window in _windows)
        {
            window.JoinScene();
        }

        ActivateFront();
        if (!_isStarted)
        {
            _isStarted = true;
            // Not from within the notification: UIKit has yet to finish launching.
            IOSSceneObserver.StartLater(_observer);
        }
    }

    internal void LeaveScene(IntPtr scene)
    {
        if (Scene != scene)
        {
            return;
        }

        foreach (var window in _windows)
        {
            window.LeaveScene();
        }

        UIScene.SetDelegate(Scene, IntPtr.Zero);
        NSObject.Release(Scene);
        Scene = IntPtr.Zero;
        KeyboardFrame = default;
    }

    internal void SetSceneActive(bool isActive)
    {
        _isSceneActive = isActive;
        if (!isActive)
        {
            // Keys that come up from now on are told to another application.
            ReleaseKeys();
        }

        TellActiveWindow();
    }

    /// <summary>Holds the keys pressed for released: nobody will tell of it.</summary>
    internal void ReleaseKeys()
    {
        KeyRepeat.Stop();
        Input.ReleaseAll();
    }

    /// <summary>The keyboard on the display is about to be at <paramref name="keyboard"/>, to which it goes in
    /// <paramref name="seconds"/> along <paramref name="curve"/>.</summary>
    internal void MakeRoomForKeyboard(CGRect keyboard, double seconds, nint curve)
    {
        KeyboardFrame = keyboard;
        foreach (var window in _windows)
        {
            window.FollowKeyboard(seconds, curve);
        }
    }

    internal void SetSceneInSight(bool isInSight)
    {
        IsSceneInSight = isInSight;
        foreach (var window in _windows)
        {
            window.FollowSight();
        }
    }

    /// <summary>The scene may be on another display, or that one shows more pixels a point now: its windows are drawn
    /// at its pixels, as often as it shows them.</summary>
    internal void TakeDisplay()
    {
        var (scale, refreshRate) = (Scale, RefreshRate);
        ReadDisplay();
        if (scale == Scale && refreshRate == RefreshRate)
        {
            // Told of every step of a resize too.
            return;
        }

        foreach (var window in _windows)
        {
            window.TakeDisplay();
        }
    }

    private void ReadDisplay()
    {
        var screen = UIScene.ScreenOf(Scene);
        Scale = UIScreen.NativeScaleOf(screen);
        RefreshRate = UIScreen.MaximumFramesPerSecondOf(screen);
    }

    internal void TakeAppearance() => SystemAppearance.PrefersDark = UITraitCollection.IsDark(Scene);

    /// <summary>Tells the windows which of them has the keyboard now; the one that had it first.</summary>
    internal void TellActiveWindow()
    {
        foreach (var window in _windows)
        {
            if (!IsActive(window))
            {
                window.StopBeingActive();
            }
        }

        foreach (var window in _windows)
        {
            if (IsActive(window))
            {
                window.BecomeActive();
            }
        }
    }

    internal void RunApplication()
    {
        _run();
        Environment.Exit(Environment.ExitCode);
    }

    private bool IsActive(IOSWindowWorker window) => _isSceneActive && UIWindow.IsKey(window.Handle);

    private static CFRunLoopResult Answer(double seconds)
    {
        var pool = ObjCRuntime.PushAutoreleasePool();
        try
        {
            return CFRunLoop.RunInMode(CFRunLoop.DefaultMode, seconds, true);
        }
        finally
        {
            ObjCRuntime.PopAutoreleasePool(pool);
        }
    }
}
