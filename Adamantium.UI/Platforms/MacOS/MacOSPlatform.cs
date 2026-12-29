using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Core.DependencyInjection;
using Adamantium.MacOS.AppKit;
using Adamantium.MacOS.Foundation;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Core.Text;
using Adamantium.UI.Platforms.Cups;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>macOS through AppKit: the application's event loop on the main thread, woken from any thread by an
/// application-defined event.</summary>
public class MacOSPlatform : IApplicationPlatform
{
    /// <summary>The environment variable that, set to 1, keeps the application off the desktop: see <see cref="IsHidden"/>.
    /// </summary>
    public const string HiddenVariable = "ADAM_HIDDEN_WINDOWS";

    private const short WakeSubtype = 0x4144;

    internal readonly object ModalLock = new();

    private readonly int _threadId;
    private readonly Threading.WindowSystemQueue _work;
    private readonly List<MacOSWindowWorker> _windows = [];
    private readonly List<MacOSModality> _modalities = [];
    private readonly List<MacOSPlatform> _guests = [];
    private readonly MacOSPlatform _host;

    /// <summary>Whether the application runs where nobody sees it - driven by automation: in no Dock, never active, with
    /// windows that are on no desktop.</summary>
    internal static bool IsHidden { get; } = Environment.GetEnvironmentVariable(HiddenVariable) == "1";

    public MacOSPlatform()
    {
        _threadId = Environment.CurrentManagedThreadId;
        _work = new Threading.WindowSystemQueue(Signal);
        var pool = ObjCRuntime.PushAutoreleasePool();
        NSApplication.Launch(IsHidden ? NSApplication.ProhibitedActivationPolicy : NSApplication.RegularActivationPolicy);
        var applicationDelegate = NSObject.New(MacOSApplicationDelegate.Class);
        ObjCManagedObject.Attach(applicationDelegate, this);
        NSApplication.SetDelegate(applicationDelegate);
        // A menu open takes the events the loop is woken by.
        NSNotificationCenter.AddObserver(applicationDelegate, "menuClosed:", "NSMenuDidEndTrackingNotification");
        if (!IsHidden)
            ShowApplicationIcon();
        Screens = new MacOSDisplays();
        Displays.Platform = Screens;
        // Hidden, it reads only the user's languages: the cursor, keys, clipboard, screen and hand timings belong to who
        // sits at the computer.
        var input = new MacOSInput(this);
        PlatformSettings.Platform = IsHidden ? new MacOSHiddenSettings(input) : input;
        if (!IsHidden)
        {
            Mouse.Platform = input;
            Core.Input.Keyboard.Platform = input;
            Cursor.Platform = new MacOSCursors(this);
            Clipboard.Current = new MacOSClipboard(NSPasteboard.General);
            FileDialog.Platform = new MacOSFileDialog(this);
            NotificationArea.Platform = new MacOSMenuBar(this);
            MacOSAppearance.Follow();
        }

        ObjCRuntime.PopAutoreleasePool(pool);
    }

    /// <summary>The splash window's side of <paramref name="host"/>: the same thread and event loop, with signals and
    /// windows of its own - answered while the application starts, when the application's own signals still wait.</summary>
    internal MacOSPlatform(MacOSPlatform host)
    {
        _host = host;
        _threadId = host._threadId;
        _work = new Threading.WindowSystemQueue(Signal);
        Screens = host.Screens;
        lock (host._guests)
            host._guests.Add(this);
    }

    /// <summary>Whether a window has the mouse apart from the cursor.</summary>
    internal bool IsMouseRelative
    {
        get => Volatile.Read(ref _isMouseRelative);
        set => Volatile.Write(ref _isMouseRelative, value);
    }

    private bool _isMouseRelative;

    /// <summary>The keys of the keyboard layout in use.</summary>
    internal MacOSKeyboard Keyboard { get; } = new();

    /// <summary>Takes a splash window's side away from its host: what was asked of it is done first, and a window still
    /// up goes off screen.</summary>
    internal void Disconnect()
    {
        _host.RunOnMainThread(() =>
        {
            _work.Execute();
            MacOSWindowWorker[] windows;
            lock (ModalLock)
                windows = [.. _windows];
            foreach (var window in windows)
                window.HideWindow();
        });
        lock (_host._guests)
            _host._guests.Remove(this);
    }

    /// <summary>The monitors, and the way between AppKit's points and the pixels windows are told.</summary>
    internal MacOSDisplays Screens { get; }

    public bool CheckAccess() => Environment.CurrentManagedThreadId == _threadId;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => _work.Invoke(action, priority);

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        _work.InvokeAsync(action, priority);

    public bool HasPendingWork => _work.HasPending;

    public void Run(CancellationToken token)
    {
        using var wake = token.Register(Signal);
        BeginRunning();
        try
        {
            while (!token.IsCancellationRequested)
                AnswerNext(NSDate.DistantFuture, true);
        }
        finally
        {
            EndRunning();
        }
    }

    public void BeginRunning()
    {
        if (!IsHidden)
        {
            MacOSMenu.Show(this);
            NSApplication.Activate();
        }

        Signal();   // what was asked for while a wait took the wake
        StartModalLoopTimer();
    }

    public void EndRunning()
    {
        _modalLoopTimer?.Dispose();
        _modalLoopTimer = null;
    }

    public event Action ModalLoopTick;

    public TimeSpan ModalLoopTickPeriod
    {
        get => _modalLoopTickPeriod;
        set
        {
            if (value == _modalLoopTickPeriod)
                return;

            _modalLoopTickPeriod = value;
            if (_modalLoopTimer != null)
                StartModalLoopTimer();
        }
    }

    private TimeSpan _modalLoopTickPeriod = TimeSpan.FromSeconds(1.0 / 60);

    // Fires only while AppKit runs a loop of its own: a window moved or resized, a menu, a drag, a modal panel.
    private CFRunLoopTimer _modalLoopTimer;

    private void StartModalLoopTimer()
    {
        _modalLoopTimer?.Dispose();
        _modalLoopTimer = new CFRunLoopTimer(_modalLoopTickPeriod.TotalSeconds, () => ModalLoopTick?.Invoke());
    }

    public void PumpPending()
    {
        while (AnswerNext(NSDate.DistantPast, true))
        {
        }
    }

    // The date made for the wait is autoreleased: let go of in a pool of its own, the main thread having none around it.
    public void WaitForMessages(TimeSpan timeout)
    {
        var pool = ObjCRuntime.PushAutoreleasePool();
        try
        {
            AnswerNext(timeout == Timeout.InfiniteTimeSpan ? NSDate.DistantFuture : NSDate.SinceNow(timeout.TotalSeconds),
                true);
        }
        finally
        {
            ObjCRuntime.PopAutoreleasePool(pool);
        }

        PumpPending();
    }

    public void Wake() => Signal();

    public void Wait(Task task, CancellationToken token)
    {
        if (!CheckAccess())
        {
            Task.WaitAny([task], token);
            return;
        }

        using var wake = token.Register(Signal);
        task.ContinueWith(_ => Signal(), TaskScheduler.Default);
        while (AnswerNext(NSDate.DistantPast, false) || !task.IsCompleted)
        {
            token.ThrowIfCancellationRequested();
            if (!task.IsCompleted)
                AnswerNext(NSDate.DistantFuture, false);
        }
    }

    // AppKit's main thread is the only one some work may run on - Chromium's, for one - so it keeps answering.
    public bool WaitAnswering(Task task, TimeSpan timeout)
    {
        if (!CheckAccess())
            return Task.WaitAny([task], timeout) == 0;

        using var expiry = new CancellationTokenSource(timeout);
        using var wake = expiry.Token.Register(Signal);
        task.ContinueWith(_ => Signal(), TaskScheduler.Default);
        while (!task.IsCompleted && !expiry.IsCancellationRequested)
            AnswerNext(NSDate.DistantFuture, true);

        return task.IsCompleted;
    }

    // While the application starts its own signals wait, as on every platform: only the splash window's are answered.
    private bool AnswerNext(IntPtr until, bool answersOwn)
    {
        var pool = ObjCRuntime.PushAutoreleasePool();
        try
        {
            var nsEvent = NSApplication.NextEvent(until);
            if (nsEvent == IntPtr.Zero)
                return false;

            var type = NSEvent.TypeOf(nsEvent);
            if (type == NSEventType.ApplicationDefined && NSEvent.SubtypeOf(nsEvent) == WakeSubtype)
            {
                if (answersOwn)
                    _work.Execute();
                SignalGuests();
            }
            else if (type == NSEventType.KeyUp && NSApplication.KeyWindow is var key && key != IntPtr.Zero &&
                     (NSEvent.ModifierFlagsOf(nsEvent) & NSEventModifierFlags.Command) != 0)
                NSWindow.SendEvent(key, nsEvent);   // NSApplication keeps a key's release to itself while Command is held
            else if (Carried != null && type is NSEventType.LeftMouseDragged or NSEventType.MouseMoved)
                Carried.CarryUnderPointer();   // a carried window takes the mouse's moves, whichever window they were for
            else
            {
                // Letting go puts the carried window down and goes on as a release - to the window pressed in, if still open.
                if (type == NSEventType.LeftMouseUp)
                    Carried?.EndCarrying();
                NSApplication.SendEvent(nsEvent);
            }

            return true;
        }
        finally
        {
            ObjCRuntime.PopAutoreleasePool(pool);
        }
    }

    private void SignalGuests()
    {
        MacOSPlatform[] guests;
        lock (_guests)
        {
            if (_guests.Count == 0)
                return;

            guests = [.. _guests];
        }

        foreach (var guest in guests)
            guest._work.Execute();
    }

    internal void Signal()
    {
        var pool = ObjCRuntime.PushAutoreleasePool();
        NSApplication.PostEvent(NSEvent.CreateApplicationDefined(WakeSubtype));
        ObjCRuntime.PopAutoreleasePool(pool);
    }

    // Another application's window is given by its number, which is no window's handle here.
    public IntPtr WindowFromScreenPoint(PixelPoint point)
    {
        if (IsHidden)
            return IntPtr.Zero;

        var pool = ObjCRuntime.PushAutoreleasePool();
        var number = NSWindow.NumberAt(Screens.ToPoints(point.X, point.Y));
        ObjCRuntime.PopAutoreleasePool(pool);
        foreach (var window in AllWindows())
        {
            if (window.IsNumbered(number, out var handle))
                return handle;
        }

        return number;
    }

    internal void Register(MacOSWindowWorker worker)
    {
        lock (ModalLock)
            _windows.Add(worker);
    }

    private bool _cornerRadiusTaken;

    /// <summary>Takes the radius AppKit rounds titled windows with, asked of the first one that says, as the theme's
    /// <c>WindowCornerRadius</c>: written now, and again after each theme load, which brings the theme's own.</summary>
    internal void TakeWindowCornerRadius(IntPtr nsWindow, IUIApplication application)
    {
        if (_cornerRadiusTaken)
            return;

        var radius = NSWindow.CornerRadiusOf(nsWindow);
        if (!(radius > 0))
            return;

        _cornerRadiusTaken = true;
        application.Dispatcher.Invoke(() =>
        {
            WriteWindowCornerRadius(application, radius);
            application.ThemeManager.ThemeChanged += (_, _) => WriteWindowCornerRadius(application, radius);
        });
    }

    private static void WriteWindowCornerRadius(IUIApplication application, double radius) =>
        application.ResourceManager.SetResourceInScope("WindowCornerRadius", new CornerRadius(radius),
            ResourceScope.Theme);

    internal void Unregister(MacOSWindowWorker worker)
    {
        lock (ModalLock)
            _windows.Remove(worker);
    }

    /// <summary>The window the mouse carries now, for a host that follows where it is taken; main thread.</summary>
    internal MacOSWindowWorker Carried { get; set; }

    /// <summary>Whether the left button is held in any of the windows; main thread.</summary>
    internal bool IsAnyWindowPressed()
    {
        lock (ModalLock)
        {
            foreach (var window in _windows)
            {
                if (window.IsPressed)
                    return true;
            }
        }

        return false;
    }

    internal void Register(MacOSModality modality)
    {
        lock (ModalLock)
            _modalities.Add(modality);
    }

    internal void Unregister(MacOSModality modality)
    {
        lock (ModalLock)
            _modalities.Remove(modality);
    }

    /// <summary>Fills <paramref name="others"/> with the open windows other than that of <paramref name="modality"/>: those
    /// a modal window keeps from input.</summary>
    internal void CollectOthers(MacOSModality modality, List<MacOSModality> others)
    {
        lock (ModalLock)
        {
            foreach (var other in _modalities)
            {
                if (other != modality)
                    others.Add(other);
            }
        }
    }

    /// <summary>The hidden application's open windows (<see cref="IsHidden"/>), the one activated last at the end; the loop
    /// thread's.</summary>
    internal List<MacOSHiddenWindowWorker> HiddenWindows { get; } = [];

    /// <summary>What carries a hidden window by the pointer, for a host that follows where it is taken.</summary>
    internal MacOSHiddenWindowCarry HiddenCarry { get; } = new();

    /// <summary>Raises on the loop thread what AppKit told this one, in the order it came: the visual tree is not to
    /// be touched from the main thread.</summary>
    internal static void DispatchInput(Action raise)
    {
        if (UIApplication.Current?.Dispatcher is { } dispatcher)
            dispatcher.Post(raise);
        else
            raise();
    }

    /// <summary>Runs <paramref name="action"/> on the main thread, the only one AppKit may be called from: at once
    /// when called there, else queued.</summary>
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

    /// <summary>The same, and waits for it. A modal panel in it takes the events the loop is woken by, so it is woken
    /// after.</summary>
    internal void RunOnMainThreadAndWait(Action action)
    {
        try
        {
            if (CheckAccess())
                RunOnMainThread(action);
            else
                InvokeAsync(() => RunOnMainThread(action)).GetAwaiter().GetResult();
        }
        finally
        {
            Signal();
        }
    }

    /// <summary>The windows a shown <paramref name="owner"/> has, the splash window's side included, join it.</summary>
    internal void JoinOwned(IntPtr owner)
    {
        foreach (var window in AllWindows())
            window.JoinIfOwnedBy(owner);
    }

    /// <summary>The windows of an <paramref name="owner"/> going off screen stay there: AppKit would take a window's
    /// children with it.</summary>
    internal void LeaveOwned(IntPtr owner)
    {
        foreach (var window in AllWindows())
            window.LeaveIfOwnedBy(owner);
    }

    /// <summary>The application is shown again after being hidden: windows opened meanwhile join their owners.</summary>
    internal void JoinAllOwned()
    {
        foreach (var window in AllWindows())
            window.JoinOwned();
    }

    private List<MacOSWindowWorker> AllWindows()
    {
        var host = _host ?? this;
        var windows = new List<MacOSWindowWorker>();
        lock (host.ModalLock)
            windows.AddRange(host._windows);
        lock (host._guests)
        {
            foreach (var guest in host._guests)
            {
                lock (guest.ModalLock)
                    windows.AddRange(guest._windows);
            }
        }

        return windows;
    }

    /// <summary>What works for a window; null for one that is not open.</summary>
    internal MacOSWindowWorker WorkerOf(IWindow window) =>
        window == null ? null : AllWindows().Find(worker => ReferenceEquals(worker.Window, window));

    private static void ShowApplicationIcon()
    {
        if (ApplicationIcon.Load() is not { Pictures.Count: > 0 } icon)
            return;

        var picture = icon.Pictures[0];
        var cgImage = CGImage.FromPremultipliedBgra(picture.PremultipliedBgra, picture.Size, picture.Size);
        var image = NSImage.FromCGImage(cgImage, new CGSize(picture.Size, picture.Size));
        NSApplication.SetIconImage(image);
        NSObject.Release(image);
        CoreGraphicsInterop.Release(cgImage);
    }

    public static void Initialize(IContainerRegistry resolver)
    {
        resolver.RegisterSingleton<IApplicationPlatform, MacOSPlatform>();
        resolver.RegisterSingleton<IDragGhost, MacOSDragGhost>();
        resolver.RegisterSingleton<INativeDragDrop, MacOSDragDrop>();
        var spelling = new MacOSSpelling();
        resolver.RegisterInstance<ISpellChecker>(spelling);
        resolver.RegisterInstance<IWordPredictor>(spelling);
        resolver.RegisterSingleton<ISystemStartup, LaunchAgentStartup>();
        if (!IsHidden)
            resolver.RegisterSingleton<Multiverse.Input.IGamepadBackend, MacOSGamepadBackend>();
        FileManager.Platform = new FinderFileManager();
        Trash.Platform = new FinderTrash();
        SystemPrinting.Platform = new CupsPrintPlatform();
    }
}
