using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.Wayland;

using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Platforms.Wayland;

/// <summary>The application on a Wayland compositor: the connection, its globals, and the loop over its socket. Desktop
/// coordinates are a window's own: Wayland gives a client no position on the desktop.</summary>
public sealed unsafe class WaylandPlatform : IApplicationPlatform, Linux.IPortalParent
{
    private readonly Thread windowSystemThread;
    private readonly Threading.WindowSystemQueue work;
    private readonly int signalFd;
    private readonly Dictionary<nint, WaylandWindowWorker> windows = new();
    private readonly object _windowsLock = new();
    private ApplicationIcon icon;
    private bool iconRead;

    public WaylandPlatform() : this(true)
    {
    }

    /// <summary>A connection of its own for the splash window when not <paramref name="application"/>: the seat for its
    /// input and nothing the application keeps - no clipboard, drag and drop, session, input method or tablet - and no
    /// claim on the input devices every window shares.</summary>
    internal WaylandPlatform(bool application)
    {
        IsApplication = application;
        windowSystemThread = Thread.CurrentThread;
        work = new Threading.WindowSystemQueue(Signal);
        Display = WaylandDisplay.Connect();

        var registry = Display.GetRegistry();
        WlSeat seat = null;
        WlDataDeviceManager dataDevices = null;
        ZwpPrimarySelectionDeviceManagerV1 primarySelections = null;
        ZwpTabletManagerV2 tablets = null;
        XdgSessionManagerV1 sessions = null;
        ZwpTextInputManagerV3 textInputs = null;
        registry.Global += (name, @interface, version) =>
        {
            switch (@interface)
            {
                case WlCompositor.InterfaceName:
                    Compositor = registry.Bind<WlCompositor>(name, Math.Min(version, 6));
                    break;
                case XdgWmBase.InterfaceName:
                    WmBase = registry.Bind<XdgWmBase>(name, Math.Min(version, 6));
                    break;
                case WlSeat.InterfaceName when seat == null:
                    seat = registry.Bind<WlSeat>(name, Math.Min(version, 9));
                    break;
                case WpViewporter.InterfaceName:
                    Viewporter = registry.Bind<WpViewporter>(name, 1);
                    break;
                case WpFractionalScaleManagerV1.InterfaceName:
                    FractionalScale = registry.Bind<WpFractionalScaleManagerV1>(name, 1);
                    break;
                case WpCursorShapeManagerV1.InterfaceName:
                    CursorShapes = registry.Bind<WpCursorShapeManagerV1>(name, 1);
                    break;
                case ZxdgDecorationManagerV1.InterfaceName:
                    Decorations = registry.Bind<ZxdgDecorationManagerV1>(name, 1);
                    break;
                case WlShm.InterfaceName:
                    Shm = registry.Bind<WlShm>(name, 1);
                    break;
                case WlSubcompositor.InterfaceName:
                    Subcompositor = registry.Bind<WlSubcompositor>(name, 1);
                    break;
                case XdgToplevelDragManagerV1.InterfaceName:
                    ToplevelDrags = registry.Bind<XdgToplevelDragManagerV1>(name, 1);
                    break;
                case ZwpPrimarySelectionDeviceManagerV1.InterfaceName:
                    primarySelections = registry.Bind<ZwpPrimarySelectionDeviceManagerV1>(name, 1);
                    break;
                case ZwpRelativePointerManagerV1.InterfaceName:
                    RelativePointers = registry.Bind<ZwpRelativePointerManagerV1>(name, 1);
                    break;
                case ZwpTextInputManagerV3.InterfaceName:
                    textInputs = registry.Bind<ZwpTextInputManagerV3>(name, 1);
                    break;
                case XdgSessionManagerV1.InterfaceName:
                    sessions = registry.Bind<XdgSessionManagerV1>(name, 1);
                    break;
                case ZwpTabletManagerV2.InterfaceName:
                    tablets = registry.Bind<ZwpTabletManagerV2>(name, 1);
                    break;
                case ZxdgExporterV2.InterfaceName:
                    Exporter = registry.Bind<ZxdgExporterV2>(name, 1);
                    break;
                case ZwpPointerGesturesV1.InterfaceName:
                    PointerGestures = registry.Bind<ZwpPointerGesturesV1>(name, 1);
                    break;
                case ZwpPointerConstraintsV1.InterfaceName:
                    PointerConstraints = registry.Bind<ZwpPointerConstraintsV1>(name, 1);
                    break;
                case XdgActivationV1.InterfaceName:
                    Activation = registry.Bind<XdgActivationV1>(name, 1);
                    break;
                case XdgToplevelIconManagerV1.InterfaceName:
                    ToplevelIcons = registry.Bind<XdgToplevelIconManagerV1>(name, 1);
                    break;
                case WpAlphaModifierV1.InterfaceName:
                    AlphaModifiers = registry.Bind<WpAlphaModifierV1>(name, 1);
                    break;
                case WlDataDeviceManager.InterfaceName:
                    dataDevices = registry.Bind<WlDataDeviceManager>(name, Math.Min(version, 3));
                    break;
                case WlOutput.InterfaceName:
                    Outputs.Add(name, registry.Bind<WlOutput>(name, Math.Min(version, 4)));
                    break;
                case ZxdgOutputManagerV1.InterfaceName:
                    Outputs.SetManager(registry.Bind<ZxdgOutputManagerV1>(name, Math.Min(version, 3)));
                    break;
            }
        };
        registry.GlobalRemove += Outputs.Remove;
        Display.Roundtrip();

        if (Compositor == null || WmBase == null)
        {
            throw new PlatformNotSupportedException(
                "The Wayland compositor offers no wl_compositor or xdg_wm_base, so it can show no window.");
        }

        WmBase.Ping += serial => WmBase.Pong(serial);

        signalFd = PosixInterop.EventFd(0, PosixInterop.EventFdNonBlock | PosixInterop.EventFdCloseOnExec);
        Seat = new WaylandSeat(this, seat);

        Display.Roundtrip();
        if (!application)
        {
            return;
        }

        if (dataDevices != null && seat != null)
        {
            DataDevice = new WaylandDataDevice(this, dataDevices, seat);
            WindowDrag = new WaylandWindowDrag(this, DataDevice);
            Clipboard.Current = new WaylandClipboard(this, DataDevice);
        }

        if (sessions != null)
        {
            Session = new WaylandSession(sessions, AppId);
        }
        if (textInputs != null && seat != null)
        {
            TextInput = new WaylandTextInput(this, textInputs, seat);
        }

        if (tablets != null && seat != null)
        {
            Tablet = new WaylandTablet(this, Seat, tablets.GetTabletSeat(seat));
        }

        if (primarySelections != null && seat != null)
        {
            Clipboard.PrimarySelection = new WaylandPrimarySelection(this, primarySelections, seat);
        }

        Cursor.Platform = Seat;
        Mouse.Platform = Seat;
        Keyboard.Platform = Seat;
        PlatformSettings.Platform = Seat;
        Displays.Platform = Outputs;
    }

    public WaylandDisplay Display { get; }

    /// <summary>Whether this is the application's connection, not the splash window's own.</summary>
    internal bool IsApplication { get; }

    public WlCompositor Compositor { get; private set; }

    public XdgWmBase WmBase { get; private set; }

    public WpViewporter Viewporter { get; private set; }

    public WpFractionalScaleManagerV1 FractionalScale { get; private set; }

    public WpCursorShapeManagerV1 CursorShapes { get; private set; }

    public ZxdgDecorationManagerV1 Decorations { get; private set; }

    public XdgToplevelDragManagerV1 ToplevelDrags { get; private set; }

    public XdgActivationV1 Activation { get; private set; }

    /// <summary>Gives toplevels their icon; null where the compositor offers none (GNOME takes it from the desktop entry).
    /// </summary>
    public XdgToplevelIconManagerV1 ToplevelIcons { get; private set; }

    /// <summary>Lays a surface down with its alpha times a factor; null where the compositor offers none (Mutter 51).
    /// </summary>
    public WpAlphaModifierV1 AlphaModifiers { get; private set; }

    /// <summary>The application's icon, read the first time it is asked for; null where it carries none.</summary>
    internal ApplicationIcon Icon
    {
        get
        {
            if (!iconRead)
            {
                icon = ApplicationIcon.Load();
                iconRead = true;
            }

            return icon;
        }
    }

    public ZwpRelativePointerManagerV1 RelativePointers { get; private set; }

    public ZwpPointerConstraintsV1 PointerConstraints { get; private set; }

    public ZwpPointerGesturesV1 PointerGestures { get; private set; }

    public ZxdgExporterV2 Exporter { get; private set; }

    /// <summary>What the compositor knows the application by.</summary>
    internal static string AppId => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? "adamantium";

    /// <summary>The session that brings windows back where they were; null where the compositor keeps none.</summary>
    internal WaylandSession Session { get; }

    /// <summary>The input method; null where the compositor has none.</summary>
    internal WaylandTextInput TextInput { get; }

    /// <summary>The seat's drawing tablets; null where the compositor has none.</summary>
    internal WaylandTablet Tablet { get; }

    /// <summary>The monitors.</summary>
    internal WaylandOutputs Outputs { get; } = new();

    public WlShm Shm { get; private set; }

    public WlSubcompositor Subcompositor { get; private set; }

    internal WaylandSeat Seat { get; }

    internal WaylandDataDevice DataDevice { get; }

    /// <summary>A window carried in a drag; null where the compositor has no drag and drop.</summary>
    internal WaylandWindowDrag WindowDrag { get; }

    /// <summary>Drag and drop, once the first window has registered with it.</summary>
    internal WaylandDragDrop DragDrop { get; set; }

    public bool CheckAccess() => windowSystemThread == Thread.CurrentThread;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) => work.Invoke(action, priority);

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        work.InvokeAsync(action, priority);

    public bool HasPendingWork => work.HasPending;

    /// <summary>Waits on the compositor's socket and on <see cref="Signal"/> at once, spinning nowhere: the splash
    /// window's loop, which has no frame loop of its own here.</summary>
    public void Run(CancellationToken token)
    {
        using var wake = token.Register(Signal);
        while (!token.IsCancellationRequested)
        {
            PumpOnce(-1);
        }
    }

    public void PumpPending() => PumpOnce(0);

    public void WaitForMessages(TimeSpan timeout) =>
        PumpOnce(timeout == Timeout.InfiniteTimeSpan ? -1 : (int)Math.Clamp(Math.Ceiling(timeout.TotalMilliseconds), 0, int.MaxValue));

    public void Wake() => Signal();

    // The compositor runs no loop of its own on this thread - moves and drags are its, answered here: nothing to tick.
    public event Action ModalLoopTick
    {
        add { }
        remove { }
    }

    public TimeSpan ModalLoopTickPeriod { get; set; }

    // One turn: the compositor's events and the queued work, waiting up to timeoutMs for them (-1 without end) - less
    // while a key repeats or a drag asks again.
    private void PumpOnce(int timeoutMs)
    {
        var fds = stackalloc PosixPollFd[2];
        while (!Display.PrepareRead())
        {
            Display.DispatchPending();
        }

        Display.Flush();

        fds[0] = new PosixPollFd { Fd = Display.FileDescriptor, Events = PosixInterop.PollIn };
        fds[1] = new PosixPollFd { Fd = signalFd, Events = PosixInterop.PollIn };
        var ready = PosixInterop.Poll(fds, 2, Sooner(timeoutMs, Sooner(Seat.RepeatTimeout(), DragDrop?.AskTimeout() ?? -1)));

        if (ready > 0 && (fds[0].Revents & PosixInterop.PollIn) != 0)
        {
            Display.ReadEvents();
        }
        else
        {
            Display.CancelRead();
        }

        Display.DispatchPending();
        Seat.Flush();

        if (ready > 0 && (fds[1].Revents & PosixInterop.PollIn) != 0)
        {
            ulong count;
            PosixInterop.Read(signalFd, &count, sizeof(ulong));
            work.Execute();
        }

        Seat.Repeat();
        DragDrop?.AskAgain();
    }

    private static int Sooner(int a, int b) => a < 0 ? b : b < 0 ? a : Math.Min(a, b);

    /// <summary>Closes a connection of its own once its loop has ended; the application's lasts as long as the process.
    /// </summary>
    internal void Disconnect()
    {
        if (IsApplication)
        {
            throw new InvalidOperationException("The application's connection is never closed.");
        }

        Display.Dispose();
        PosixInterop.Close(signalFd);
    }

    private void Signal()
    {
        ulong one = 1;
        PosixInterop.Write(signalFd, &one, sizeof(ulong));
    }

    /// <summary>Zero: a client cannot ask what is on the desktop, so a drag falls back to the client bounds.</summary>
    public IntPtr WindowFromScreenPoint(PixelPoint point) => IntPtr.Zero;

    internal void Register(WaylandWindowWorker worker, nint surface)
    {
        lock (_windowsLock)
        {
            windows[surface] = worker;
        }
    }

    internal void Unregister(nint surface)
    {
        lock (_windowsLock)
        {
            windows.Remove(surface);
        }
    }

    /// <summary>The window whose surface an event names; null for a surface that is not a window of ours.</summary>
    internal WaylandWindowWorker Find(WlSurface surface) => surface == null ? null : Find(surface.Handle);

    internal WaylandWindowWorker Find(nint surface)
    {
        lock (_windowsLock)
        {
            return windows.GetValueOrDefault(surface);
        }
    }

    /// <summary>Guards which modal windows keep which windows of this connection from input.</summary>
    internal readonly object ModalLock = new();

    /// <summary>Fills <paramref name="others"/> with the windows of this connection other than <paramref name="worker"/>:
    /// those a modal window keeps from input.</summary>
    internal void CollectOthers(WaylandWindowWorker worker, List<WaylandWindowWorker> others)
    {
        lock (_windowsLock)
        {
            foreach (var other in windows.Values)
            {
                if (other != worker)
                {
                    others.Add(other);
                }
            }
        }
    }

    string Linux.IPortalParent.PortalParentOf(IntPtr owner)
    {
        if (owner == IntPtr.Zero)
        {
            owner = UIAppContext.Current?.UIContext?.UIApplication?.ActiveWindow?.Handle ?? IntPtr.Zero;
        }

        var handle = Find(owner)?.ExportHandle();
        return handle == null ? string.Empty : "wayland:" + handle;
    }

    /// <summary>Runs on the thread that dispatches the compositor's events: at once from it, queued from any other. What
    /// must reach the compositor in the order asked, from that thread too, is queued (<see cref="Invoke"/>).</summary>
    internal void RunOnWindowSystemThread(Action action)
    {
        if (CheckAccess())
        {
            action();
        }
        else
        {
            Invoke(action);
        }
    }

    /// <summary>Raises on the loop thread what came in on this one, in the order it came - as the Win32 worker does
    /// with its messages: the visual tree is not to be touched from here.</summary>
    internal static void DispatchInput(Action raise)
    {
        if (UIApplication.Current?.Dispatcher is { } dispatcher)
        {
            dispatcher.Post(raise);
        }
        else
        {
            raise();
        }
    }

    public static void Initialize(IContainerRegistry resolver)
    {
        resolver.RegisterSingleton<IApplicationPlatform, WaylandPlatform>();
        resolver.RegisterSingleton<IDragGhost, WaylandDragGhost>();
        resolver.RegisterSingleton<INativeDragDrop, WaylandDragDrop>();
        resolver.RegisterSingleton<ISyntheticPointerInput, WaylandSyntheticPointerInput>();
    }
}
