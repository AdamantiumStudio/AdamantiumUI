using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Core.Events;
using Adamantium.ECS;
using Adamantium.Multiverse;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.AggregatorEvents;
using Adamantium.UI.ApplicationModel;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Input;
using Adamantium.Localization;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Rendering;
using Adamantium.UI.Input;
using Adamantium.UI.Platforms.Windows;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.EntityServices;
using Adamantium.UI.Events;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Docking;
using Adamantium.UI.Controls.Navigation;
using Adamantium.UI.Navigation;
using Adamantium.UI.Platforms.Browser;
using Adamantium.UI.Platforms.IOS;
using Adamantium.UI.Platforms.MacOS;
using Adamantium.UI.Rendering;
using Adamantium.UI.Themes.FluentTheme;
using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using UnhandledExceptionEventArgs = Adamantium.UI.Core.RoutedEvents.UnhandledExceptionEventArgs;
using UnhandledExceptionEventHandler = Adamantium.UI.Core.RoutedEvents.UnhandledExceptionEventHandler;

namespace Adamantium.UI;

public abstract class UIApplication : FundamentalUIComponent, IAdamantiumApplication, IUIApplication, IWindowPlatformService,
    Diagnostics.IApplicationDiagnostics
{
    private readonly object applicationLocker = new object();
    
    private Dictionary<IWindow, WindowRenderService> windowToSystem;
    private WindowRenderService[] _windowServices = [];
    // The windows as last added or removed, read by the loop without the render gate a frame holds while it presents;
    // added on the loop, removed on the pump's thread, each under _windowsLock.
    private IWindow[] _windows = [];
    private readonly object _windowsLock = new();
    private readonly Dictionary<IWindow, Entity> windowToEntity = new();

    private double accumulatedFrameTime;
    private TimeSpan totalTime;
    private int _countedFrames;
    private long _countingSince = Stopwatch.GetTimestamp();
    private PreciseTimer preciseTimer;
    private Double fpsTime;
    private Int32 fpsCounter;
    private AppTime appTime;
        
    private IWindow mainWindow;
    private AdamantiumCollection<IWindow> windowsCollection;
    private List<IWindow> addedWindows;
    private bool firstWindowAdded;
    private readonly HashSet<IWindow> _hiddenByApplication = [];
    private Thread applicationLoopThread;
    // Ends with the loop's last work, its exiting handlers' too.
    private readonly TaskCompletionSource _loopEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _drivenByHost;
    private bool _runsOnPage;
    private long _hostTickEnded;
    private CancellationTokenSource cancellationTokenSource;

    // The loop never waits for the render: past MaxFramesInFlight unrendered frames it stops recording, not updating.
    private Thread renderThread;
    // Held around each render frame, so window teardown and shutdown never dispose a device mid-frame.
    private readonly object _renderGate = new object();
    // ShutDown can arrive from any thread at any time; this guards re-entry.
    private volatile bool _isShuttingDown;

    // The teardown ShutDown does - services unloaded, the device freed - over, whichever thread did it.
    private readonly TaskCompletionSource _tornDown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _uiThreadExit;
    private int _framesInFlight;
    private AppTime _renderAppTime;   // time of the newest recorded frame
    private const int MaxFramesInFlight = 2;
    private const int RetainedLogRuns = 10;
    private const long LogSizeLimitBytes = 32L * 1024 * 1024;
    private const int IdleWakeMs = 250;
    private const double StallFrameSeconds = 1.0 / 20.0;
    private const double StallAnimationStep = 0.004;
    private const int DiscardReleasesPerFrame = 128;
    private long _loopFrameDue;
    private double _lastWaitSeconds;   // how long the last WaitForWork waited
    private double _waitedSeconds;     // how much of the frame time the app time carries was waiting, not working
    private double _accumulatedWaitSeconds;
    private IVisualRenderer _visualRenderer;
    private bool _recordedThisFrame;
    private const int LoopExitWaitMs = 2000;
    private const int UIThreadExitingWaitMs = 15000;
    private const int UIThreadExitNotRaised = 0;
    private const int UIThreadExitRaising = 1;
    private const int UIThreadExitRaised = 2;
    private const double LowestLoopRate = 60;
    private long _frameRequestsRecorded = -1;
    private bool _withheldSinceShown;
    private bool _recordSkipped;

    private readonly record struct Claims(bool AnyDrawn, bool AnyDrawable, bool LeftWaiting);

    private long _publishedFrame;
    private bool _drawFailing;
    // A frame that failed to draw is not tried again on the next one: the GPU out of memory - held by a game, say - stays
    // so for a while, and a frame failing every frame would only throw and log for nothing. The wait doubles from the
    // shortest to the longest while frames keep failing; one that draws ends it.
    private const int ShortestDrawRetryMs = 100;
    private const int LongestDrawRetryMs = 2000;
    private int _drawRetryMs;
    private long _drawRetryAt;
    private bool _loopFailing;
    private long _presentedFrame;
    private long _requestsAtRecord;
    private long _loadsAtRecord;
    private readonly HashSet<IWindow> _minimizedWindows = [];
    private readonly HashSet<IWindow> _hiddenWindows = [];
    private IWindow[] _arrivingWindows = [];
    private int _arrivingAt;
    private readonly HashSet<IWindow> _closedOnArrival = [];
    private string _unrecordedBecause;
    private readonly List<TaskCompletionSource> _idleWaiters = [];
    private long _idleFrame = -1;
    private readonly object _debugToolsLock = new();
    private readonly Dictionary<Diagnostics.IDebugTool, bool> _debugTools = new();
    private readonly HashSet<Diagnostics.IDebugTool> _debugToolsToDetach = [];
    private SplashScreen _splash;
    private readonly CancellationTokenSource _startupCancellation = new();
    private volatile bool _startupDone;
    private int _splashHolds;
    private ApplicationBlueprintAttribute _blueprintAttribute;
    private bool _loopStarted;
    private InstanceSlot _instanceSlot;
    private string _activationToken = TakeLaunchToken();

    protected UIApplication()
    {
        Current = this;
        UIAppContext.Initialize(this, this);
        DesiredFPS = 60;
        appTime = new AppTime();
        windowToSystem = new Dictionary<IWindow, WindowRenderService>();
        addedWindows = new List<IWindow>();
        windowsCollection = new AdamantiumCollection<IWindow>();
        
        preciseTimer = new PreciseTimer();

        Container = new AdamantiumDependencyContainer();
        EventAggregator = Container.Resolve<IEventAggregator>();
        ApplicationBuilder.Build(Container, ConfigureGraphicsBackends);
        ResourceManager = CreateResourceManager();
        ThemeManager = CreateThemeManager(ResourceManager);

        GraphicsDeviceService = new GraphicsDeviceService(Container.Resolve<IGraphicsDeviceFactory>(), EnableGraphicsDebug,
            CreateGraphicsSettings());
        GraphicsDeviceService.DeviceLost += OnDeviceLost;
        Container.RegisterInstance<IGraphicsDeviceService>(GraphicsDeviceService);
        Container.RegisterSingleton<IResourceFactory, ResourceFactory>();
        Container.RegisterSingleton<IGraphicsContext, GraphicsContext>();
        GraphicsContext = Container.Resolve<IGraphicsContext>();
        var satellites = new Satellites();
        satellites.Add<IAdamantiumApplication>(this);
        EntityWorld = new EntityWorld(Container, satellites);
        RegisterBasicServices(Container);

        ConfigureLogging();
    }

    protected virtual IThemeManager CreateThemeManager(IResourceManager resources)
    {
        return new ThemeManager(resources, () => Windows);
    }

    /// <summary>How the application draws. Called from the constructor, before a subclass's fields are set.</summary>
    protected virtual GraphicsSettings CreateGraphicsSettings() => GraphicsSettings.CreateDefault();

    /// <summary>The back ends to draw with, the preferred first. Called from the constructor, before a subclass's fields
    /// are set.</summary>
    protected virtual void ConfigureGraphicsBackends(GraphicsDeviceFactoryBuilder graphics) =>
        graphics.WithPlatformBackends();

    protected virtual IResourceManager CreateResourceManager()
    {
        var resourceManager = new ResourceManager();
        
        return resourceManager;
    }

    private void ConfigureLogging()
    {
        if (OperatingSystem.IsBrowser())
        {
            // The page's console: a file there is the page's memory.
            Log.Logger = new LoggerConfiguration().MinimumLevel.Information()
                .WriteTo.Console(theme: ConsoleTheme.None, standardErrorFromLevel: Serilog.Events.LogEventLevel.Error)
                .CreateLogger();
            return;
        }

        // On an iPad the application's own folder takes no files, and the console no colors; an installed application's
        // is signed or read-only.
        var place = OperatingSystem.IsIOS() || ApplicationData.InstalledName != null
            ? ApplicationData.Folder
            : AppContext.BaseDirectory;
        var directory = Path.Combine(place, "logs");
        Directory.CreateDirectory(directory);
        SweepOldLogs(directory);

        var path = Path.Combine(directory,
            string.Create(CultureInfo.InvariantCulture, $"adamantium_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt"));

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Console(theme: OperatingSystem.IsIOS() ? ConsoleTheme.None : AnsiConsoleTheme.Code)
            // Stops at the limit instead of rolling: the first occurrences, the ones worth reading, are at the top.
            .WriteTo.File(path, fileSizeLimitBytes: LogSizeLimitBytes, rollOnFileSizeLimit: false)
            .CreateLogger();
    }

    private static void SweepOldLogs(string directory)
    {
        try
        {
            var stale = new DirectoryInfo(directory)
                .GetFiles("adamantium_*.txt")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(RetainedLogRuns);

            foreach (var file in stale) file.Delete();
        }
        catch (IOException)
        {
            // Held open by another instance; not worth failing a launch over.
        }
    }

    public static UIApplication Current { get; private set; }

    public static readonly AdamantiumProperty EnableGraphicsDebugProperty =
        AdamantiumProperty.Register(nameof(EnableGraphicsDebug), typeof(bool), typeof(UIApplication),
            new PropertyMetadata(false, GraphicsDebugChangedCallback));

    private static void GraphicsDebugChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is UIApplication { GraphicsDeviceService: not null } ui)
        {
            Log.Logger.Debug("GraphicsDebugChangedCallback called");
            ui.GraphicsDeviceService.IsInDebugMode = (bool)e.NewValue;
            ui.GraphicsDeviceService.DeviceUpdateNeeded = true;
        }
    }

    /// <summary>Whether the graphics device runs with its debug layer, which reports the misuse of it; switching it
    /// remakes the device. The blueprint states it; a value set in code before <see cref="Run()"/> wins.</summary>
    public bool EnableGraphicsDebug
    {
        get => GetValue<bool>(EnableGraphicsDebugProperty);
        set => SetValue(EnableGraphicsDebugProperty, value);
    }

    public static readonly AdamantiumProperty PresentPolicyProperty = AdamantiumProperty.Register(nameof(PresentPolicy),
        typeof(Graphics.Core.Presentation.PresentPolicy), typeof(UIApplication),
        new PropertyMetadata(Graphics.Core.Presentation.PresentPolicy.Adaptive));

    /// <summary>The presentation policy of every window that does not set its own <see cref="IWindow.PresentPolicy"/>.
    /// Set it at startup: swapchains that already exist are not rebuilt. The blueprint states it; a value set in code
    /// before <see cref="Run()"/> wins.</summary>
    public Graphics.Core.Presentation.PresentPolicy PresentPolicy
    {
        get => GetValue<Graphics.Core.Presentation.PresentPolicy>(PresentPolicyProperty);
        set => SetValue(PresentPolicyProperty, value);
    }

    public static readonly AdamantiumProperty DefaultScreenProperty = AdamantiumProperty.Register(nameof(DefaultScreen),
        typeof(string), typeof(UIApplication), new PropertyMetadata(null));

    /// <summary>The monitor a window with no place of its own opens on, instead of the one under the pointer: the one
    /// whose id ends with this, in any case - <c>DISPLAY2</c> on Windows, say; null, or a monitor not connected, opens
    /// it on the pointer's. The blueprint's <c>DefaultScreen</c> sets it; what the application's code sets wins.</summary>
    public string DefaultScreen
    {
        get => GetValue<string>(DefaultScreenProperty);
        set => SetValue(DefaultScreenProperty, value);
    }

    public static readonly AdamantiumProperty UpdateRateProperty = AdamantiumProperty.Register(nameof(UpdateRate),
        typeof(uint), typeof(UIApplication), new PropertyMetadata(IUIApplication.DefaultUpdateRate, RefreshRatesChanged));

    /// <summary>How often the loop updates, in hertz: exactly that often, idle or not. 0, the default: at the pace of the
    /// fastest window's screen, no slower than 60 so input is not held up, and only while something changes.</summary>
    public uint UpdateRate
    {
        get => GetValue<uint>(UpdateRateProperty);
        set => SetValue(UpdateRateProperty, value);
    }

    public static readonly AdamantiumProperty UnlimitedUpdateRateProperty = AdamantiumProperty.Register(
        nameof(UnlimitedUpdateRate), typeof(bool), typeof(UIApplication), new PropertyMetadata(false, RefreshRatesChanged));

    /// <summary>Whether the loop updates without waiting at all, one update after another - to measure what an update
    /// costs; the windows' drawing has its own <see cref="UnlimitedRefreshRate"/>.</summary>
    public bool UnlimitedUpdateRate
    {
        get => GetValue<bool>(UnlimitedUpdateRateProperty);
        set => SetValue(UnlimitedUpdateRateProperty, value);
    }

    private double _loopRate = LowestLoopRate;

    double Diagnostics.IApplicationDiagnostics.LoopRate => _loopRate;

    public static readonly AdamantiumProperty RefreshRateProperty = AdamantiumProperty.Register(nameof(RefreshRate),
        typeof(uint), typeof(UIApplication), new PropertyMetadata(0u, RefreshRatesChanged));

    public static readonly AdamantiumProperty MinimumRefreshRateProperty = AdamantiumProperty.Register(
        nameof(MinimumRefreshRate), typeof(uint), typeof(UIApplication), new PropertyMetadata(0u, RefreshRatesChanged));

    public static readonly AdamantiumProperty MaximumRefreshRateProperty = AdamantiumProperty.Register(
        nameof(MaximumRefreshRate), typeof(uint?), typeof(UIApplication), new PropertyMetadata(null, RefreshRatesChanged));

    public static readonly AdamantiumProperty UnlimitedRefreshRateProperty = AdamantiumProperty.Register(
        nameof(UnlimitedRefreshRate), typeof(bool), typeof(UIApplication), new PropertyMetadata(false, UnlimitedRefreshRateChanged));

    private static void RefreshRatesChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as UIApplication)?.Dispatcher?.Request();

    private static void UnlimitedRefreshRateChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (Equals(e.OldValue, e.NewValue) || component is not UIApplication application)
        {
            return;
        }

        foreach (var window in application.Windows)
        {
            if (window.UnlimitedRefreshRate == null)
            {
                window.Renderer?.InvalidatePresenter();
            }
        }

        application.Dispatcher?.Request();
    }

    /// <summary>The windows' <see cref="IWindow.UnlimitedRefreshRate"/> where they set none; false by default.</summary>
    public bool UnlimitedRefreshRate
    {
        get => GetValue<bool>(UnlimitedRefreshRateProperty);
        set => SetValue(UnlimitedRefreshRateProperty, value);
    }

    /// <summary>Whether <paramref name="window"/> draws unlimited: its own choice, or the application's.</summary>
    internal static bool RunsUnlimited(IWindow window) =>
        window.UnlimitedRefreshRate ?? Current?.UnlimitedRefreshRate ?? false;

    /// <summary>The windows' <see cref="IWindow.RefreshRate"/> where they set none; 0 by default.</summary>
    public uint RefreshRate
    {
        get => GetValue<uint>(RefreshRateProperty);
        set => SetValue(RefreshRateProperty, value);
    }

    /// <summary>The windows' <see cref="IWindow.MinimumRefreshRate"/> where they set none; 0 by default.</summary>
    public uint MinimumRefreshRate
    {
        get => GetValue<uint>(MinimumRefreshRateProperty);
        set => SetValue(MinimumRefreshRateProperty, value);
    }

    /// <summary>The windows' <see cref="IWindow.MaximumRefreshRate"/> where they set none; null, the default, is their
    /// monitor's rate.</summary>
    public uint? MaximumRefreshRate
    {
        get => GetValue<uint?>(MaximumRefreshRateProperty);
        set => SetValue(MaximumRefreshRateProperty, value);
    }

    private readonly Rendering.Verification.FrameVerification _frameVerification = new();

    Rendering.Verification.FrameVerification Diagnostics.IApplicationDiagnostics.FrameVerification => _frameVerification;

    void Diagnostics.IApplicationDiagnostics.AttachDebugTool(Diagnostics.IDebugTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        lock (_debugToolsLock)
        {
            if (_isShuttingDown)
            {
                throw new InvalidOperationException("The application is shutting down.");
            }

            if (!_debugTools.TryAdd(tool, true))
            {
                return;
            }
        }

        try
        {
            tool.Attach(this);
        }
        catch
        {
            lock (_debugToolsLock)
            {
                _debugTools.Remove(tool);
                _debugToolsToDetach.Remove(tool);
            }

            DetachLogged(tool);
            throw;
        }

        bool detachNow;
        lock (_debugToolsLock)
        {
            detachNow = _debugToolsToDetach.Remove(tool) || _isShuttingDown;
            if (detachNow)
            {
                _debugTools.Remove(tool);
            }
            else
            {
                _debugTools[tool] = false;
            }
        }

        if (detachNow)
        {
            DetachLogged(tool);
        }
    }

    void Diagnostics.IApplicationDiagnostics.DetachDebugTool(Diagnostics.IDebugTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        lock (_debugToolsLock)
        {
            if (!_debugTools.TryGetValue(tool, out var attaching))
            {
                return;
            }

            if (attaching)
            {
                _debugToolsToDetach.Add(tool);
                return;
            }

            _debugTools.Remove(tool);
        }

        tool.Detach();
    }

    public IWindow MainWindow
    {
        get => mainWindow;
        set
        {
            if (mainWindow != null)
            {
                mainWindow.Closed -= MainWindow_Closed;
            }
            mainWindow = value;
            if (mainWindow != null)
            {
                mainWindow.Closed += MainWindow_Closed;
            }
        }
    }
    
    public IWindow ActiveWindow { get; private set; }

    public IWindow FrontWindow
    {
        get
        {
            if (ActiveWindow != null)
            {
                return ActiveWindow;
            }

            if (MainWindow is { } main && IsShownOnScreen(main))
            {
                return main;
            }

            lock (_renderGate)
            {
                return windowsCollection.LastOrDefault(IsShownOnScreen) ?? MainWindow;
            }
        }
    }

    /// <summary>The application's resources: those of its own instance, which its loop is given.</summary>
    public new IResourceManager ResourceManager { get; }

    /// <summary>The application's themes: those of its own instance, which its loop is given.</summary>
    public new IThemeManager ThemeManager { get; private set; }

    public Adamantium.Navigation.INavigationService Navigation { get; private set; }

    /// <summary>Queues a window to join on the next frame: this runs on the pump thread while the loop walks the
    /// collections it would join.</summary>
    public void AddWindow(IWindow window)
    {
        lock (applicationLocker)
        {
            addedWindows.Add(window);
        }

        if (window is not SplashWindow)
        {
            window.Hidden += OnWindowHidden;
        }

        Dispatcher.Request();   // registered on the next frame; do not wait for the idle timeout
    }

    /// <summary>Tears the window down right away, never queued: a frame late, the render thread would draw into a
    /// surface that is already gone. A window closed before its first frame is never registered.</summary>
    public void RemoveWindow(IWindow window)
    {
        window.Hidden -= OnWindowHidden;
        lock (_hiddenByApplication)
        {
            _hiddenByApplication.Remove(window);
        }

        if (window is not SplashWindow)
        {
            firstWindowAdded = true;
        }

        lock (_hiddenWindows)
        {
            _hiddenWindows.Remove(window);
        }

        lock (applicationLocker)
        {
            if (addedWindows.Remove(window))
            {
                ForgetWindow(window);
                return;
            }

            var arriving = Array.IndexOf(_arrivingWindows, window);
            if (arriving >= 0 && arriving >= _arrivingAt)
            {
                _closedOnArrival.Add(window);
                ForgetWindow(window);
                return;
            }
        }

        OnWindowRemoved(window);
    }

    /// <summary>Stops drawing into the window, or starts again. <paramref name="betweenFrames"/> runs once no frame
    /// draws into it any more.</summary>
    internal void SetWindowHidden(IWindow window, bool hidden, Action betweenFrames = null)
    {
        lock (_renderGate)
        {
            lock (_hiddenWindows)
            {
                if (hidden)
                {
                    _hiddenWindows.Add(window);
                }
                else
                {
                    _hiddenWindows.Remove(window);
                }
            }

            if (windowToSystem.TryGetValue(window, out var service))
            {
                service.Hidden = hidden;
            }

            betweenFrames?.Invoke();
        }

        if (!hidden)
        {
            // What moves in it waited for it to be seen.
            Dispatcher.Request();
        }
    }

    public void SetActiveWindow(IWindow window)
    {
        if (window is not SplashWindow)
        {
            ActiveWindow = window;
        }
    }

    public void InactivateWindow(IWindow window)
    {
        if (ActiveWindow == window) 
            ActiveWindow = null;
    }

    public IWindowSystem WindowSystem => ApplicationPlatform;

    public IReadOnlyList<IWindow> Windows => windowsCollection;
    public IWindowWorkerService GetWindowWorker(IUIContext uiContext, IWindowSystem windowSystem)
    {
        switch (Configuration.Platform)
        {
            case Platform.Windows:
                return new Win32WindowWorker(uiContext, windowSystem);
            case Platform.OSX:
                return MacOSPlatform.IsHidden
                    ? new MacOSHiddenWindowWorker(uiContext, windowSystem)
                    : new MacOSWindowWorker(uiContext, windowSystem);
            case Platform.Linux:
                return new Platforms.Wayland.WaylandWindowWorker(uiContext, windowSystem);
            case Platform.Browser when OperatingSystem.IsBrowser():
                return new BrowserWindowWorker(uiContext, (BrowserPlatform)windowSystem);
            case Platform.IOS when OperatingSystem.IsIOS():
                return new IOSWindowWorker(uiContext, (IOSPlatform)windowSystem);
            default:
                throw new NotSupportedException($"{Configuration.Platform} does not yet supported for windowing system");
        }
    }

    public static readonly AdamantiumProperty ShutDownModeProperty = AdamantiumProperty.Register(nameof(ShutDownMode),
        typeof(ShutDownMode), typeof(UIApplication), new PropertyMetadata(ShutDownMode.OnMainWindowClosed));

    public static readonly AdamantiumProperty StartupTypeProperty = AdamantiumProperty.Register(nameof(StartupType),
        typeof(Type), typeof(UIApplication), new PropertyMetadata(null));

    public static readonly AdamantiumProperty SplashTypeProperty = AdamantiumProperty.Register(nameof(SplashType),
        typeof(Type), typeof(UIApplication), new PropertyMetadata(null));

    public static readonly AdamantiumProperty StartupThemeProperty = AdamantiumProperty.Register(nameof(StartupTheme),
        typeof(Type), typeof(UIApplication), new PropertyMetadata(null));

    public static readonly AdamantiumProperty StartupThemeNameProperty = AdamantiumProperty.Register(nameof(StartupThemeName),
        typeof(string), typeof(UIApplication), new PropertyMetadata(null));

    public static readonly AdamantiumProperty StartupThemeVariantProperty = AdamantiumProperty.Register(nameof(StartupThemeVariant),
        typeof(ThemeVariant), typeof(UIApplication), new PropertyMetadata(default(ThemeVariant)));

    public static readonly AdamantiumProperty StartupLanguageProperty = AdamantiumProperty.Register(nameof(StartupLanguage),
        typeof(string), typeof(UIApplication), new PropertyMetadata(null));

    public static readonly AdamantiumProperty MaxInstancesProperty = AdamantiumProperty.Register(nameof(MaxInstances),
        typeof(int), typeof(UIApplication), new PropertyMetadata(0));

    /// <summary>When the application ends: with its main window (the default), with its last window, or only when told.</summary>
    public ShutDownMode ShutDownMode
    {
        get => GetValue<ShutDownMode>(ShutDownModeProperty);
        set => SetValue(ShutDownModeProperty, value);
    }

    /// <summary>The window the application opens first.</summary>
    public Type StartupType
    {
        get => GetValue<Type>(StartupTypeProperty);
        set => SetValue(StartupTypeProperty, value);
    }

    /// <summary>The window shown while the application starts, until its first window has drawn. The blueprint states
    /// it; a value set in code before <see cref="Run()"/> wins. Unset shows none. With one, the loop already draws while
    /// <see cref="OnStartup"/> runs, as it does while any later window is made.</summary>
    public Type SplashType
    {
        get => GetValue<Type>(SplashTypeProperty);
        set => SetValue(SplashTypeProperty, value);
    }

    /// <summary>Canceled when the splash window is closed before the application has shown a window of its own: the
    /// start is abandoned, and a long one can stop early by it.</summary>
    public CancellationToken StartupCancellation => _startupCancellation.Token;

    /// <summary>Whether the application is still starting under its splash window: until a window of its own has drawn
    /// and the splash window has closed.</summary>
    public bool IsStarting => _splash is { IsRunning: true };

    /// <summary>The theme the application opens on: Fluent, Graphite, MacOs or one of the application's own, which is added
    /// to the themes; unset, MacOs on macOS and Fluent elsewhere. The application's blueprint states it; a value set in
    /// code wins over the blueprint, and the ADAM_THEME environment variable, a theme's name, over both.</summary>
    public Type StartupTheme
    {
        get => GetValue<Type>(StartupThemeProperty);
        set => SetValue(StartupThemeProperty, value);
    }

    /// <summary>The theme the application opens on, by name - "Fluent", "Graphite", "macOS" - as the user chose it and the
    /// application remembered: wins over <see cref="StartupTheme"/>, and the ADAM_THEME environment variable over it. A
    /// name no theme has is passed over for <see cref="StartupTheme"/>, since a remembered choice can outlive its theme.
    /// </summary>
    public string StartupThemeName
    {
        get => GetValue<string>(StartupThemeNameProperty);
        set => SetValue(StartupThemeNameProperty, value);
    }

    /// <summary>The variant of the theme the application opens on: Light, Dark, System - which follows the operating
    /// system and keeps following it - or one of the theme's own; unset opens on the theme's default. A variant the theme
    /// does not have fails the start, naming the ones it has.</summary>
    public ThemeVariant StartupThemeVariant
    {
        get => GetValue<ThemeVariant>(StartupThemeVariantProperty);
        set => SetValue(StartupThemeVariantProperty, value);
    }

    /// <summary>The language the application opens in, by name ("en", "ru"); unset opens in the base language of its
    /// language files. The application's own setting: the operating system's language is not read.</summary>
    public string StartupLanguage
    {
        get => GetValue<string>(StartupLanguageProperty);
        set => SetValue(StartupLanguageProperty, value);
    }

    /// <summary>How many copies of the application the user may have running at once; 0 (the default) has no limit. A
    /// copy started past the limit hands its command line and the right to come to the front to a running one
    /// (<see cref="AnotherCopyStarted"/>) and ends in <see cref="Run()"/> before it shows anything. Copies are counted
    /// by the application's data folder (<see cref="ApplicationData.Folder"/>): a copy that ends, even by a crash, gives
    /// its place up. The blueprint states it; a value set in code before <see cref="Run()"/> wins.</summary>
    public int MaxInstances
    {
        get => GetValue<int>(MaxInstancesProperty);
        set => SetValue(MaxInstancesProperty, value);
    }

    /// <summary>The application's icons in the desktop's notification area: shown from its start, or from when they are
    /// added, until they are taken out or it ends.</summary>
    private TrackingCollection<TrayIcon> _trayIcons;
    private bool _trayIconsPlaced;

    public TrackingCollection<TrayIcon> TrayIcons
    {
        get
        {
            if (_trayIcons == null)
            {
                _trayIcons = new TrackingCollection<TrayIcon>();
                _trayIcons.CollectionChanged += OnTrayIconsChanged;
            }

            return _trayIcons;
        }
    }

    private void OnTrayIconsChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A move keeps the icon where it is.
        if (!_trayIconsPlaced || e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move)
        {
            return;
        }

        foreach (TrayIcon icon in e.OldItems ?? Array.Empty<TrayIcon>())
        {
            icon.TakeAway();
        }

        foreach (TrayIcon icon in e.NewItems ?? Array.Empty<TrayIcon>())
        {
            icon.Place();
        }
    }

    // Placed once the platform is up, which is what puts them on the desktop.
    private void PlaceTrayIcons()
    {
        _trayIconsPlaced = true;
        foreach (var icon in _trayIcons ?? [])
        {
            icon.Place();
        }
    }

    private void TakeTrayIconsAway()
    {
        _trayIconsPlaced = false;
        foreach (var icon in _trayIcons ?? [])
        {
            icon.TakeAway();
        }
    }

    /// <summary>The language the application shows. Setting it switches every string while the application runs.</summary>
    public string Language
    {
        get => Languages.Current;
        set => Languages.Current = value;
    }

    public IDependencyContainer Container { get; private set; }

    protected IGraphicsDeviceService GraphicsDeviceService { get; private set; }
    
    public IGraphicsContext GraphicsContext { get; private set; }
    
    protected IEventAggregator EventAggregator { get; private set; }
    
    public EntityWorld EntityWorld { get; private set; }

    public bool IsRunning => cancellationTokenSource != null && cancellationTokenSource.IsCancellationRequested != true;
    
    public bool IsInitialized { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsFixedTimeStep { get; set; }
    public double TimeStep => 1.0d / DesiredFPS;
    public uint DesiredFPS { get; set; }
    
    public bool DisableRendering { get; set; }

    private void MainWindow_Closed(object sender, EventArgs e)
    {
        MainWindow = null;
    }
    
    private void OnDeviceLost(object sender, EventArgs e) => Dispatcher.Request();

    private void RecreateDevicesAndServices()
    {
        Log.Logger.Debug("======Starting recreating sequence======");
        // The render thread must not draw while the devices it draws with are destroyed and remade.
        OnDevicesRecreating();
        try
        {
            RecreateUnderRenderGate();
        }
        finally
        {
            OnDevicesRecreated();
        }

        Log.Logger.Debug("======Finish recreating sequence======");
    }

    /// <summary>Called before the devices are destroyed and remade, on the loop thread: whatever else draws with them has
    /// to stop drawing until <see cref="OnDevicesRecreated"/>.</summary>
    protected virtual void OnDevicesRecreating()
    {
    }

    /// <summary>Called once the devices are remade (or remaking them failed).</summary>
    protected virtual void OnDevicesRecreated()
    {
    }

    private void RecreateUnderRenderGate()
    {
        lock (_renderGate)
        {
            EntityWorld.RemoveAllServices();
            EntityWorld.RemoveAllEntities();
            EntityWorld.ForceUpdate();
            windowToSystem.Clear();
            SnapshotWindowServices();
            windowToEntity.Clear();
            foreach (var window in Windows)
            {
                window.InvalidateRender(true);
            }
            // Pictures recorded already draw their text from the atlases, so they come first.
            _visualRenderer?.DrawPendingSnapshots();
            Graphics.Fonts.FontAtlasStore.Reset();
            GraphicsDeviceService.ChangeOrCreateMainDevice("Adamantium Main", true);
            foreach (var window in Windows)
            {
                CreateWindowService(window);
            }
            EntityWorld.ForceUpdate();
            Interlocked.Exchange(ref _framesInFlight, 0);
        }
    }

    private void CreateWindowService(IWindow window)
    {
        var windowService = new WindowRenderService(EntityWorld, window);
        lock (_renderGate)
        {
            lock (_hiddenWindows)
            {
                windowService.Hidden = _hiddenWindows.Contains(window);
            }

            EntityWorld.AddService(windowService);
            windowToSystem.Add(window, windowService);
            SnapshotWindowServices();
        }

        var entity = new Entity();
        entity.AddComponent(window);
        windowToEntity[window] = entity;
        EntityWorld.EntityManager.AddEntity(entity);
        EntityWorld.ForceUpdate();
    }
    
    private void OnWindowAdded(IWindow window)
    {
        CreateWindowService(window);

        windowsCollection.Add(window);
        lock (_windowsLock)
        {
            Volatile.Write(ref _windows, [.. _windows, window]);
        }

        window.UpdateLanguage();

        if (!firstWindowAdded && window != _splash?.Window)
        {
            firstWindowAdded = true;
        }

        if (window == MainWindow)
        {
            _splash?.KeepAbove(window);
        }
    }

    private void OnWindowRemoved(IWindow window)
    {
        if (!windowToSystem.TryGetValue(window, out var service)) return;

        // The render thread waits between frames while this window's resources go, then draws the other windows on.
        lock (_renderGate)
        {
            service.UnloadContent();
            windowToSystem.Remove(window);
            SnapshotWindowServices();
            lock (_minimizedWindows)
            {
                _minimizedWindows.Remove(window);
            }
            windowsCollection.Remove(window);
            lock (_windowsLock)
            {
                Volatile.Write(ref _windows, [.. _windows.Where(each => each != window)]);
            }
            EntityWorld.RemoveService(service);
            if (windowToEntity.Remove(window, out var entity))
            {
                EntityWorld.EntityManager.RemoveEntity(entity);
            }
        }
        EntityWorld.ForceUpdate();
        ForgetWindow(window);
    }

    private void ForgetWindow(IWindow window)
    {
        if (window == ActiveWindow)
        {
            ActiveWindow = null;
        }

        if (window == MainWindow)
        {
            MainWindow = null;
        }
    }

    private void Initialize()
    {
        if (IsInitialized) return;

        cancellationTokenSource = new CancellationTokenSource();
        if (!_runsOnPage)
        {
            _ = Task.Run(() => Theme.SystemDefaultFontFamily);
            _ = Task.Run(() => Theme.SystemMonospaceFontFamily);
            _ = Task.Run(Core.TypeParsers.SelectorParser.IndexLoadedAssemblies);
            _ = Task.Run(() => System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(FX.UIBasicEffect).TypeHandle));
        }

        // This thread pumps the window system and runs the frames: work handed to its dispatcher wakes the pump, and
        // what follows an await on it comes back to it.
        TakeDispatcher(new UIDispatcher(ApplicationPlatform.Wake));
        SynchronizationContext.SetSynchronizationContext(UIContext.SynchronizationContext);
        // From the attribute, before the device and the splash window are made: the blueprint is made after them.
        TakeFromBlueprint(EnableGraphicsDebugProperty, BlueprintAttribute is { EnableGraphicsDebug: true } ? true : null);
        TakeFromBlueprint(PresentPolicyProperty, BlueprintAttribute is { PresentPolicy: not Graphics.Core.Presentation.PresentPolicy.Inherit } early
            ? early.PresentPolicy
            : null);
        GraphicsDeviceService.IsInDebugMode = EnableGraphicsDebug;
        var devices = CreateDevicesAsync();

        if (StartWithSplash())
        {
            ApplicationPlatform.Wait(devices, CancellationToken.None);
            devices.GetAwaiter().GetResult();
            EntityWorld.Initialize();
            StartLoop();
            AnswerSplash();
        }

        ReadBlueprint();
        AnswerSplash();
        LoadThemes();
        LoadLanguage();
        devices.GetAwaiter().GetResult();
        SubscribeToEvents();

        if (!_loopStarted)
        {
            EntityWorld.Initialize();
        }

        AnswerSplash();
        OnInitialize();
        AnswerSplash();
        RegisterServices(Container);
        _visualRenderer = Container.Resolve<IVisualRenderer>();   // its device is created on the first snapshot
        IsInitialized = true;
        AnswerSplash();

        if (MainWindow != null)
        {
            OnWindowCreated(MainWindow);
        }
    }

    private Task CreateDevicesAsync()
    {
        // A page has one thread, which cannot wait for work of its own.
        if (_runsOnPage)
        {
            CreateDevices();
            return Task.CompletedTask;
        }

        return Task.Run(CreateDevices);
    }

    private void CreateDevices()
    {
        GraphicsDeviceService.CreateMainDevice("Adamantium Main");
        // Before any window, so a crash while creating shaders costs a child process, not the application.
        GraphicsDeviceService.ResourceLoaderDevice?.EnsureShadersCompiled();
    }

    protected virtual void OnInitialize()
    {
    }

    // The application's own dispatcher and the context of its windows on it, both in its container: the context for a
    // service that needs its themes or resources, the dispatcher for one that needs only the UI thread.
    private void TakeDispatcher(IDispatcher dispatcher)
    {
        UIContext = IUIContext.Create(dispatcher, ThemeManager, ResourceManager, new DragSession(), Container, this);
        Container.RegisterInstance<IUIContext>(UIContext);
        Container.RegisterInstance<IDispatcher>(dispatcher);
        Core.Markup.MarkupHotReload.Dispatch = dispatcher.Post;
    }

    /// <summary>Sets the application up as <see cref="Run()"/> does - its themes and its services - with no window, loop or
    /// device of its own: for a host that builds this application's views without running it (the designer).</summary>
    public void InitializeWithoutRunning()
    {
        // No pump of its own: only a loop, which the host works.
        TakeDispatcher(new UIDispatcher());
        ReadBlueprint();
        LoadThemes();
        LoadLanguage();
        OnInitialize();
        // First: the container resolves the first registration of a service, so a stand-in made here is the one used.
        RegisterDesignServices(Container);
        RegisterServices(Container);
    }

    /// <summary>Registers design-time stand-ins for services the designer must not run for real - the network, files, a
    /// database. Called only by the designer, BEFORE <see cref="RegisterServices"/>: the first registration of a service
    /// wins, so a stand-in registered here is what view-models get in the preview.</summary>
    protected virtual void RegisterDesignServices(IContainerRegistry containerRegistry)
    {
    }

    private ITheme StartupThemeInstance()
    {
        if (StartupTheme == null)
        {
            return null;
        }

        var theme = ThemeManager.Themes.FirstOrDefault(t => t.GetType() == StartupTheme);
        if (theme == null)
        {
            theme = (ITheme)Activator.CreateInstance(StartupTheme);
            ThemeManager.AddTheme(theme.Name, theme);
        }

        return theme;
    }

    private void ReadBlueprint()
    {
        var blueprintType = BlueprintAttribute?.BlueprintType;
        if (blueprintType == null)
        {
            return;
        }

        var blueprint = (IApplicationBlueprint)Activator.CreateInstance(blueprintType);
        TakeFromBlueprint(StartupTypeProperty, blueprint.StartupWindow);
        TakeFromBlueprint(StartupThemeProperty, blueprint.StartupTheme);
        TakeFromBlueprint(StartupThemeVariantProperty, blueprint.StartupThemeVariant);
        TakeFromBlueprint(StartupLanguageProperty, blueprint.StartupLanguage);
        TakeFromBlueprint(ShutDownModeProperty, blueprint.ShutDownMode);
        TakeFromBlueprint(DefaultScreenProperty, blueprint.DefaultScreen);
        // Before the platform is up: placed with the icons the code added.
        foreach (var icon in blueprint.TrayIcons ?? [])
        {
            TrayIcons.Add(icon);
        }

        if (blueprint.Resources != null)
        {
            ResourceManager.AddSource(this, blueprint.Resources, ResourceScope.Global);
            foreach (var window in Windows)
            {
                window.InvalidateStyles();
            }
        }

        foreach (var include in blueprint.StyleIncludes ?? [])
        {
            if (include.Source != null)
            {
                ThemeManager.AddStyleSet(include.Source);
            }
        }
    }

    // The build names the blueprint, and what the start reads of it early, on an attribute of the application's assembly.
    private ApplicationBlueprintAttribute BlueprintAttribute =>
        _blueprintAttribute ??= GetType().Assembly.GetCustomAttribute<ApplicationBlueprintAttribute>();

    private void TakeFromBlueprint(AdamantiumProperty property, object value)
    {
        if (value != null)
        {
            SetValue(property, value, ValuePriority.Style);
        }
    }

    private void LoadLanguage()
    {
        var language = string.IsNullOrEmpty(StartupLanguage) ? Languages.Available.FirstOrDefault() : StartupLanguage;
        Languages.Current = language;
    }

    // The names the built-in themes give themselves, known before they are made.
    internal const string FluentName = "Fluent";
    internal const string GraphiteName = "Graphite";
    internal const string MacOsName = "macOS";

    private volatile bool _themesLoaded;

    private void LoadThemes()
    {
        // One theme with light and dark variants: two themes rebuilt every template just to change the colors.
        var fluent = new Fluent();
        ThemeManager.AddTheme(fluent.Name, fluent);

        // A second theme proves the first is a theme and not the framework's own look.
        var graphite = new Themes.GraphiteTheme.Graphite();
        ThemeManager.AddTheme(graphite.Name, graphite);

        // Owns the window and the caption so far and borrows the rest from Fluent.
        var macOs = new Themes.MacOsTheme.MacOs();
        ThemeManager.AddTheme(macOs.Name, macOs);

        // ADAM_THEME wins over StartupTheme: a theme is fully exercised only when current from the first frame.
        var requested = Environment.GetEnvironmentVariable("ADAM_THEME");
        var named = string.IsNullOrEmpty(StartupThemeName) ? null : ThemeManager[StartupThemeName];
        ITheme platformTheme = Configuration.IsApple ? macOs : fluent;
        var startOn = string.IsNullOrEmpty(requested)
            ? named ?? StartupThemeInstance() ?? platformTheme
            : ThemeManager[requested];
        if (startOn == null)
        {
            throw new InvalidOperationException(
                $"No theme is named '{requested}'. The themes are: {string.Join(", ", ThemeManager.Themes.Select(t => t.Name))}.");
        }

        var variant = StartupThemeVariant;
        ThemeManager.SetTheme(startOn);
        if (!variant.IsUnspecified && !ThemeManager.SetVariant(variant))
        {
            throw new InvalidOperationException(
                $"The theme '{startOn.Name}' has no variant '{variant}'. Its variants are: {string.Join(", ", startOn.VariantsByKey.Keys)}" +
                (variant.FollowsSystem ? "; System needs a light and a dark one." : "."));
        }
        _themesLoaded = true;
    }

    private void SubscribeToEvents()
    {
        EventAggregator.GetEvent<WindowCreatedEvent>().Subscribe(OnWindowCreated);
        EventAggregator.GetEvent<WindowClosedEvent>().Subscribe(OnWindowClosed);
        EventAggregator.GetEvent<WindowActivatedEvent>().Subscribe(OnWindowActivated);
        EventAggregator.GetEvent<WindowDeactivatedEvent>().Subscribe(OnWindowDeactivated);
    }

    private void RegisterBasicServices(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterInstance<IAdamantiumApplication>(this);
        containerRegistry.RegisterInstance<IUIApplication>(this);
        containerRegistry.RegisterInstance<Diagnostics.IApplicationDiagnostics>(this);
        containerRegistry.RegisterInstance<EntityWorld>(EntityWorld);
        containerRegistry.RegisterSingleton<IThemeManager>(ThemeManager);
    }

    protected virtual void RegisterServices(IContainerRegistry containerRegistry)
    {
        // Off-screen renderer for drag ghosts and brush bakes; an app may register its own before base.
        if (!containerRegistry.IsRegistered<IVisualRenderer>())
            containerRegistry.RegisterSingleton<IVisualRenderer, VisualRenderer>();

        // Where windows' places are saved between runs; an application registers its own store to keep them elsewhere.
        if (!containerRegistry.IsRegistered<IWindowPlacementStore>())
            containerRegistry.RegisterInstance<IWindowPlacementStore>(new FileWindowPlacementStore());

        RegisterNavigationServices(containerRegistry);
    }

    // Each default is guarded, so an app that registers its own before calling base wins.
    private void RegisterNavigationServices(IContainerRegistry containerRegistry)
    {
        if (!containerRegistry.IsRegistered<IDependencyResolver>())
            containerRegistry.RegisterInstance<IDependencyResolver>(Container);
        if (!containerRegistry.IsRegistered<IDependencyContainer>())
        {
            containerRegistry.RegisterInstance<IDependencyContainer>(Container);
        }
        if (!containerRegistry.IsRegistered<IViewLocator>())
            containerRegistry.RegisterSingleton<IViewLocator, ViewLocator>();
        if (!containerRegistry.IsRegistered<IWindowShellRegistry>())
            containerRegistry.RegisterSingleton<IWindowShellRegistry, WindowShellRegistry>();
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.IRegionManager>())
            containerRegistry.RegisterSingleton<Adamantium.Navigation.IRegionManager, Adamantium.Navigation.RegionManager>();
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.IWindowNavigationBackend>())
            containerRegistry.RegisterSingleton<Adamantium.Navigation.IWindowNavigationBackend, WindowNavigationBackend>();
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.INavigationService>())
            containerRegistry.RegisterSingleton<Adamantium.Navigation.INavigationService, Adamantium.Navigation.NavigationService>();

        if (!containerRegistry.IsRegistered<RegionAdapterMappings>())
        {
            var viewLocator = Container.Resolve<IViewLocator>();
            var mappings = new RegionAdapterMappings();
            mappings.Register<ContentControl>(new ContentControlRegionAdapter(viewLocator));
            mappings.Register<Selector>(new SelectorRegionAdapter(viewLocator));
            mappings.Register<ItemsControl>(new ItemsControlRegionAdapter(viewLocator));
            // For the area itself: a PaneGroup is covered as a Selector, and an area adds the choice of place.
            mappings.Register<DockingArea>(new DockingAreaRegionAdapter(viewLocator));
            containerRegistry.RegisterInstance<RegionAdapterMappings>(mappings);
        }

        // Dialog hosts: inside the window by default, or in a window of their own.
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.IDialogHostRegistry>())
        {
            var dialogHosts = new Adamantium.Navigation.DialogHostRegistry();
            var overlayHost = new OverlayDialogHost(this, Container.Resolve<IViewLocator>());
            dialogHosts.Register(overlayHost.Kind, overlayHost);
            var windowHost = new WindowDialogHost(this, Container.Resolve<IViewLocator>(), Container.Resolve<IWindowShellRegistry>());
            dialogHosts.Register(windowHost.Kind, windowHost);
            containerRegistry.RegisterInstance<Adamantium.Navigation.IDialogHostRegistry>(dialogHosts);
        }
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.IDialogService>())
            containerRegistry.RegisterSingleton<Adamantium.Navigation.IDialogService, Adamantium.Navigation.DialogService>();

        // Printing: the print dialog through the dialog service, its view the PrintDialog control.
        if (!containerRegistry.IsRegistered<Core.Printing.IPrintService>())
        {
            containerRegistry.Register<Printing.PrintDialogViewModel, Printing.PrintDialogViewModel>();
            Container.Resolve<IViewLocator>().Register<Printing.PrintDialogViewModel, Printing.PrintDialogView>();
            containerRegistry.RegisterSingleton<Core.Printing.IPrintService, Printing.PrintService>();
        }

        // Overlays (floating in-window OverlayWindows) - a service of their own, distinct from dialogs.
        if (!containerRegistry.IsRegistered<Adamantium.Navigation.IOverlayService>())
        {
            var overlayService = new OverlayService(this, Container.Resolve<IViewLocator>(),
                Container.Resolve<Adamantium.Core.DependencyInjection.IDependencyResolver>());
            containerRegistry.RegisterInstance<Adamantium.Navigation.IOverlayService>(overlayService);
        }

        Navigation = Container.Resolve<Adamantium.Navigation.INavigationService>();
    }
    
    protected virtual void OnWindowCreated(IWindow wnd)
    {
        var t = Stopwatch.StartNew();
        OnWindowAdded(wnd);
        t.Stop();
    }

    protected virtual void OnWindowClosed(IWindow wnd)
    {
        OnWindowRemoved(wnd);
    }

    protected void OnWindowActivated(IWindow obj)
    {
        SetActiveWindow(obj);
    }
    
    protected void OnWindowDeactivated(IWindow obj)
    {
        if (ActiveWindow == obj) ActiveWindow = null;
    }

    public virtual void Run()
    {
        if (OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("A page in a browser never waits: run the application with RunAsync.");
        }

        if (IsRunning || _drivenByHost || !TakeInstanceSlot())
        {
            return;
        }

        ApplicationPlatform.Launch(RunToEnd);
    }

    private void RunToEnd()
    {
        if (!Start())
        {
            return;
        }

        StartLoop();
        RunLoop();
        // The loop's last work may need this thread, as Chromium does on Apple's platforms.
        WaitForLoop(UIThreadExitingWaitMs);

        // ...and so may the teardown ShutDown does on another thread, which the process must not end under: returned
        // from here, it exits, and the GPU's libraries go while that thread still frees the device through them.
        if (_isShuttingDown)
        {
            ApplicationPlatform.WaitAnswering(_tornDown.Task, TimeSpan.FromMilliseconds(UIThreadExitingWaitMs));
        }
    }

    /// <summary>Runs the application where it may be run in a browser too: there on the frames of the page, ending with the application; elsewhere as <see cref="Run()"/>.</summary>
    public async Task RunAsync()
    {
        if (!OperatingSystem.IsBrowser())
        {
            Run();
            return;
        }

        if (_runsOnPage || _drivenByHost)
        {
            return;
        }

        _runsOnPage = true;
        try
        {
            await Container.Resolve<IGraphicsDeviceFactory>().OpenAsync();
            RenderSignal.DrawOnPage(ApplicationPlatform.Wake);
            await ApplicationPlatform.RunFramesAsync(RunPageFrame);
        }
        finally
        {
            RenderSignal.DrawOnPage(null);
            _runsOnPage = false;
        }
    }

    private TimeSpan? RunPageFrame()
    {
        // The first frame makes the context. Between calls of the page the runtime takes it off the thread.
        if (UIContext is not { } context)
        {
            return DrawPageFrame();
        }

        TimeSpan? wait = null;
        context.RunAsTheLoop(() => wait = DrawPageFrame());
        return wait;
    }

    private TimeSpan? DrawPageFrame()
    {
        RunOnce(appTime);
        if (!IsRunning)
        {
            return null;
        }

        // Drawn here, as the render thread would. A frame due before the page's next one is halfway there is this one's.
        var now = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency / (2 * ResolveLoopRate()));
        bool drew;
        long due;
        lock (_renderGate)
        {
            drew = TryDrawDueFrames(now, out due);
        }

        _hostTickEnded = Stopwatch.GetTimestamp();
        return drew || Marks.AnyHasWork || Animations.HasActiveAnimations
            ? TimeSpan.Zero
            : TimeSpan.FromMilliseconds(IdleTime(now, due));
    }

    private static double IdleTime(long now, long due) => due == FramePacer.Never
        ? IdleWakeMs
        : Math.Clamp(Stopwatch.GetElapsedTime(now, due).TotalMilliseconds, 1, IdleWakeMs);

    private bool Start()
    {
        try
        {
            Initialize();
            StartupCancellation.ThrowIfCancellationRequested();
            OnStartupInternal();
        }
        catch (OperationCanceledException) when (StartupCancellation.IsCancellationRequested || _isShuttingDown)
        {
        }
        catch
        {
            if (_loopStarted)
            {
                ShutDown();
            }
            else
            {
                _splash?.Abandon();
            }

            throw;
        }

        _startupDone = true;
        Interlocked.MemoryBarrier();
        if (StartupCancellation.IsCancellationRequested || _isShuttingDown)
        {
            ShutDown();
            return false;
        }

        return true;
    }

    public void AcceptActivationToken(string token) => Interlocked.Exchange(ref _activationToken, token);

    public string TakeActivationToken() => Interlocked.Exchange(ref _activationToken, null);

    public Task<string> CreateActivationTokenAsync() =>
        TakeActivationToken() is { } given
            ? Task.FromResult(given)
            : (ActiveWindow as WindowBase)?.CreateActivationTokenAsync() ?? Task.FromResult<string>(null);

    private static string TakeLaunchToken()
    {
        var token = Environment.GetEnvironmentVariable(IUIApplication.ActivationTokenVariable);
        Environment.SetEnvironmentVariable(IUIApplication.ActivationTokenVariable, null);
        return string.IsNullOrEmpty(token) ? null : token;
    }

    private bool TakeInstanceSlot()
    {
        // From the attribute, not the blueprint: a copy past the limit ends before anything is made.
        if (BlueprintAttribute is { MaxInstances: not 0 } blueprint)
        {
            TakeFromBlueprint(MaxInstancesProperty, blueprint.MaxInstances);
        }

        // Each tab has a page of its own, which knows of no other.
        if (MaxInstances <= 0 || _instanceSlot != null || _runsOnPage)
        {
            return true;
        }

        var folder = Path.GetFullPath(ApplicationData.Folder);
        var name = "copies of " + (OperatingSystem.IsLinux() ? folder : folder.ToUpperInvariant());
        _instanceSlot = InstanceSlot.TryTake(name, MaxInstances);
        if (_instanceSlot != null)
        {
            _instanceSlot.Asked += OnAnotherCopyAsked;
            _instanceSlot.StartListening();
            return true;
        }

        // Run has no thread of the application's yet to wait on: the ask is only pipes.
        var handed = InstanceSlot.AskHolderAsync(name, MaxInstances, Environment.GetCommandLineArgs()[1..],
            Environment.CurrentDirectory,
            OperatingSystem.IsWindows() ? Win32WindowWorker.GiveUpForeground() : TakeActivationToken())
            .GetAwaiter().GetResult();
        Log.Logger.Information(handed
            ? "{Count} copies of the application already run; one took this one's command line, and this one ends"
            : "{Count} copies of the application already run, none answered; this one ends", MaxInstances);
        return false;
    }

    // Asked on a thread of the pool: answered on the loop thread, once it runs.
    private void OnAnotherCopyAsked(object sender, InstanceAskedEventArgs e)
    {
        var started = new AnotherCopyStartedEventArgs(e.Arguments, e.WorkingDirectory);
        Dispatcher.Post(() =>
        {
            if (e.ActivationToken != null)
            {
                AcceptActivationToken(e.ActivationToken);
            }

            AnotherCopyStarted?.Invoke(this, started);
            if (!started.Handled && MainWindow is { } window)
            {
                _ = WindowSystem.InvokeAsync(window.Activate);
            }
        });
    }

    private void StartLoop()
    {
        if (_loopStarted) return;
        _loopStarted = true;
        // The frames run on this thread, the window system's, between its pumps.
        applicationLoopThread = Thread.CurrentThread;
        Dispatcher.Claim();

        if (_runsOnPage)
        {
            RenderThreadOptions.RenderThread = applicationLoopThread;
        }
        else if (RenderThreadOptions.RenderThreadEnabled)
        {
            renderThread = new Thread(RenderThread) { IsBackground = true, Name = "AdamantiumRenderThread" };
            // Published before it starts: BeginDraw uses it to refuse recording on the render thread.
            RenderThreadOptions.RenderThread = renderThread;
            renderThread.Start();
        }
    }

    private bool StartWithSplash()
    {
        if (_drivenByHost || !SplashScreen.IsShownAtStart || SplashWindowType() is not { } type)
        {
            return false;
        }

        _splash = CreateSplash(type);
        _splash.Message = StartupSplashMessage;
        _splash.Canceled += CancelStartup;
        _splash.Start();
        return true;
    }

    private Platforms.IApplicationPlatform ApplicationPlatform => Container.Resolve<Platforms.IApplicationPlatform>();

    // Between the steps of the start, which hold the thread the frames run on: the splash window is answered and drawn.
    private void AnswerSplash()
    {
        if (_splash is { IsRunning: true } && _loopStarted)
        {
            ApplicationPlatform.PumpPending();
            RunFrame();
            StartupCancellation.ThrowIfCancellationRequested();
        }
    }

    /// <summary>What the splash window says while the application starts - the document it opens, say; null for
    /// nothing. Read once, as the start shows the window, before the services are made.</summary>
    protected virtual string StartupSplashMessage => null;

    public void ShowSplash() => StartSplash(null);

    public ISplashScreen ShowSplash(string message) => StartSplash(message);

    private SplashScreen StartSplash(string message)
    {
        if (SplashWindowType() is not { } type)
        {
            return null;
        }

        var splash = CreateSplash(type);
        splash.Message = message;
        if (MainWindow != null)
        {
            splash.KeepAbove(MainWindow);
        }

        splash.Start();
        return splash;
    }

    private SplashScreen CreateSplash(Type type) => new(this, type, StartupPlacement(), WearsMacOsTheme());

    private bool WearsMacOsTheme() => _themesLoaded
        ? ThemeManager.CurrentTheme is Themes.MacOsTheme.MacOs
        : WillOpenOnMacOs(ThemeManager, Environment.GetEnvironmentVariable("ADAM_THEME"), StartupThemeName,
            StartupTheme ?? BlueprintAttribute?.StartupTheme);

    /// <summary>Whether <see cref="LoadThemes"/> will choose the MacOs theme, or one made from it: told before the built-in
    /// themes are made, when <paramref name="themes"/> holds only what the application itself added.</summary>
    internal static bool WillOpenOnMacOs(IThemeManager themes, string requested, string named, Type startup)
    {
        if (!string.IsNullOrEmpty(requested))
        {
            return themes[requested] is { } asked ? asked is Themes.MacOsTheme.MacOs : requested == MacOsName;
        }

        if (!string.IsNullOrEmpty(named))
        {
            if (themes[named] is { } chosen)
            {
                return chosen is Themes.MacOsTheme.MacOs;
            }

            if (named is FluentName or GraphiteName or MacOsName)
            {
                return named == MacOsName;
            }
        }

        return startup == null ? Configuration.IsApple : typeof(Themes.MacOsTheme.MacOs).IsAssignableFrom(startup);
    }

    private WindowPlacement StartupPlacement()
    {
        if (MainWindow is WindowBase { IsDisplayed: true } shown)
        {
            return shown.LivePlacement();
        }

        var startup = StartupType ?? BlueprintAttribute?.StartupWindow;
        var placementName = MainWindow is WindowBase main ? main.PlacementName() : startup?.FullName;
        return GetPlacementStore().Load(placementName ?? GetFirstWindowPlacementKey());
    }

    private Type SplashWindowType()
    {
        var type = SplashType ?? BlueprintAttribute?.SplashWindow;
        return SplashScreen.IsSupported ? type : null;
    }

    /// <summary>The system asks the application to quit: one still starting gives its start up, one that runs closes its
    /// windows, any of which may refuse.</summary>
    internal void OnQuitRequested()
    {
        if (!_startupDone)
        {
            _startupCancellation.Cancel();
            return;
        }

        // The main window last: closing it may end the application before the others were asked.
        var main = MainWindow;
        foreach (var window in Windows.Where(window => window != main && window.Owner == null).ToArray())
        {
            window.Close();
        }

        main?.Close();
    }

    private void CancelStartup()
    {
        _startupCancellation.Cancel();
        if (_startupDone)
        {
            ShutDown();
        }
    }

    /// <summary>Keeps the splash window up past the first window drawn - while the start goes on with work of its own
    /// after it - until what is returned is disposed. Without a hold the splash window goes once the first window of
    /// the application is on screen with its content, however the start opened it.</summary>
    public IDisposable HoldSplash()
    {
        Interlocked.Increment(ref _splashHolds);
        return new SplashHold(this);
    }

    private sealed class SplashHold(UIApplication application) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                Interlocked.Decrement(ref application._splashHolds);
                application.Dispatcher?.Request();
            }
        }
    }

    private void HandOverFromSplash()
    {
        if (_splash is not { IsHandedOver: false } || Volatile.Read(ref _splashHolds) > 0) return;

        var any = false;
        var allHidden = true;
        foreach (var window in Windows)
        {
            if (window == _splash.Window)
            {
                continue;
            }

            if (window.IsDisplayed && window.Renderer is { HasPresentedContent: true })
            {
                RememberFirstWindow(window);
                _splash.HandOver();
                return;
            }

            if (window.State == WindowState.Minimized)
            {
                _splash.HandOver();
                return;
            }

            any = true;
            allHidden &= IsHiddenByApplication(window);
        }

        if (any && allHidden)
        {
            _splash.HandOver();
        }
    }

    public void Run(IWindow window)
    {
        if (IsRunning) return;
        
        MainWindow = window ?? throw new ArgumentNullException($"{nameof(window)}");

        Run();
    }

    public void Run(object context)
    {
        if (context is IWindow wnd)
        {
            Run(wnd);
        }
        else
        {
            throw new ArgumentException($"{nameof(context)} should be of type IWindow, but currently it is of type {context.GetType()}");
        }
    }

    /// <summary>Runs one frame of the loop <see cref="Run()"/> runs, by the application's own clock, on the tick of a host whose loop drives it from one thread: the first call starts it, without a splash window; the call that sees it stopped ends the loop.</summary>
    public void RunOnce(AppTime time)
    {
        if (!_drivenByHost)
        {
            if (cancellationTokenSource != null)
            {
                return;
            }

            _drivenByHost = true;
            bool started;
            try
            {
                started = TakeInstanceSlot() && Start();
            }
            catch
            {
                cancellationTokenSource?.Cancel();
                _loopEnded.TrySetResult();
                throw;
            }

            if (!started)
            {
                _loopEnded.TrySetResult();
                return;
            }

            StartLoop();
            BeginLoop(ApplicationPlatform);
            _hostTickEnded = Stopwatch.GetTimestamp();
        }

        if (_loopEnded.Task.IsCompleted)
        {
            return;
        }

        if (Thread.CurrentThread != applicationLoopThread)
        {
            throw new InvalidOperationException("RunOnce is called on the thread that started the application.");
        }

        var platform = ApplicationPlatform;
        try
        {
            _lastWaitSeconds = Stopwatch.GetElapsedTime(_hostTickEnded).TotalSeconds;
            if (IsRunning)
            {
                platform.PumpPending();
            }

            if (IsRunning)
            {
                Dispatcher.RunBetweenFrames();
            }

            if (IsRunning)
            {
                ApplyLoopRate();
                RunFrame();
            }

            _hostTickEnded = Stopwatch.GetTimestamp();
        }
        catch
        {
            cancellationTokenSource.Cancel();
            EndLoop(platform);
            throw;
        }

        if (!IsRunning)
        {
            EndLoop(platform);
            if (_isShuttingDown)
            {
                platform.WaitAnswering(_tornDown.Task, TimeSpan.FromMilliseconds(UIThreadExitingWaitMs));
            }
        }
    }

    private void OnStartupInternal()
    {
        PlaceTrayIcons();
        Started?.Invoke(this, EventArgs.Empty);
        OnStartup();
    }

    protected virtual void OnStartup()
    {
        if (MainWindow == null && StartupType != null && typeof(IWindow).IsAssignableFrom(StartupType))
        {
            var window = (IWindow)Activator.CreateInstance(StartupType);
            if (window == null) 
                return;
            
            MainWindow = window;
            MainWindow.AttachContextAndInitialize(UIContext);
            ShowMainWindow(window);
        }
    }

    private async void ShowMainWindow(IWindow window)
    {
        await Navigation.ArriveInWindowAsync(window.DataContext);
        window.Show();
    }

    // The application's loop on this thread: the window system pumped while it waits for the next frame, then the frame.
    private void RunLoop()
    {
        var platform = ApplicationPlatform;
        BeginLoop(platform);
        using var wake = cancellationTokenSource.Token.Register(platform.Wake);
        try
        {
            while (!cancellationTokenSource.IsCancellationRequested)
            {
                WaitForWork();
                RunFrame();
            }
        }
        finally
        {
            EndLoop(platform);
        }
    }

    private void BeginLoop(Platforms.IApplicationPlatform platform)
    {
        platform.BeginRunning();
        platform.ModalLoopTick += OnModalLoopTick;
    }

    private void EndLoop(Platforms.IApplicationPlatform platform)
    {
        if (_loopEnded.Task.IsCompleted)
        {
            return;
        }

        platform.ModalLoopTick -= OnModalLoopTick;
        platform.EndRunning();
        try
        {
            RaiseUIThreadExiting();
        }
        finally
        {
            _loopEnded.TrySetResult();
        }
    }

    // A loop of the window system's own holds the thread - a window moved or sized, a drag, a dialog asked for within a
    // frame: the frames go on from its ticks, the frame that opened it held where it asked.
    private void OnModalLoopTick()
    {
        // The application going: its resources go with it, frames are no longer drawn.
        if (cancellationTokenSource.IsCancellationRequested)
        {
            return;
        }

        Dispatcher.RunBetweenFrames();
        RunFrame();
        _loopFrameDue = Stopwatch.GetTimestamp();
    }

    // One frame: the windows that joined, posted work, layout and recording when owed.
    private void RunFrame()
    {
        try
        {
            // Windows join here, on the loop thread, before anything walks them.
            ProcessPendingWindows();

            var frameTime = preciseTimer.GetElapsedTime();
            if (IsFixedTimeStep)
            {
                accumulatedFrameTime += frameTime;
                _accumulatedWaitSeconds += _lastWaitSeconds;

                if (accumulatedFrameTime >= TimeStep)
                {
                    Update(appTime);
                    _requestsAtRecord = Dispatcher.Requests;
                    _loadsAtRecord = BitmapImage.LoadsFinished;
                    RecordIfOwed(appTime);
                    UpdateAppTime(accumulatedFrameTime);
                    _waitedSeconds = _accumulatedWaitSeconds;
                    accumulatedFrameTime = 0;
                    _accumulatedWaitSeconds = 0;
                }
            }
            else
            {
                Update(appTime);
                _requestsAtRecord = Dispatcher.Requests;
                _loadsAtRecord = BitmapImage.LoadsFinished;
                RecordIfOwed(appTime);
                UpdateAppTime(frameTime);
                _waitedSeconds = _lastWaitSeconds;
            }

            OnCycleFinishedInternal();
            _loopFailing = false;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            // Logged once until a frame goes through again: a fault that comes back every frame would fill the log.
            if (!_loopFailing)
            {
                _loopFailing = true;
                Serilog.Log.Logger.Error(ex, "The application loop's frame threw");
            }

            UnhandledException?.Invoke(this, new UnhandledExceptionEventArgs(ex));
        }
    }

    // Waits up to timeoutMs for the loop to end, unless on the loop itself; where the platform needs it (macOS's main
    // thread), what is asked of this thread is done meanwhile.
    private void WaitForLoop(int timeoutMs)
    {
        if (applicationLoopThread is not { IsAlive: true } loop || loop == Thread.CurrentThread)
        {
            return;
        }

        ApplicationPlatform.WaitAnswering(_loopEnded.Task, TimeSpan.FromMilliseconds(timeoutMs));
    }

    private void RecordIfOwed(AppTime time)
    {
        var requests = Dispatcher.FrameRequests;
        if (!FrameOwed(requests))
        {
            return;
        }

        RecordRenderFrame();
        DispatchRenderFrame(time);
        if (_recordedThisFrame)
        {
            _frameRequestsRecorded = requests;
        }
    }

    private bool DrawsApart => _runsOnPage || RenderThreadOptions.RenderThreadEnabled && renderThread != null;

    private bool IsAnyWindowDrawn()
    {
        foreach (var service in Volatile.Read(ref _windowServices))
        {
            if (!service.Hidden && service.Window.State != WindowState.Minimized)
            {
                return true;
            }
        }

        return false;
    }

    private bool FrameOwed(long requests)
    {
        if (!DrawsApart)
        {
            return true;
        }

        if (Marks.AnyHasWork || Animations.IsSettling || Compositor.NeedsRecord
            || requests != _frameRequestsRecorded)
        {
            return true;
        }

        lock (_minimizedWindows)
        {
            foreach (var service in Volatile.Read(ref _windowServices))
            {
                if (!service.Hidden && service.Window.State != WindowState.Minimized
                    && _minimizedWindows.Contains(service.Window))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void SnapshotWindowServices()
    {
        var services = new WindowRenderService[windowToSystem.Count];
        windowToSystem.Values.CopyTo(services, 0);
        Volatile.Write(ref _windowServices, services);
    }

    /// <summary>A window's swapchain lags the size of its surface, so the window is being resized right now. Set by the
    /// render thread's every pass over the windows.</summary>
    internal static bool SwapchainTrailing { get; set; }

    // Up to the next update's time - none when unlimited, or while a swapchain trails its window - and, at a rate that
    // follows the screens, on while nothing changes; the messages are pumped all the same.
    private void WaitForWork()
    {
        var rate = ApplyLoopRate();
        var waitStart = Stopwatch.GetTimestamp();

        var period = (long)Math.Round(Stopwatch.Frequency / rate);
        var due = _loopFrameDue + period;
        PumpUntil(UnlimitedUpdateRate || SwapchainTrailing ? Stopwatch.GetTimestamp() : due, untilAsked: false);

        if (!UnlimitedUpdateRate && UpdateRate == 0 && !Marks.AnyHasWork && !IsAnimated())
        {
            PumpUntil(Stopwatch.GetTimestamp() + IdleWakeMs * Stopwatch.Frequency / 1000, untilAsked: true);
        }

        var start = Stopwatch.GetTimestamp();
        _loopFrameDue = Math.Abs(start - due) < period ? due : start;
        _lastWaitSeconds = Stopwatch.GetElapsedTime(waitStart, start).TotalSeconds;
    }

    // With no window in sight, only by what ends by itself: a player shows nobody where in the track it is.
    private bool IsAnimated() => Animations.IsSettling || Animations.HasActiveAnimations && IsAnyWindowDrawn();

    private double ApplyLoopRate()
    {
        var rate = ResolveLoopRate();
        // Unlimited, no pace: diagnostics are told none, and a modal loop ticks as often as the system's timer goes.
        _loopRate = UnlimitedUpdateRate ? 0 : rate;
        ApplicationPlatform.ModalLoopTickPeriod = UnlimitedUpdateRate ? TimeSpan.FromMilliseconds(1) : TimeSpan.FromSeconds(1 / rate);
        return rate;
    }

    // Pumps the window system until the timestamp due, running the work posted between frames as it comes;
    // untilAsked, only until work is posted or a frame is asked for.
    private void PumpUntil(long due, bool untilAsked)
    {
        var platform = ApplicationPlatform;
        var frames = Dispatcher.FrameRequests;
        while (!cancellationTokenSource.IsCancellationRequested)
        {
            platform.PumpPending();
            Dispatcher.RunBetweenFrames();
            if (untilAsked && (Dispatcher.FrameRequests != frames || Dispatcher.HasPostedWork))
            {
                return;
            }

            var left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), due);
            if (left.TotalMilliseconds < 1.0)
            {
                return;
            }

            platform.WaitForMessages(left);
        }
    }

    // Exactly the UpdateRate asked for; at 0, the fastest shown window's pace, no slower than 60, so input is not held up.
    private double ResolveLoopRate()
    {
        var fastest = 0.0;
        foreach (var service in Volatile.Read(ref _windowServices))
        {
            var rate = service.ResolveRefreshRates(this);
            if (service.Window.State == WindowState.Minimized || service.Hidden)
            {
                continue;
            }

            fastest = Math.Max(fastest, rate);
        }

        return UpdateRate > 0 ? UpdateRate : Math.Max(fastest, LowestLoopRate);
    }

    // The render marks of the application's instance: its windows' and stages' scopes.
    private RenderMarks Marks => UIContext.RenderMarks;

    // The application's instance's animations, and the animations of it the render thread plays.
    private AnimationManager Animations => UIContext.Animations;

    private Compositor Compositor => UIContext.Compositor;

    private void OnCycleFinishedInternal()
    {
        Compositor.StartPending();
        Compositor.EndFrame();
        Marks.EndFrame();

        // Snapshots are recorded here, on the loop thread, once the frame has settled; they are drawn on the render thread.
        _visualRenderer?.RecordPendingSnapshots();

        HandOverFromSplash();
        CheckExitConditions();
        if (GraphicsDeviceService.DeviceUpdateNeeded)
        {
            RecreateDevicesAndServices();
        }
        CycleFinished?.Invoke(this, EventArgs.Empty);
        NoteIdle();
    }

    private string _idleBlocker;

    string Diagnostics.IApplicationDiagnostics.IdleBlocker => _idleBlocker;

    Task Diagnostics.IApplicationDiagnostics.WaitForIdleAsync()
    {
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_idleWaiters)
        {
            _idleWaiters.Add(idle);
            _idleFrame = -1;
        }

        Dispatcher.Request();
        return idle.Task;
    }

    private void NoteIdle()
    {
        lock (_idleWaiters)
        {
            if (_idleWaiters.Count == 0)
            {
                return;
            }

            _idleBlocker = FindIdleBlocker();
            if (_idleBlocker != null)
            {
                _idleFrame = -1;
                return;
            }

            if (_idleFrame < 0)
            {
                _idleFrame = Volatile.Read(ref _publishedFrame);
            }

            _idleBlocker = _drawFailing
                ? "frames that fail to draw - see the error journal"
                : "the frame on its way to the screen";
        }

        ReleaseIdleWaiters();
    }

    private string FindIdleBlocker()
    {
        if (IsStarting)
        {
            return "the start, until a window of the application's own has drawn and the splash window has closed";
        }

        if (Dispatcher.HasPostedWork)
        {
            return "work posted to the loop";
        }

        if (ApplicationPlatform.HasPendingWork)
        {
            return "work invoked on the dispatcher - a window closing, say";
        }

        if (Dispatcher.Requests != _requestsAtRecord)
        {
            return "a request that came after the frame was recorded";
        }

        if (Marks.AnyHasWork)
        {
            return _unrecordedBecause ?? "a change not recorded yet";
        }

        if (BitmapImage.LoadsInFlight > 0)
        {
            return $"pictures still loading ({BitmapImage.LoadsInFlight})";
        }

        if (BitmapImage.LoadsFinished != _loadsAtRecord)
        {
            return "a picture that arrived after the frame was recorded";
        }

        foreach (var window in Windows)
        {
            var layout = LayoutManager.GetOrCreate(window);
            if (!layout.IsSettled)
            {
                var queued = layout.QueuedCounts();
                return $"layout still to do (style {queued.Style}, language {queued.Language}, measure {queued.Measure}, " +
                       $"arrange {queued.Arrange}, next pass {queued.NextPass})";
            }
        }

        if (!UIContext.Bindings.IsEmpty)
        {
            return "bindings still to push";
        }

        if (Animations.IsSettling)
        {
            return "a running animation";
        }

        if (Graphics.Fonts.FontAtlasStore.HasPendingGlyphs && IsAnyWindowDrawn())
        {
            return "glyphs still being made";
        }

        return null;
    }

    private void ReleaseIdleWaiters()
    {
        TaskCompletionSource[] released;
        lock (_idleWaiters)
        {
            if (_idleFrame < 0 || Volatile.Read(ref _presentedFrame) < _idleFrame)
            {
                return;
            }

            released = [.. _idleWaiters];
            _idleWaiters.Clear();
            _idleFrame = -1;
            _idleBlocker = null;
        }

        foreach (var waiter in released)
        {
            waiter.TrySetResult();
        }
    }

    // Records every window's render packet after the whole update and before any draw. The dirty set is cleared once,
    // after all windows, so the second window still sees all of it.
    private void RecordRenderFrame()
    {
        // An animation started in this frame's layout captured where its element stood before it was arranged.
        Compositor.RefreshBases();
        _recordedThisFrame = false;
        if (RenderThreadOptions.SingleThreaded || DisableRendering)
        {
            return;
        }

        var threaded = DrawsApart;

        _unrecordedBecause = null;

        // The render is MaxFramesInFlight frames behind: skip the record, not the update. The marks stay for the next one.
        if (threaded && Volatile.Read(ref _framesInFlight) >= MaxFramesInFlight)
        {
            _unrecordedBecause = "the render thread is frames behind";
            Volatile.Write(ref _recordSkipped, true);
            return;
        }

        // Cleared only if every window recorded: one without a renderer yet records nothing, and its marks must stay.
        // A snapshot, since recording may open windows; not under _renderGate, which would lock the loop to the render thread.
        var recordedAll = true;
        var services = Volatile.Read(ref _windowServices);

        foreach (var service in services)
        {
            bool restored;
            lock (_minimizedWindows)
            {
                if (service.Window.State == WindowState.Minimized || service.Hidden)
                {
                    _minimizedWindows.Add(service.Window);
                    continue;
                }

                restored = _minimizedWindows.Remove(service.Window);
            }

            if (restored)
            {
                service.Window.InvalidateRender(true);
            }

            if (!service.RecordFrame())
            {
                recordedAll = false;
                _unrecordedBecause = $"\"{service.Window.Title}\" could not record its frame";
            }
        }

        _recordedThisFrame = recordedAll;

        // Cleared here, on the loop thread: the render thread must never touch the render marks.
        if (threaded && recordedAll) Marks.Clear();
    }

    // Returns whether the frame drew. Never clears the render marks: this may run on the render thread.
    private bool ExecuteDrawSequence(AppTime appTime)
    {
        if (DisableRendering) return false;

        var drew = BeginScene();
        if (drew)
        {
            var windowsDrew = false;
            try
            {
                windowsDrew = Draw(appTime);
                OnBeforeEndScene();
            }
            finally
            {
                EndScene();

                if (windowsDrew)
                {
                    RuntimeStats.PresentedFrames++;
                }
            }
        }

        // Snapshots draw on whichever thread owns the device this frame, so it is never touched by two at once.
        _visualRenderer?.DrawPendingSnapshots();

        return drew;
    }

    // Draws inline, or, with a render thread, only publishes the recorded frame and returns without waiting.
    private void DispatchRenderFrame(AppTime appTime)
    {
        var threaded = DrawsApart;

        // Inline: cleared once, after every window has drawn, not per window.
        if (!threaded)
        {
            if (WaitsToRetryDrawing(Stopwatch.GetTimestamp()))
            {
                Dispatcher.Request();
                return;
            }

            bool drewInline;
            try
            {
                drewInline = ExecuteDrawSequence(appTime);
            }
            catch (Exception exception)
            {
                ReportFailedFrame(exception);
                return;
            }

            DrawingRecovered();
            if (drewInline)
            {
                Marks.Clear();
                Compositor.FrameRecorded();
            }

            return;
        }

        // Threaded: the loop never draws. The device belongs to the render thread, and each packet carries its own projection.
        if (!_recordedThisFrame) return;
        Compositor.FrameRecorded();
        _renderAppTime = appTime;
        Interlocked.Increment(ref _publishedFrame);
        Interlocked.Increment(ref _framesInFlight);
        RenderSignal.Wake(Dispatcher);
    }

    private void CountWindowFrame()
    {
        _countedFrames++;
        var elapsed = Stopwatch.GetElapsedTime(_countingSince).TotalSeconds;
        if (elapsed < 1) return;

        RuntimeStats.WindowFps = _countedFrames / elapsed;
        _countedFrames = 0;
        _countingSince = Stopwatch.GetTimestamp();
    }

    private void RenderThread()
    {
        RenderSignal.Attach();
        try
        {
            RunRenderThread();
        }
        finally
        {
            RenderSignal.Detach();
        }
    }

    private void RunRenderThread()
    {
        while (!cancellationTokenSource.IsCancellationRequested)
        {
            long now;
            long due;

            lock (_renderGate)
            {
                if (cancellationTokenSource.IsCancellationRequested)
                {
                    break;
                }

                now = Stopwatch.GetTimestamp();
                if (TryDrawDueFrames(now, out due))
                {
                    continue;
                }
            }

            RenderSignal.Wait(TimeSpan.FromMilliseconds(IdleTime(now, due)), cancellationTokenSource.Token);
        }
    }

    private bool TryDrawDueFrames(long now, out long due)
    {
        if (WaitsToRetryDrawing(now))
        {
            // What frames gave back is freed meanwhile: the GPU short of memory gets ours back first.
            GraphicsDeviceService?.MainGraphicsDevice?.ReleaseRetired();
            due = _drawRetryAt;
            return false;
        }

        try
        {
            var published = Volatile.Read(ref _publishedFrame);
            due = ClaimFrames(now, out var claims);
            var unshown = published != Volatile.Read(ref _presentedFrame) && !claims.LeftWaiting
                          && (!_withheldSinceShown || !claims.AnyDrawable);
            if (due <= now || unshown || _visualRenderer?.HasPendingDraws == true)
            {
                DrawClaimedFrames(published, claims);
                return true;
            }

            // Nothing to draw: what was retired before the scene went still is freed now, not when it moves again.
            GraphicsDeviceService?.MainGraphicsDevice?.ReleaseRetired();
        }
        catch (Exception ex)
        {
            ReportFailedFrame(ex);
            due = _drawRetryAt;
        }

        return false;
    }

    private long ClaimFrames(long now, out Claims claims)
    {
        var next = FramePacer.Never;
        bool drawn = false, drawable = false, waiting = false, trailing = false;
        foreach (var service in windowToSystem.Values)
        {
            next = Math.Min(next, service.ClaimFrame(now));
            drawn |= service.DrawsThisFrame;
            drawable |= service.CanDraw;
            waiting |= service.CanDraw && service.HasRecordedChange && !service.DrawsThisFrame;
            trailing |= service.IsTrailing;
        }

        SwapchainTrailing = trailing;
        claims = new Claims(drawn, drawable, waiting);
        return next;
    }

    private void DrawClaimedFrames(long drawing, Claims claims)
    {
        Interlocked.Exchange(ref _framesInFlight, 0);
        if (Volatile.Read(ref _recordSkipped))
        {
            Volatile.Write(ref _recordSkipped, false);
            Dispatcher.Request();
        }

        var withheld = Rendering.RenderCache.WithheldFrames;
        ExecuteDrawSequence(_renderAppTime);
        if (claims.AnyDrawn)
        {
            CountWindowFrame();
        }

        var heldBack = Rendering.RenderCache.WithheldFrames != withheld || DrewIncomplete();
        if (heldBack)
        {
            _withheldSinceShown = true;
        }
        else if (claims.AnyDrawn)
        {
            _withheldSinceShown = false;
        }

        if (!heldBack && !claims.LeftWaiting && (!_withheldSinceShown || !claims.AnyDrawable))
        {
            Volatile.Write(ref _presentedFrame, drawing);
        }

        DrawingRecovered();
        ReleaseIdleWaiters();
    }

    private bool DrewIncomplete()
    {
        foreach (var service in windowToSystem.Values)
        {
            if (service.DrawsThisFrame && service.GraphicsDevice.IsFrameIncomplete)
            {
                return true;
            }
        }

        return false;
    }

    // A frame drew: frames that were failing are said to draw again, and the next failure waits the shortest time.
    private void DrawingRecovered()
    {
        if (_drawFailing)
        {
            Serilog.Log.Logger.Information("Frames draw again");
        }

        _drawFailing = false;
        _drawRetryMs = 0;
    }

    // Whether frames are failing and the next try is not due yet.
    private bool WaitsToRetryDrawing(long now) => _drawFailing && now < _drawRetryAt;

    // Said once while frames keep failing, then tried again later and later, not every frame.
    private void ReportFailedFrame(Exception exception)
    {
        _drawRetryMs = Math.Clamp(_drawRetryMs * 2, ShortestDrawRetryMs, LongestDrawRetryMs);
        _drawRetryAt = Stopwatch.GetTimestamp() + _drawRetryMs * Stopwatch.Frequency / 1000;
        if (_drawFailing)
        {
            return;
        }

        _drawFailing = true;
        Console.WriteLine(exception);
        Serilog.Log.Logger.Error(exception, exception is OutOfDeviceMemoryException
            ? "A frame failed to draw: the GPU is out of memory, held by another application perhaps; tried again later"
            : "A frame failed to draw; frames are not reaching the screen");
        UnhandledException?.Invoke(this, new UnhandledExceptionEventArgs(exception));
    }

    // Block the calling thread until an item arrives (or shutdown cancels the token, which throws OperationCanceledException).
    private T BlockingRead<T>(ChannelReader<T> reader)
    {
        var pending = reader.ReadAsync(cancellationTokenSource.Token);
        return pending.IsCompletedSuccessfully ? pending.Result : pending.AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Updates the time for each frame
    /// </summary>
    /// <param name="elapsed">elapsed time from the last frame</param>
    protected void UpdateAppTime(double elapsed)
    {
        TimeSpan frameTimeSpan = TimeSpan.FromSeconds(appTime.FrameTime);
        if (!IsPaused)
        {
            totalTime += frameTimeSpan;
        }
        if (appTime.FramesCount > 0 && appTime.FramesCount - 1 < UInt64.MaxValue)
        {
            appTime.FramesCount++;
        }
        else
        {
            appTime.FramesCount = 1;
        }

        appTime.FrameTime = elapsed;
        appTime.TotalTime = totalTime;
        CalculateFps(ref appTime);
    }

    /// <summary>
    /// Calculates FPS count
    /// </summary>
    private void CalculateFps(ref AppTime appTime)
    {
        fpsCounter++;
        fpsTime += appTime.FrameTime;
        if (fpsTime >= 1.0d)
        {
            appTime.Fps = (fpsCounter) / (Single)fpsTime;
            fpsCounter = 0;
            fpsTime = 0;
        }
    }

    // Emptied into a local under the lock: registering runs application code, which may open another window.
    private void ProcessPendingWindows()
    {
        IWindow[] arrived;
        lock (applicationLocker)
        {
            if (addedWindows.Count == 0) return;

            arrived = addedWindows.ToArray();
            addedWindows.Clear();
            _arrivingWindows = arrived;
        }

        try
        {
            for (var i = 0; i < arrived.Length; i++)
            {
                var window = arrived[i];
                lock (applicationLocker)
                {
                    _arrivingAt = i;
                    if (_closedOnArrival.Remove(window)) continue;
                }

                OnWindowAdded(window);
                bool closed;
                lock (applicationLocker)
                {
                    closed = _closedOnArrival.Remove(window);
                }

                if (closed) OnWindowRemoved(window);
            }
        }
        finally
        {
            lock (applicationLocker)
            {
                _arrivingWindows = [];
                _arrivingAt = 0;
                _closedOnArrival.Clear();
            }
        }
    }

    protected void CheckExitConditions()
    {
        // Not before the first window, or the application closes before it opens.
        if (ShutDownMode != ShutDownMode.OnExplicitShutDown && !firstWindowAdded) return;

        switch (ShutDownMode)
        {
            case ShutDownMode.OnMainWindowClosed when MainWindow == null:
            case ShutDownMode.OnLastWindowClosed when AreOnlySplashesLeft():
                ShutDown();
                break;
        }
    }

    protected virtual bool BeginScene()
    {
        return GraphicsDeviceService.IsReady;
    }

    protected void Update(AppTime frameTime)
    {
        // Input first, before anything touches the visual tree.
        Dispatcher.Drain();
        // A stall moves animations by a sliver only; otherwise they burn their duration unseen and appear to jump.
        var animationStep = frameTime.FrameTime < StallFrameSeconds ? frameTime.FrameTime : StallAnimationStep;
        Animations.Tick(animationStep);

        SyncProcessors();
        EntityWorld.ServiceManager.Update(frameTime);

        // Teardowns are paid here, a bounded number per frame and never on a stall, not in the frame that caused them.
        // A long frame spent WAITING is no stall: an idle window wakes a few times a second, and taking those wakes for
        // stalls left whatever it had let go - a removed panel and all it showed - unreleased until something moved.
        if (frameTime.FrameTime - _waitedSeconds < StallFrameSeconds) UIContext.Discards.Drain(DiscardReleasesPerFrame);
    }

    private void SyncProcessors()
    {
        if (!EntityWorld.ServiceManager.HasProcessorsToSync)
        {
            return;
        }

        // The render thread waits between its frames meanwhile: a processor goes while nothing draws it.
        lock (_renderGate)
        {
            EntityWorld.ServiceManager.SyncProcessors();
        }
    }

    /// <summary>Draws every window due a frame; true when one did.</summary>
    protected bool Draw(AppTime frameTime)
    {
        return EntityWorld.ServiceManager.Draw(frameTime);
    }

    protected virtual void OnBeforeEndScene()
    {
        
    }

    protected void EndScene()
    {
        GraphicsDeviceService.RaiseFrameFinished();
        EntityWorld.ServiceManager.Present();
    }

    public void ShutDown()
    {
        // May come from any thread, even twice.
        if (_isShuttingDown) return;
        _isShuttingDown = true;
        try
        {
            TearDown();
        }
        finally
        {
            _tornDown.TrySetResult();
        }
    }

    private void TearDown()
    {
        DetachDebugTools();

        // Cancel so no frame starts, then take the gate to wait out the one in flight; the render thread then exits by itself.
        cancellationTokenSource.Cancel();
        if (applicationLoopThread is { IsAlive: true } loop && loop != Thread.CurrentThread
            && Thread.CurrentThread != renderThread && !Monitor.IsEntered(_renderGate))
        {
            WaitForLoop(LoopExitWaitMs);
        }
        else if (Thread.CurrentThread == applicationLoopThread)
        {
            RaiseUIThreadExiting();
        }

        lock (_renderGate)
        {
            OnShuttingDown();
            // Under the gate: its handlers unload the services, which a frame or a closing window's teardown may be using.
            ShuttingDown?.Invoke(this, EventArgs.Empty);
            ContentUnloading?.Invoke(this, EventArgs.Empty);
            // Windows may still be open under OnExplicitShutDown; their services go before the device.
            foreach (var service in _windowServices)
            {
                service.UnloadContent();
            }
            windowToSystem.Clear();
            SnapshotWindowServices();
            FreeResources();
        }

        _splash?.Abandon();
        TakeTrayIconsAway();
        Stopped?.Invoke(this, EventArgs.Empty);
        _instanceSlot?.Dispose();
        _instanceSlot = null;
    }

    /// <summary>Called as the application goes, before its services let their resources go: what draws on a thread of its
    /// own stops here.</summary>
    protected virtual void OnShuttingDown()
    {
    }

    private void DetachDebugTools()
    {
        List<Diagnostics.IDebugTool> attached = [];
        lock (_debugToolsLock)
        {
            foreach (var (tool, attaching) in _debugTools)
            {
                if (!attaching)
                {
                    attached.Add(tool);
                }
            }

            foreach (var tool in attached)
            {
                _debugTools.Remove(tool);
            }
        }

        foreach (var tool in attached)
        {
            DetachLogged(tool);
        }
    }

    private static void DetachLogged(Diagnostics.IDebugTool tool)
    {
        try
        {
            tool.Detach();
        }
        catch (Exception fault)
        {
            Log.Logger.Warning(fault, "Debug tool {Tool} failed to detach", tool.GetType().FullName);
        }
    }

    private void RaiseUIThreadExiting()
    {
        if (Interlocked.CompareExchange(ref _uiThreadExit, UIThreadExitRaising, UIThreadExitNotRaised) != UIThreadExitNotRaised)
        {
            return;
        }

        try
        {
            UIThreadExiting?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception fault)
        {
            Log.Logger.Error(fault, "A handler of UIThreadExiting threw");
        }
        finally
        {
            Volatile.Write(ref _uiThreadExit, UIThreadExitRaised);
        }
    }

    private void FreeResources()
    {
        if (Interlocked.Exchange(ref _uiThreadExit, UIThreadExitRaised) == UIThreadExitRaising)
        {
            WaitForLoop(UIThreadExitingWaitMs);
        }

        if (GraphicsDeviceService is IDisposable disposableDevice)
        {
            disposableDevice?.Dispose();
        }
    }

    /// <summary>
    /// Calling this method will pause running service
    /// </summary>
    public void Pause()
    {
        if (!IsPaused)
        {
            IsPaused = true;
            Paused?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Calling this method will resume running service
    /// </summary>
    public void Resume()
    {
        if (IsPaused)
        {
            IsPaused = false;
            Resumed?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler<EventArgs> Started;

    /// <summary>A copy started past <see cref="MaxInstances"/> handed this one its command line - a file to open, say -
    /// and the right to come to the front; raised on the loop thread. Not handled, the main window comes to the front.
    /// </summary>
    public event EventHandler<AnotherCopyStartedEventArgs> AnotherCopyStarted;

    public event EventHandler<EventArgs> ShuttingDown;
    public event EventHandler<EventArgs> UIThreadExiting;
    public event EventHandler<EventArgs> Stopped;
    public event EventHandler Paused;
    public event EventHandler Resumed;
    public event EventHandler<EventArgs> ContentUnloading;
    // A field-like event: subscribing from any thread is safe.
    private event EventHandler CycleFinished;

    event EventHandler Diagnostics.IApplicationDiagnostics.CycleFinished
    {
        add => CycleFinished += value;
        remove => CycleFinished -= value;
    }
    public event UnhandledExceptionEventHandler UnhandledException;

    /// <summary>Never raised: a UI application loads content per window, not in one phase.</summary>
    public event EventHandler<EventArgs> ContentLoading
    {
        add { }
        remove { }
    }

    private string GetFirstWindowPlacementKey() => GetType().FullName + ".FirstWindow";

    private IWindowPlacementStore GetPlacementStore() =>
        Container.IsRegistered<IWindowPlacementStore>()
            ? Container.Resolve<IWindowPlacementStore>()
            : new FileWindowPlacementStore();

    private void RememberFirstWindow(IWindow window)
    {
        if (window is WindowBase { RemembersPlacement: true } shown)
        {
            GetPlacementStore().Save(GetFirstWindowPlacementKey(), shown.LivePlacement());
        }
    }

    private static bool IsShownOnScreen(IWindow window) =>
        window is not SplashWindow && window.IsDisplayed && window.State != WindowState.Minimized;

    private void OnWindowHidden(object sender, EventArgs e)
    {
        lock (_hiddenByApplication)
        {
            _hiddenByApplication.Add((IWindow)sender);
        }
    }

    private bool IsHiddenByApplication(IWindow window)
    {
        lock (_hiddenByApplication)
        {
            return _hiddenByApplication.Contains(window) && !window.ShouldDisplayWindow && !window.IsDisplayed;
        }
    }

    private bool AreOnlySplashesLeft()
    {
        var windows = Volatile.Read(ref _windows);
        if (windows.Length > 2)
        {
            return false;
        }

        lock (applicationLocker)
        {
            foreach (var window in addedWindows)
            {
                if (window is not SplashWindow)
                {
                    return false;
                }
            }
        }

        // Not under the render gate: asked every cycle, it held the loop through each frame's present.
        foreach (var window in windows)
        {
            if (window is not SplashWindow)
            {
                return false;
            }
        }

        return true;
    }
}