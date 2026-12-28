using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Core.DependencyInjection;
using Adamantium.IOS.UIKit;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Text;
using Adamantium.UI.Platforms.Apple;
using Adamantium.UI.Threading;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>iPadOS through UIKit, which keeps the main thread for itself: the application runs its loop there from
/// within UIKit's own, and lets UIKit's go on whenever it waits. Its windows are in scenes: in the first, or in one of
/// their own (<see cref="OpenScene"/>).</summary>
internal sealed class IOSPlatform : IApplicationPlatform
{
    // Core Foundation takes no infinity.
    private const double Endless = 1e10;

    private static readonly IntPtr TrackingMode = NSString.Create(Adamantium.IOS.UIKit.UIApplication.TrackingMode);

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly WindowSystemQueue _work;
    private readonly CFRunLoopSource _wake;
    private readonly IOSFileDialog _files;
    private readonly IOSPrintPlatform _printing;
    private readonly List<IOSWindowWorker> _windows = [];

    // The application's first is always there, though UIKit may have none for it.
    private readonly List<IOSScene> _scenes = [new IOSScene()];
    private IntPtr _observer;
    private IntPtr _onRefused;
    private Action _run;
    private bool _isStarted;

    public IOSPlatform()
    {
        ActiveScene = _scenes[0];
        _work = new WindowSystemQueue(Wake);
        _wake = new CFRunLoopSource(_work.Execute);
        KeyRepeat = new IOSKeyRepeat(Input.KeyRepeatDelay, Input.KeyRepeatInterval);
        Clipboard.Current = new IOSClipboard();
        Mouse.Platform = Input;
        Keyboard.Platform = Input;
        PlatformSettings.Platform = Input;
        Cursor.Platform = Cursors;
        Displays.Platform = new NoDesktop();
        FileAccess = new IOSFileAccess();
        DragDrop = new IOSDragDrop(FileAccess);
        _files = new IOSFileDialog(this);
        FileDialog.Platform = _files;
        _printing = new IOSPrintPlatform(this);
        SystemPrinting.Platform = _printing;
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

    internal IOSFileAccess FileAccess { get; }

    internal IOSDragDrop DragDrop { get; }

    /// <summary>What carries a floating window: the pointer that does may have gone down in another.</summary>
    internal IOSWindowCarrier Carrier { get; } = new();

    /// <summary>The key held down on an attached keyboard, of which there is one for all windows.</summary>
    internal IOSKeyRepeat KeyRepeat { get; }

    /// <summary>The scene the user works in, or did last.</summary>
    internal IOSScene ActiveScene { get; private set; }

    /// <summary>Where the keyboard on the display is or is about to be, in its points; empty for none.</summary>
    internal CGRect KeyboardFrame { get; private set; }

    /// <summary>Whether a window can have a scene of its own: the device and the application's Info.plist let it.
    /// </summary>
    internal bool CanOpenScenes => Adamantium.IOS.UIKit.UIApplication.SupportsMultipleScenes;

    public static void Initialize(IContainerRegistry container)
    {
        var platform = new IOSPlatform();
        container.RegisterInstance<IApplicationPlatform>(platform);
        container.RegisterInstance<IDragGhost>(new IOSDragGhost(platform));
        container.RegisterInstance<INativeDragDrop>(platform.DragDrop);
        container.RegisterInstance<IGamepadBackend>(new AppleGamepadBackend());
        var spelling = new IOSSpelling(platform);
        container.RegisterInstance<ISpellChecker>(spelling);
        container.RegisterInstance<IWordPredictor>(spelling);
    }

    /// <summary>Hands the main thread to UIKit for good; <paramref name="run"/> is called there once there is a scene,
    /// and the process ends with it.</summary>
    public void Launch(Action run)
    {
        _run = run;
        _observer = IOSSceneObserver.Create(this);
        _onRefused = IOSSceneObserver.CreateRefusal(_observer);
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
            // Each scene measures from its own corner, and the pointer pressed last in the active one.
            var window = _windows[index];
            if (window.Scene == ActiveScene && window.IsShown && window.IsAt(point))
            {
                return window.Handle;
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

    /// <summary>Notes that <paramref name="window"/> lies over the others from now on, and under those seen with it.
    /// They all, those behind first.</summary>
    internal List<IOSWindowWorker> PutInFront(IOSWindowWorker window)
    {
        var group = FindGroup(window);
        _windows.RemoveAll(group.Contains);
        _windows.AddRange(group);
        return group;
    }

    /// <summary>Whether nothing lies over <paramref name="window"/> but those seen with it.</summary>
    internal bool IsInFront(IOSWindowWorker window)
    {
        var group = FindGroup(window);
        return _windows.FindLast(other => other.IsShownIn(window.Scene) && !group.Contains(other)) is not { } other ||
               _windows.IndexOf(other) < _windows.IndexOf(window);
    }

    // The window, then all that belong to it or came out of it, or out of those, as they lie over each other.
    private List<IOSWindowWorker> FindGroup(IOSWindowWorker window)
    {
        List<IOSWindowWorker> found = [window];
        for (var index = 0; index < found.Count; index++)
        {
            var current = found[index];
            found.AddRange(_windows.FindAll(other => other.IsSeenWith(current) && !found.Contains(other)));
        }

        return [window, .. _windows.FindAll(other => other != window && found.Contains(other))];
    }

    /// <summary>The window of that handle; null for none.</summary>
    internal IOSWindowWorker FindWindow(IntPtr handle) => _windows.Find(window => window.Handle == handle);

    /// <summary>Whether floating windows lie over <paramref name="window"/>, which they stay over, and nothing else
    /// does.</summary>
    internal bool IsUnderFloatingAlone(IOSWindowWorker window) =>
        FindFront(window.Scene) != window &&
        _windows.FindLast(shown => shown.IsShownIn(window.Scene) && !shown.Floats) == window;

    /// <summary>The window that fills <paramref name="scene"/>, over which the others float; null while none is shown.
    /// </summary>
    internal IOSWindowWorker FindFilling(IOSScene scene) =>
        _windows.Find(window => window.IsShownIn(scene) && !window.Floats);

    /// <summary>Has the windows that can float over the one that fills <paramref name="scene"/>; with none, the first
    /// of them fills it.</summary>
    internal void Arrange(IOSScene scene)
    {
        var shown = _windows.FindAll(window => window.IsShownIn(scene));
        var filling = FindWindows(scene).Find(window => !window.CanFloat && (window.IsShown || window.IsAboutToShow)) ??
                      shown.Find(window => window.CanFloat);
        filling?.SetFloats(false);
        foreach (var window in shown)
        {
            window.SetFloats(window.CanFloat && window != filling);
        }

        // Those that floated before may have come from a scene of another size.
        PlaceFloating(scene);
    }

    /// <summary>The room for floating windows in <paramref name="scene"/>: all of it until a window fills it.</summary>
    internal Rect FindRoom(IOSScene scene) =>
        FindFilling(scene)?.Room ?? new Rect(0, 0, scene.Size.Width, scene.Size.Height);

    /// <summary>Has all other windows take no input while <paramref name="modal"/> is modal, and no longer.</summary>
    internal void FollowModal(IOSWindowWorker modal)
    {
        // A copy, and asked anew for each: what loses its focus by it may open or close windows, the modal one too.
        foreach (var window in _windows.FindAll(window => window != modal))
        {
            window.SetBlockedBy(modal, modal.IsModal);
        }
    }

    /// <summary>Has the captions of the windows in <paramref name="scene"/> go on beside the system's buttons: UIKit
    /// tells one of the windows of them, for all.</summary>
    internal void LeaveRoomForButtons(IOSScene scene)
    {
        var windows = FindWindows(scene);
        var buttons = windows.ConvertAll(window => window.MeasureButtons()).Find(room => room != default);
        foreach (var window in windows)
        {
            window.LeaveRoomForButtons(buttons);
        }
    }

    /// <summary><paramref name="scene"/> has another size: keeps its floating windows where they can be reached.
    /// </summary>
    internal void PlaceFloating(IOSScene scene)
    {
        foreach (var window in FindWindows(scene))
        {
            window.PlaceFloating();
        }
    }

    /// <summary>Gives the keyboard to the window the user sees in <paramref name="scene"/>, if any is shown.</summary>
    internal void ActivateFront(IOSScene scene) => FindFront(scene)?.TakeKeyboard();

    /// <summary>Whether <paramref name="window"/> has the keyboard: every scene has a window that would, and the user
    /// works in one of the scenes.</summary>
    internal bool IsActive(IOSWindowWorker window) => window.Scene.IsActive && UIWindow.IsKey(window.Handle);

    private IOSWindowWorker FindFront(IOSScene scene) => _windows.FindLast(window => window.IsShownIn(scene));

    private List<IOSWindowWorker> FindWindows(IOSScene scene) => _windows.FindAll(window => window.Scene == scene);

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

    /// <summary>Opens a scene for <paramref name="window"/>, which is seen once iPadOS gives it: beside the others, or
    /// in their place on a full screen.</summary>
    internal void OpenScene(IOSWindowWorker window)
    {
        if (window.Scene.Window == window)
        {
            CloseScene(window.Scene);
        }

        var scene = new IOSScene(window);
        _scenes.Add(scene);
        Move(window, scene);
        scene.Open(_onRefused);
    }

    /// <summary>Has <paramref name="window"/> seen in <paramref name="scene"/>, with all that are seen with it.
    /// </summary>
    internal void Move(IOSWindowWorker window, IOSScene scene)
    {
        var left = window.Scene;
        foreach (var other in FindGroup(window).FindAll(other => other.Scene != scene))
        {
            other.GoInto(scene);
        }

        Arrange(left);
        Arrange(scene);
    }

    /// <summary>Closes the scene of one window. Any other left in it goes to where the user works.</summary>
    internal void CloseScene(IOSScene scene)
    {
        CloseSheets(scene);
        _scenes.Remove(scene);
        GoOnWithout(scene);

        var left = FindWindows(scene);
        foreach (var window in left)
        {
            window.GoInto(ActiveScene);
        }

        ShowActiveInstead(scene);
        scene.Close();
        Raise(left);
    }

    // Over what the active scene shows, as they lay over each other.
    private void Raise(List<IOSWindowWorker> windows)
    {
        Arrange(ActiveScene);
        foreach (var window in windows.FindAll(window => window.IsShown))
        {
            window.ComeInFront();
        }
    }

    /// <summary>Closes the first scene once nothing is shown in it and the user has others: its windows wait to be
    /// shown again.</summary>
    internal void CloseFirstIfEmpty()
    {
        var first = _scenes[0];
        var windows = FindWindows(first);
        if (first.Handle == IntPtr.Zero || FindOther(first) == null ||
            windows.Exists(window => window.IsShown || window.IsAboutToShow))
        {
            return;
        }

        CloseSheets(first);
        GoOnWithout(first);
        foreach (var window in windows)
        {
            window.LeaveScene();
        }

        ShowActiveInstead(first);
        first.Close();
    }

    /// <summary>Brings <paramref name="scene"/> in front of the user.</summary>
    internal void Activate(IOSScene scene) => scene.Activate(_onRefused);

    /// <summary>iPadOS gives no scene: the windows that wait for one share that of the others.</summary>
    internal void GiveUpScenes()
    {
        foreach (var scene in _scenes.FindAll(scene => scene.IsAwaited))
        {
            var waiting = _windows.FindAll(window => window.IsShownIn(scene));
            scene.GiveUp();
            if (scene == _scenes[0])
            {
                waiting.ForEach(window => window.GoInto(ActiveScene));
                Raise(waiting);
            }
            else
            {
                CloseScene(scene);
            }

            waiting.ForEach(window => window.ShareScene());
        }
    }

    // The system's own, which go with the scene.
    private void CloseSheets(IOSScene scene)
    {
        _files.LeaveScene(scene);
        _printing.LeaveScene(scene);
    }

    private void GoOnWithout(IOSScene scene)
    {
        if (ActiveScene == scene)
        {
            ActiveScene = FindOther(scene) ?? _scenes[0];
        }
    }

    // For one about to be closed, not after: a full screen would show the home screen for seconds. With nothing to show
    // the home screen is right.
    private void ShowActiveInstead(IOSScene scene)
    {
        if (scene.IsActive && FindFront(ActiveScene) != null)
        {
            Activate(ActiveScene);
        }
    }

    private IOSScene FindOther(IOSScene scene) =>
        _scenes.Find(other => other != scene && other.Handle != IntPtr.Zero);

    /// <summary>The user opened the application, or opened it again, or a window of it: its windows go into the scene
    /// of <paramref name="handle"/>, and the first starts it.</summary>
    internal void TakeScene(IntPtr handle)
    {
        if (!UIScene.TakesWindows(handle))
        {
            return;
        }

        if (FindSceneFor(handle) is not { } scene)
        {
            // Asked for by the user, not the application: closed as it comes into sight.
            return;
        }

        scene.Take(handle);
        IOSSceneObserver.Follow(_observer, handle);
        TakeAppearance(handle);
        foreach (var window in FindWindows(scene))
        {
            window.JoinScene();
        }

        ActivateFront(scene);
        CloseFirstIfEmpty();
        if (!_isStarted)
        {
            _isStarted = true;
            Adamantium.IOS.UIKit.UIApplication.SetDelegate(_observer);
            // Not from within the notification: UIKit has yet to finish launching.
            IOSSceneObserver.StartLater(_observer);
        }
    }

    /// <summary>UIKit let go of a scene: closed by the user, or out of sight for long and to come again.</summary>
    internal void LeaveScene(IntPtr handle)
    {
        if (FindScene(handle) is not { } scene)
        {
            return;
        }

        CloseSheets(scene);
        foreach (var window in FindWindows(scene))
        {
            window.LeaveScene();
        }

        scene.Leave();
        if (scene == ActiveScene)
        {
            KeyboardFrame = default;
        }
    }

    /// <summary>The user closed the scene of <paramref name="identifier"/>, and with it the window it was opened for.
    /// The windows of the first wait for the user to open the application again.</summary>
    internal void DiscardScene(string identifier)
    {
        if (_scenes.Find(scene => scene.Identifier == identifier) is { } discarded)
        {
            discarded.ForgetSession();
            discarded.Window?.CloseByUser();
        }
    }

    internal void SetSceneInFront(IntPtr handle, bool isInFront)
    {
        FindScene(handle)?.SetInFront(isInFront);
        if (!isInFront)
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

    internal void SetSceneInSight(IntPtr handle, bool isInSight)
    {
        if (FindScene(handle) is not { } scene)
        {
            if (isInSight && UIScene.TakesWindows(handle))
            {
                // Or closed out of sight, which iPadOS puts off, and opened again by the user meanwhile.
                CloseEmpty(handle);
            }

            return;
        }

        scene.SetInSight(isInSight);
        foreach (var window in FindWindows(scene))
        {
            window.FollowSight();
        }

        if (isInSight)
        {
            TakeAppearance(handle);
        }
    }

    /// <summary>A scene may be on another display, or that one shows more pixels a point now: its windows are drawn at
    /// its pixels, as often as it shows them.</summary>
    internal void TakeDisplay(IntPtr handle)
    {
        // Told of every step of a resize too.
        if (FindScene(handle) is { } scene && scene.ReadDisplay())
        {
            foreach (var window in FindWindows(scene))
            {
                window.TakeDisplay();
            }
        }
    }

    /// <summary>Whether the system is dark, by a scene in sight: iPadOS turns one out of sight dark and light in turn,
    /// for its pictures of both.</summary>
    internal void TakeAppearance(IntPtr handle)
    {
        if (FindScene(handle) is { IsInSight: true } || !_scenes.Exists(scene => scene.IsInSight))
        {
            SystemAppearance.PrefersDark = UITraitCollection.IsDark(handle);
        }
    }

    /// <summary>Tells the windows which of them has the keyboard now; the one that had it first.</summary>
    internal void TellActiveWindow()
    {
        ActiveScene = _scenes.Find(scene => scene.IsActive) ?? ActiveScene;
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

    // A scene the application has no window for. Not from within what UIKit tells of it.
    private void CloseEmpty(IntPtr handle)
    {
        var empty = new IOSScene();
        empty.Take(handle);
        InvokeAsync(() =>
        {
            // First, as in ShowActiveInstead.
            Activate(ActiveScene);
            empty.Close();
        });
    }

    private IOSScene FindScene(IntPtr handle) => _scenes.Find(scene => scene.Handle == handle);

    // The one that was of the same session, else one asked for, else the first if it has something to show, or there is
    // nothing else to.
    private IOSScene FindSceneFor(IntPtr handle)
    {
        var identifier = UISceneSession.IdentifierOf(UIScene.SessionOf(handle));
        var first = _scenes[0];
        return _scenes.Find(scene => scene.Identifier == identifier) ??
               _scenes.Find(scene => scene.IsAwaited) ??
               (first.Handle == IntPtr.Zero && (FindFront(first) != null || FindOther(first) == null) ? first : null);
    }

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
