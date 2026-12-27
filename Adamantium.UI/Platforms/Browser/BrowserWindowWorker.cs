using System;
using System.Runtime.Versioning;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>A window on a page: a canvas in the element the page marks with <c>data-adamantium-window</c> - the
/// window's type as its value, or none for any window - and over the whole page without one. The page sizes it. One that
/// floats lies over the page, as large as it is, and is carried by its caption.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserWindowWorker : IWindowWorkerService
{
    private readonly BrowserPlatform _platform;
    private IWindow _window;
    private BrowserWindowInput _input;
    private int _canvas;
    private bool _isInputMethodOff;
    private bool _floats;

    public BrowserWindowWorker(IUIContext context, BrowserPlatform platform)
    {
        UIContext = context;
        _platform = platform;
    }

    public IUIContext UIContext { get; }

    public Rect RestoreBounds => Rect.Empty;

    public void SetWindow(IWindow window)
    {
        _window = window;
        _canvas = _platform.Add(this);
        window.Closed += OnWindowClosed;
        _floats = window is WindowBase { FloatsOverOthers: true };
        var isOverPage = BrowserPage.OpenCanvas(_canvas, window.GetType().Name, Extent(window.ClientWidth, window.Width),
            Extent(window.ClientHeight, window.Height), _floats);

        // Over the page and not the one it was opened for: only its own caption can close it.
        if (isOverPage && window is WindowBase { ActivateOnShow: true } another &&
            (_floats || UIContext.UIApplication.MainWindow is { } main && !ReferenceEquals(main, window)))
        {
            another.ShowCaption();
        }

        UpdateOverlayTraits();
        SetPosition(window.Left, window.Top);
        BrowserPage.EnableInputMethod(_canvas, !_isInputMethodOff);
        window.SetHandle(_canvas);
        window.SetSurfaceHandle(_canvas);
        TellRefreshRate();
        TakeSize();
        _input = new BrowserWindowInput(window, UIContext, _platform.Input, this, _canvas);

        // Past its last element Tab goes on to what the page has beside the window.
        KeyboardNavigation.SetTabNavigation(window, KeyboardNavigationMode.Contained);
        UIContext.ThemeManager.ApplyCurrentTheme(window);
        UIContext.UIApplication.AddWindow(window);
        window.OnSourceInitialized();
        window.StateChanged += OnStateChanged;
    }

    /// <summary>Hands on what the user did on the canvas; true when an element took it.</summary>
    public bool TakeInput(PageInput input) => _input.Take(input);

    /// <summary>Has the window take its canvas's size and scale as the next frame begins.</summary>
    public void PostSize() => UIContext.Dispatcher.Post(TakeSize);

    /// <summary>Takes the canvas off the page.</summary>
    public void CloseCanvas()
    {
        if (_canvas == 0)
        {
            return;
        }

        if (_platform.Input.Carried?.Window == this)
        {
            _platform.Input.Carried = null;
        }

        _input.Dispose();
        _platform.Remove(_canvas);
        BrowserPage.CloseCanvas(_canvas);
        _canvas = 0;
    }

    private void TakeSize()
    {
        if (_canvas == 0)
        {
            return;
        }

        var size = BrowserPage.GetSize(_canvas);
        var (width, height, scale) = (size[0], size[1], size[2]);
        _window.DpiScale = new Vector2<double>(scale, scale);
        _window.Width = width;
        _window.Height = height;
        _window.UpdateClientSizeFromPlatform(width / scale, height / scale);

        // Before the frame is recorded: one of the new size is shown in this very turn of the page.
        if (_window.Renderer is { IsRendererUpToDate: false, Presenter: not null } renderer)
        {
            renderer.ResizePresenterToWindow();
        }
    }

    public void TellRefreshRate() => _window.DisplayRefreshRate = _platform.RefreshRate;

    public void SetTitle(string title)
    {
        if (_canvas != 0)
        {
            BrowserPage.SetTitle(_canvas, title);
        }
    }

    public void SetSize(double clientWidth, double clientHeight)
    {
        if (_canvas != 0 && double.IsFinite(clientWidth) && double.IsFinite(clientHeight))
        {
            BrowserPage.SizeCanvas(_canvas, clientWidth, clientHeight);
            var size = BrowserPage.GetSize(_canvas);
            var (width, height) = (size[0] / size[2], size[1] / size[2]);
            var isGiven = Math.Abs(width - clientWidth) <= 1 && Math.Abs(height - clientHeight) <= 1;
            if (!isGiven && _window is WindowBase window)
            {
                // The page has the last word: a canvas over all of it, or in a narrow place, stays as large as that is.
                window.StopFitting();
                TakeSize();
                return;
            }

            PostSize();
        }
    }

    public void ShowWindow(WindowState windowState)
    {
        var isShown = windowState != WindowState.Minimized;
        ((UIApplication)UIContext.UIApplication).SetWindowHidden(_window, !isShown);
        ShowCanvas(isShown);
    }

    public void HideWindow() => ShowCanvas(false);

    /// <summary>Asks the page for its focus, which makes the window the active one.</summary>
    public void Activate()
    {
        if (_canvas == 0)
        {
            return;
        }

        var wasActive = _window.IsActive;
        BrowserPage.Activate(_canvas);
        if (!wasActive && _window.IsActive)
        {
            FocusManager.EnterWindow(_window);
        }
    }

    /// <summary>The page gave the canvas its focus. A press gives it too, maybe where nothing takes the keyboard, so
    /// only the element that had it gets it back: Tab then starts at the first one.</summary>
    public void BecomeActive()
    {
        if (_window.IsActive)
        {
            return;
        }

        RaiseWithoutActivation();
        UIContext.UIApplication.ActiveWindow?.StopBeingActive(UIContext.UIApplication);
        _window.BecomeActive(UIContext.UIApplication, startsAtFirst: false);
    }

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

    /// <summary>Of a floating window alone: the page places any other.</summary>
    public void SetPosition(double left, double top)
    {
        if (_floats && _canvas != 0 && double.IsFinite(left) && double.IsFinite(top))
        {
            BrowserPage.PlaceCanvas(_canvas, left, top);
        }
    }

    /// <summary>Moves the window as its user carries it.</summary>
    public void MoveTo(double left, double top)
    {
        SetPosition(left, top);
        _window.UpdatePositionFromPlatform(left, top);
        ((WindowBase)_window).RaiseWindowMoving();
    }

    /// <summary>The user let go of the window they carried.</summary>
    public void EndMove() => ((WindowBase)_window).RaiseWindowMoveCompleted();

    /// <summary>By the page: the shadow of a floating window fades with it.</summary>
    public bool AppliesWindowOpacity => true;

    public void UpdateOverlayTraits()
    {
        if (_canvas != 0)
        {
            var opacity = _window.WindowOpacity;
            BrowserPage.SetOpacity(_canvas, double.IsNaN(opacity) ? 1 : Math.Clamp(opacity, 0, 1));
        }
    }

    public void RaiseWithoutActivation()
    {
        if (_floats && _canvas != 0)
        {
            BrowserPage.RaiseCanvas(_canvas);
        }
    }

    public void SetMouseCapture(bool capture)
    {
        if (_canvas != 0)
        {
            BrowserPage.CaptureMouse(_canvas, capture);
        }
    }

    public void SetRelativeMouseMode(bool enabled, PixelPoint restoreScreen)
    {
    }

    public void SetInputMethodEnabled(bool enabled)
    {
        _isInputMethodOff = !enabled;
        if (_canvas != 0)
        {
            BrowserPage.EnableInputMethod(_canvas, enabled);
        }
    }

    public void BeginMoveDrag()
    {
        var corner = FindCorner();
        var pointer = _platform.Input.Position;
        Carry(new Vector2<double>(pointer.X - corner.X, pointer.Y - corner.Y));
    }

    public void BeginMoveDrag(Vector2<double> grab) => Carry(grab * _window.DpiScale);

    // By a mouse whose button is still down: a page has no move of its own to hand the window to.
    private void Carry(Vector2<double> grab)
    {
        var input = _platform.Input;
        if (!_floats || _canvas == 0 || !input.Held.HasFlag(MouseButtons.Left))
        {
            return;
        }

        BrowserPage.HoldMouse(_canvas);
        input.Carried = new CarriedWindow(this, grab);
        input.Carried.Follow(input.Position);
    }

    private static double Extent(double client, double outer)
    {
        if (double.IsFinite(client) && client > 0)
        {
            return client;
        }

        return double.IsFinite(outer) && outer > 0 ? outer : 0;
    }

    private PixelPoint FindCorner()
    {
        if (_canvas == 0)
        {
            return default;
        }

        var corner = BrowserPage.FindCorner(_canvas);
        return new PixelPoint((int)Math.Round(corner[0]), (int)Math.Round(corner[1]));
    }

    private void OnStateChanged(object sender, StateChangedEventArgs e) => ShowWindow(e.State);

    private void OnWindowClosed(object sender, EventArgs e)
    {
        _window.Closed -= OnWindowClosed;
        _window.StateChanged -= OnStateChanged;
        UIContext.UIApplication.RemoveWindow(_window);
        _window.SetHandle(IntPtr.Zero);
        CloseCanvas();
    }

    private void ShowCanvas(bool isShown)
    {
        if (_canvas != 0)
        {
            BrowserPage.ShowCanvas(_canvas, isShown);
        }
    }
}
