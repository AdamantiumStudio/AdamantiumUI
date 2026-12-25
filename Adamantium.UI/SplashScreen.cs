using System;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Platforms;
using Adamantium.UI.Platforms.MacOS;
using Adamantium.UI.Platforms.Wayland;
using Adamantium.UI.Platforms.Windows;

namespace Adamantium.UI;

/// <summary>Runs the splash window on a thread and a connection to the window system of its own, so that it
/// shows, moves and answers its close button while the application's own thread is busy starting. On macOS and on a page
/// in a browser the thread is the application's own (<see cref="IsOnApplicationThread"/>): it answers between steps.
/// </summary>
internal sealed class SplashScreen : ISplashScreen
{
    private readonly UIApplication _application;
    private readonly Type _windowType;
    private readonly WindowPlacement _startupPlacement;
    private readonly CancellationTokenSource _stop = new();
    private IApplicationPlatform _platform;
    private SplashWindow _window;
    private IWindow _below;
    private int _handedOver;
    private int _closing;
    private int _closed;
    private int _closable;
    private volatile bool _running;
    private readonly TaskCompletionSource _shown = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly bool _wearsMacOsTheme;

    /// <param name="application">The application starting.</param>
    /// <param name="windowType">The type of the splash window.</param>
    /// <param name="startupPlacement">Where the startup window was remembered: the splash window appears over it.</param>
    /// <param name="wearsMacOsTheme">Whether the application is, or is to be, on the MacOs theme, whose close light the
    /// splash window then has.</param>
    public SplashScreen(UIApplication application, Type windowType, WindowPlacement startupPlacement, bool wearsMacOsTheme)
    {
        _wearsMacOsTheme = wearsMacOsTheme;
        _application = application;
        _windowType = windowType;
        _startupPlacement = startupPlacement;
    }

    /// <summary>Raised when the window is closed before the application handed over: the start is canceled. A splash
    /// shown while the application runs has nobody listening, and closing it cancels nothing.</summary>
    public event Action Canceled;

    /// <summary>The splash window, once it is made.</summary>
    public SplashWindow Window => Volatile.Read(ref _window);

    /// <summary>What the window says the application is doing; set before <see cref="Start"/>.</summary>
    public string Message { get; set; }

    /// <summary>Completes once the window is on screen, or it failed or has closed.</summary>
    public Task Shown => _shown.Task;

    /// <summary>From <see cref="Start"/> until the window has closed and its connection is gone, or it failed.</summary>
    public bool IsRunning => _running;

    /// <summary>Whether the window was closed, or asked to close, already.</summary>
    public bool IsHandedOver => Volatile.Read(ref _handedOver) != 0;

    /// <summary>Whether this platform shows a splash window while the application runs.</summary>
    public static bool IsSupported => IsShownAtStart || OperatingSystem.IsBrowser();

    /// <summary>Whether it shows one while the application starts too. A page in a browser does not: it is not drawn
    /// before the start's steps are through.</summary>
    public static bool IsShownAtStart => Configuration.Platform is Platform.Linux or Platform.Windows or Platform.OSX;

    /// <summary>Whether the window lives on the application's own thread - AppKit and a page know no other - which then
    /// has to answer it between the steps of the start.</summary>
    public bool IsOnApplicationThread => Configuration.Platform == Platform.OSX || OperatingSystem.IsBrowser();

    public void Start()
    {
        _running = true;
        if (IsOnApplicationThread)
        {
            _stop.Token.Register(End);
            if (_application.Container.Resolve<IApplicationPlatform>() is MacOSPlatform macOS)
            {
                macOS.RunOnMainThread(OpenOrEnd);
            }
            else
            {
                OpenOrEnd();
            }

            return;
        }

        var thread = new Thread(Run) { IsBackground = true, Name = "AdamantiumSplash" };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
    }

    /// <summary>Closes the window, on the loop as every window closes, because the application has shown its own; this
    /// cancels nothing. A window not made yet is closed as soon as it is shown.</summary>
    public void HandOver()
    {
        if (Interlocked.Exchange(ref _handedOver, 1) == 0 && Volatile.Read(ref _closable) != 0)
        {
            CloseOnLoop();
        }
    }

    /// <summary>Closes the window, as <see cref="HandOver"/> does.</summary>
    public void Dispose() => HandOver();

    /// <summary>Keeps the window above <paramref name="below"/>, the application's main window, while both are up: from
    /// now, or from when the window is shown.</summary>
    public void KeepAbove(IWindow below)
    {
        Volatile.Write(ref _below, below);
        if (!_running || Window is not { } window)
        {
            return;
        }

        _platform.InvokeAsync(() => StayAbove(window));
    }

    /// <summary>Ends the splash window's loop and its connection because the application is ending - after its windows'
    /// swapchains are gone - with no loop left to close the window on; this cancels nothing.</summary>
    public void Abandon()
    {
        Interlocked.Exchange(ref _handedOver, 1);
        _stop.Cancel();
    }

    private void OpenOrEnd()
    {
        TryOpen();
        if (Window == null)
        {
            _stop.Cancel();
        }
    }

    private void TryOpen()
    {
        try
        {
            Open();
        }
        catch (Exception e)
        {
            Serilog.Log.Logger.Error(e, "The splash window failed; the application goes on without it");
            Interlocked.Exchange(ref _handedOver, 1);
            BecomeClosable();
        }
    }

    private void Run()
    {
        TryOpen();

        try
        {
            if (_platform != null && Window != null)
            {
                _platform.Run(_stop.Token);
            }
        }
        catch (Exception e)
        {
            Serilog.Log.Logger.Error(e, "The splash window's loop failed");
        }
        finally
        {
            End();
        }
    }

    private void End()
    {
        _shown.TrySetResult();
        (_platform as MacOSPlatform)?.Disconnect();   // does what is still queued on its window system
        (_platform as WaylandPlatform)?.Disconnect();
        (_platform as WindowsPlatform)?.Disconnect();
        _running = false;
        _application.Dispatcher?.Request();
    }

    private void Open()
    {
        // Its own window system, but the application's context: the application's trees' thread lays it out and draws it.
        _platform = CreatePlatform();

        var window = (SplashWindow)Activator.CreateInstance(_windowType);
        if (ThemeContext.GetTheme(window) == null)
        {
            ThemeContext.SetTheme(window, _wearsMacOsTheme ? new Themes.SplashTheme.MacOsSplash() : new Themes.SplashTheme.Splash());
        }

        window.StartupPlacement = _startupPlacement;
        if (Message != null)
        {
            window.Message = Message;
        }
        Volatile.Write(ref _window, window);
        window.WindowSystem = _platform;
        window.AttachContextAndInitialize(_application.UIContext);
        window.Closed += OnClosed;
        window.Displayed += OnDisplayed;
        Interlocked.Exchange(ref _closable, 1);
        window.Show();
        StayAbove(window);
        if (IsHandedOver)
        {
            CloseOnLoop();
        }
    }

    private void StayAbove(SplashWindow window)
    {
        if (!window.IsClosed && Volatile.Read(ref _below) is { IsClosed: false } below)
        {
            window.StayAbove(below);
        }
    }

    private void BecomeClosable()
    {
        if (Window is { } window && Interlocked.Exchange(ref _closable, 1) == 0)
        {
            window.Closed += OnClosed;
        }

        CloseOnLoop();
    }

    private void CloseOnLoop()
    {
        if (Window is { } window && Interlocked.Exchange(ref _closing, 1) == 0)
        {
            _application.Dispatcher?.Post(() =>
            {
                if (!window.IsClosed)
                {
                    window.Close();
                }
            });
        }
    }

    private void OnDisplayed(object sender, EventArgs e)
    {
        ((SplashWindow)sender).Displayed -= OnDisplayed;
        _shown.TrySetResult();
    }

    private void OnClosed(object sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _closing, 1);
        if (Interlocked.Exchange(ref _handedOver, 1) == 0)
        {
            Canceled?.Invoke();
        }

        _platform.InvokeAsync(_stop.Cancel);
    }

    private IApplicationPlatform CreatePlatform()
    {
        // A page has one window system: the splash window is one canvas more.
        if (OperatingSystem.IsBrowser())
        {
            return _application.Container.Resolve<IApplicationPlatform>();
        }

        return Configuration.Platform switch
        {
            Platform.Linux => new WaylandPlatform(false),
            Platform.Windows => new WindowsPlatform(false),
            Platform.OSX => new MacOSPlatform((MacOSPlatform)_application.Container.Resolve<IApplicationPlatform>()),
            _ => throw new PlatformNotSupportedException($"No splash window on {Configuration.Platform} yet.")
        };
    }
}
