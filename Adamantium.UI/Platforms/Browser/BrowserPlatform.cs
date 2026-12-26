using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Threading;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>A page in a browser: its windows are canvases, and the page itself calls for each frame.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserPlatform : IApplicationPlatform
{
    private const double UsualRefreshRate = 60;
    private const double Ended = -1;

    private readonly WindowSystemQueue _work;
    private readonly Dictionary<int, BrowserWindowWorker> _windows = [];
    private TaskCompletionSource _running;
    private Func<TimeSpan?> _frame;
    private int _lastWindow;

    public BrowserPlatform()
    {
        _work = new WindowSystemQueue(Wake);
        Mouse.Platform = Input;
        Keyboard.Platform = Input;
        PlatformSettings.Platform = Input;
        Cursor.Platform = new BrowserCursors();
        Displays.Platform = new PageDisplays();
        Clipboard.Current = new BrowserClipboard();
    }

    public BrowserInput Input { get; } = new();

    public event Action ModalLoopTick
    {
        add { }
        remove { }
    }

    public TimeSpan ModalLoopTickPeriod { get; set; }

    public bool HasPendingWork => _work.HasPending;

    public double RefreshRate { get; private set; } = UsualRefreshRate;

    public static void Initialize(IContainerRegistry container)
    {
        container.RegisterSingleton<IApplicationPlatform, BrowserPlatform>();
        container.RegisterSingleton<IDragGhost, BrowserDragGhost>();
        PageFiles.Install();
        SystemAppearance.FontFamily = PageFonts.Install() ?? throw new InvalidOperationException(
            "The page has no font: name one as AdamantiumPageFont in the application's project.");
    }

    public async Task RunFramesAsync(Func<TimeSpan?> frame)
    {
        await BrowserPage.LoadAsync();
        Input.Open();
        _frame = frame;
        _running = new TaskCompletionSource();
        BrowserPage.Start(OnSized, OnRated, OnTold, RunFrame);
        await _running.Task;
    }

    /// <summary>Takes the canvases of the windows still open off the page: nothing draws into them any more.</summary>
    public void EndRunning()
    {
        foreach (var window in _windows.Values.ToArray())
        {
            window.CloseCanvas();
        }
    }

    public void Run(CancellationToken token) => throw CannotWait();

    public void WaitForMessages(TimeSpan timeout) => throw CannotWait();

    public void PumpPending() => _work.Execute();

    public void Wake()
    {
        if (_running != null)
        {
            BrowserPage.RequestFrame();
        }
    }

    public void Wait(Task task, CancellationToken token)
    {
        if (!task.IsCompleted)
        {
            throw CannotWait();
        }
    }

    public bool WaitAnswering(Task task, TimeSpan timeout) => task.IsCompleted;

    public IntPtr WindowFromScreenPoint(PixelPoint point) => IntPtr.Zero;

    public bool CheckAccess() => true;

    public void Invoke(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        _work.Invoke(action, priority);

    public Task InvokeAsync(Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        _work.InvokeAsync(action, priority);

    /// <summary>Counts <paramref name="window"/> among the page's; gives the number of its canvas.</summary>
    public int Add(BrowserWindowWorker window)
    {
        _windows.Add(++_lastWindow, window);
        return _lastWindow;
    }

    public void Remove(int id) => _windows.Remove(id);

    private static PlatformNotSupportedException CannotWait() =>
        new("A page in a browser never waits: run the application with RunAsync.");

    private double RunFrame()
    {
        Input.IsBusy = true;
        try
        {
            if (_frame() is { } wait)
            {
                return wait.TotalMilliseconds;
            }

            _running.TrySetResult();
        }
        catch (Exception error)
        {
            _running.TrySetException(error);
        }
        finally
        {
            Input.IsBusy = false;
        }

        return Ended;
    }

    private void OnSized(int id)
    {
        if (_windows.TryGetValue(id, out var window))
        {
            window.PostSize();
        }
    }

    private bool OnTold(int id, int input) =>
        _windows.TryGetValue(id, out var window) && window.TakeInput((PageInput)input);

    private void OnRated(double rate)
    {
        RefreshRate = rate;
        foreach (var window in _windows.Values)
        {
            window.TellRefreshRate();
        }
    }
}
