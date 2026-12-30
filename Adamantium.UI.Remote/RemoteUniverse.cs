using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Remote;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Universes;

namespace Adamantium.UI.Remote;

/// <summary>A universe host's frames shown in a panel, the frames paced by the ones the panel shows, and the panel's size,
/// pointer, focus and input given to the host.</summary>
internal sealed class RemoteUniverse : IRemoteUniverse, IUniverseInputTarget
{
    private readonly object _sync = new();
    private readonly IGraphicsDeviceService _deviceService;
    private readonly Guid _deviceUuid;
    private readonly HashSet<Keys> _keysDown = [];
    private readonly HashSet<MouseButton> _buttonsDown = [];
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action _frameTaken;
    // Input for the host not sent yet, in order: stored while it is held back.
    private readonly Queue<Action> _unsent = new();
    private RenderTargetPanel _panel;
    private UniverseInputListener _input;
    private UniverseInputMethod _inputMethod;
    private Rectangle<float> _inputMethodCaret;
    private bool _inputMethodEnabled = true;
    private IWindow _window;
    private UniverseHostConnection _connection;
    private IUniverseHostService _host;
    private RemoteSurface _surface;
    private SharedSurfaceDescriptor _descriptor;
    private bool _descriptorBound;
    private uint _width;
    private uint _height;
    private OutputCursor? _cursor;
    private Cursor _panelsCursor;
    private WindowBase _heldBy;
    private PixelPoint _heldFrom;
    private bool _disposed;
    private bool _holdsBackInput;
    private volatile bool _hostWentDown;
    // The panel's own, stored for whichever thread asks.
    private volatile float _resolutionScale = 1;
    // The most pixels a unit of the panel takes, for its frame to fit the device's largest texture; stored as well.
    private volatile float _mostPixelsPerPoint = float.PositiveInfinity;

    public RemoteUniverse(IGraphicsDeviceService deviceService, Guid deviceUuid)
    {
        _deviceService = deviceService;
        _deviceUuid = deviceUuid;
        Viewer = new RemoteUniverseViewer(this);
        _frameTaken = OnFrameTaken;
        deviceService.DeviceChangeEnd += OnDeviceChanged;
    }

    /// <summary>What the host tells, given to <see cref="UniverseHostConnection.ConnectAsync"/>.</summary>
    public IUniverseViewer Viewer { get; }

    public Task Ended => _ended.Task;

    public bool HostWentDown => _hostWentDown;

    public event EventHandler PointerSent;

    public bool HoldsBackInput
    {
        get => _holdsBackInput;
        set
        {
            _holdsBackInput = value;
            SendUnsent();
        }
    }

    public RenderTargetPanel Panel => _panel;

    /// <summary>Whether the host has shown a surface not let go of since.</summary>
    internal bool HasSurface
    {
        get
        {
            lock (_sync)
            {
                return _descriptor != null;
            }
        }
    }

    public float PixelsPerPoint =>
        Math.Min((float)_window.MonitorPixelsPerUnit() * _resolutionScale, _mostPixelsPerPoint);

    public bool TakesKeyboard => HasKeyboard;

    // The game's process does not tell yet whether a field of its scene's controls has the keyboard.
    bool IUniverseInputTarget.IsKeyboardTakenInside => false;

    private bool HasKeyboard => _panel is { IsKeyboardFocused: true } && _window is { IsActive: true };

    /// <summary>Takes the connection the viewer was given to; the host is called through it from now on.</summary>
    public void Attach(UniverseHostConnection connection)
    {
        lock (_sync)
        {
            _connection = connection;
            _host = connection.Host;
        }

        connection.Completion.ContinueWith(_ => LoseHost(), TaskScheduler.Default);
    }

    public void ShowIn(RenderTargetPanel panel)
    {
        if (ReferenceEquals(panel, _panel) || _disposed && panel != null)
        {
            return;
        }

        LeavePanel(tellHost: true);
        if (panel == null)
        {
            return;
        }

        lock (_sync)
        {
            _panel = panel;
            // A surface a panel had may have been imported there: a second import would read frames the first gave
            // back, so the host is asked for new ones, bound as they come.
            if (_descriptorBound)
            {
                _host?.AskNewSurface();
            }
            else
            {
                BindSurface();
            }

            PutCursor();
        }

        _input = new UniverseInputListener(panel, this);
        lock (_sync)
        {
            _inputMethod = new UniverseInputMethod(panel, () => PixelsPerPoint);
            _inputMethod.Enable(_inputMethodEnabled);
            _inputMethod.ShowCaret(_inputMethodCaret);
        }

        _resolutionScale = (float)panel.ResolutionScale;
        panel.ResolutionScaleChanged += OnResolutionScaleChanged;
        panel.SizeChanged += OnSizeChanged;
        panel.PointerMoved += OnPointerMoved;
        panel.PointerExited += OnPointerExited;
        // The keyboard's own focus, not GotFocus: that is raised before the panel holds the keyboard, and the host was told
        // it had none - never told again.
        panel.GotKeyboardFocus += OnKeyboardFocusChanged;
        panel.LostKeyboardFocus += OnKeyboardFocusChanged;
        panel.AttachedToVisualTreeEvent += OnAttachedToVisualTree;
        panel.DetachedFromVisualTreeEvent += OnDetachedFromVisualTree;
        WatchWindow();
        Resize();
        TellFocus();
    }

    public async Task LaunchAsync(UniverseLaunch launch, CancellationToken cancellationToken)
    {
        MeasurePanel(out var width, out var height);
        if (width > 0 && height > 0)
        {
            launch.Width = width;
            launch.Height = height;
        }

        _width = launch.Width;
        _height = launch.Height;
        launch.ViewerDeviceUuid = _deviceUuid;
        if (Displays.LargestScreen is { } screen)
        {
            launch.LargestScreenWidth = (uint)Math.Round(screen.Bounds.Width);
            launch.LargestScreenHeight = (uint)Math.Round(screen.Bounds.Height);
        }
        await Host.LaunchAsync(launch, cancellationToken);
        TellSize(Host);
        Host.Focus(HasKeyboard);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Host.StopAsync(cancellationToken);

    public Task<string> CaptureSceneAsync(CancellationToken cancellationToken) => Host.CaptureSceneAsync(cancellationToken);

    public Task<byte[]> CaptureFrameAsync(CancellationToken cancellationToken) => Host.CaptureFrameAsync(cancellationToken);

    public void DrawAtBreakpoint(bool atBreakpointOrStep) => LiveHost?.DrawAtBreakpoint(atBreakpointOrStep);

    public Task GoOnAsync(CancellationToken cancellationToken) =>
        LiveHost?.GoOnAsync(cancellationToken) ?? Task.CompletedTask;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _deviceService.DeviceChangeEnd -= OnDeviceChanged;
        LeavePanel(tellHost: false);
        _unsent.Clear();
        UniverseHostConnection connection;
        lock (_sync)
        {
            _disposed = true;
            connection = _connection;
            _connection = null;
            _host = null;
            LetGoOfSurface();
        }

        connection?.Dispose();
        _ended.TrySetResult();
    }

    private IUniverseHostService Host
    {
        get
        {
            lock (_sync)
            {
                return _host ?? throw new ObjectDisposedException(nameof(RemoteUniverse));
            }
        }
    }

    // The host called while there is one: input before the connection, or after it went, is dropped.
    private IUniverseHostService LiveHost
    {
        get
        {
            lock (_sync)
            {
                return _host;
            }
        }
    }

    // The panel let go of: its picture, its input, and - while the host stays - the keys and buttons it held there.
    private void LeavePanel(bool tellHost)
    {
        var panel = _panel;
        if (panel == null)
        {
            return;
        }

        LetGoOfPointer();
        PutBackPanelsCursor();
        _input.Dispose();
        _input = null;
        lock (_sync)
        {
            _inputMethod.Dispose();
            _inputMethod = null;
        }

        panel.ResolutionScaleChanged -= OnResolutionScaleChanged;
        panel.SizeChanged -= OnSizeChanged;
        panel.PointerMoved -= OnPointerMoved;
        panel.PointerExited -= OnPointerExited;
        panel.GotKeyboardFocus -= OnKeyboardFocusChanged;
        panel.LostKeyboardFocus -= OnKeyboardFocusChanged;
        panel.AttachedToVisualTreeEvent -= OnAttachedToVisualTree;
        panel.DetachedFromVisualTreeEvent -= OnDetachedFromVisualTree;
        UnwatchWindow();
        lock (_sync)
        {
            if (_descriptor != null)
            {
                panel.ClearSource(_descriptor);
            }

            _panel = null;
        }

        _width = 0;
        _height = 0;
        _keysDown.Clear();
        if (tellHost)
        {
            var held = _buttonsDown.ToArray();
            Give(() =>
            {
                if (LiveHost is not { } host)
                {
                    return;
                }

                host.Focus(false);
                host.MovePointer(0, 0, false);
                // A button held as the panel went is let go: its release never comes to a listener gone.
                foreach (var button in held)
                {
                    host.TakeMouseInput(new MouseInput { InputType = InputType.Up, Button = button });
                }

                host.TakeMouseInput(new MouseInput { InputType = InputType.Leave, Button = MouseButton.None });
                PointerSent?.Invoke(this, EventArgs.Empty);
            });
        }

        _buttonsDown.Clear();
    }

    // The panel's import went with the former device, and the host, in its own process, does not hear of that: it is asked
    // for a new surface. One no panel shows is asked for as it is shown.
    private void OnDeviceChanged(object sender, EventArgs e)
    {
        lock (_sync)
        {
            if (_panel != null && _descriptorBound)
            {
                _host?.AskNewSurface();
            }
        }
    }

    // Under the lock: the surface handed to the panel, once.
    private void BindSurface()
    {
        if (_panel == null || _descriptor == null)
        {
            return;
        }

        _panel.SetSource(_descriptor);
        _descriptorBound = true;
    }

    // The host's process went: nothing is sent to it any more, and its last surface is let go of.
    private void LoseHost()
    {
        lock (_sync)
        {
            // Gone with its universe running, not let go of here: it went down.
            _hostWentDown = !_disposed && !_ended.Task.IsCompleted;
            _host = null;
            LetGoOfSurface();
            ForgetInputMethod();
        }

        GiveBackPointer();
        _ended.TrySetResult();
    }

    internal void ShowSurface(RemoteSurface surface)
    {
        RenderTargetPanel panel;
        lock (_sync)
        {
            if (_disposed)
            {
                surface.CloseHandles();
                return;
            }

            var previous = _surface;
            var previousDescriptor = _descriptor;
            _surface = surface;
            _descriptor = surface.ToDescriptor();
            _descriptorBound = false;
            BindSurface();
            // Bound in its place, or let go of with nothing to show: the panel imports no more of the previous one, so
            // its handles are done with.
            if (!_descriptorBound && previousDescriptor != null)
            {
                _panel?.ClearSource(previousDescriptor);
            }

            previous?.CloseHandles();
            AskFrameOnceShown(_descriptor);
            panel = _panel;
        }

        RequestPanelFrame(panel);
    }

    internal void ShowFrame(ulong frame)
    {
        RenderTargetPanel panel;
        lock (_sync)
        {
            _descriptor?.NoteSubmitted(frame);
            panel = _panel;
        }

        RequestPanelFrame(panel);
    }

    internal void EndUniverse()
    {
        lock (_sync)
        {
            LetGoOfSurface();
            ForgetInputMethod();
        }

        GiveBackPointer();
        _ended.TrySetResult();
    }

    // On the link's thread, as a universe of this process sets its panel's cursor and holds the pointer on its own. Saved
    // for a panel shown later too: the host tells a cursor once.
    internal void ShowCursor(OutputCursor cursor)
    {
        lock (_sync)
        {
            _cursor = cursor;
            PutCursor();
        }
    }

    // On the link's thread; saved for a panel shown later too, as the cursor is.
    internal void ShowInputMethodCaret(Rectangle<float> caret)
    {
        lock (_sync)
        {
            _inputMethodCaret = caret;
            _inputMethod?.ShowCaret(caret);
        }
    }

    // Under the lock: a universe that ends asks the input method nothing more - a password field it had is gone.
    private void ForgetInputMethod()
    {
        _inputMethodCaret = default;
        _inputMethodEnabled = true;
        _inputMethod?.Enable(true);
    }

    internal void EnableInputMethod(bool enabled)
    {
        lock (_sync)
        {
            _inputMethodEnabled = enabled;
            _inputMethod?.Enable(enabled);
        }
    }

    internal void HoldPointer(bool hold, Vector2<float> origin)
    {
        if (hold)
        {
            TakePointer(origin);
        }
        else
        {
            LetGoOfPointer();
        }
    }

    // Under the lock: the cursor asked for over the panel, the panel's own saved to be put back.
    private void PutCursor()
    {
        if (_panel == null || _cursor is not { } cursor)
        {
            return;
        }

        if (_panelsCursor == null)
        {
            _panelsCursor = _panel.Cursor;
        }

        _panel.SetCurrentValue(UIComponent.CursorProperty, cursor.ToCursor());
    }

    private void PutBackPanelsCursor()
    {
        lock (_sync)
        {
            if (_panelsCursor != null && _panel != null)
            {
                _panel.SetCurrentValue(UIComponent.CursorProperty, _panelsCursor);
            }

            _panelsCursor = null;
        }
    }

    // Hidden and pinned, its motion going on to the host as raw moves of the focused panel; let go of by the same window,
    // where it was taken. The window is asked outside the lock: a platform may wait on its main thread for it - and a
    // let-go made meanwhile, sent before this, is sent again after it.
    private void TakePointer(Vector2<float> origin)
    {
        WindowBase window;
        lock (_sync)
        {
            if (_heldBy != null || _panel?.RootVisual?.Window is not WindowBase panelsWindow)
            {
                return;
            }

            var scale = PixelsPerPoint;
            window = panelsWindow;
            _heldBy = window;
            _heldFrom = _panel.PointToScreen(new Vector2<double>(origin.X / scale, origin.Y / scale));
        }

        window.SetRelativeMouseMode(true, default);
        PixelPoint heldFrom;
        lock (_sync)
        {
            if (ReferenceEquals(_heldBy, window))
            {
                return;
            }

            heldFrom = _heldFrom;
        }

        window.SetRelativeMouseMode(false, heldFrom);
    }

    private void LetGoOfPointer()
    {
        WindowBase window;
        PixelPoint heldFrom;
        lock (_sync)
        {
            if (_heldBy == null)
            {
                return;
            }

            window = _heldBy;
            heldFrom = _heldFrom;
            _heldBy = null;
        }

        window.SetRelativeMouseMode(false, heldFrom);
    }

    // The universe gone: nothing it asked for over the panel stays.
    private void GiveBackPointer()
    {
        LetGoOfPointer();
        PutBackPanelsCursor();
        lock (_sync)
        {
            _cursor = null;
        }
    }

    // A panel taken out of the window - its tab hidden, say - holds the pointer no more, as its own mouse-look does not.
    private void OnDetachedFromVisualTree(object sender, VisualTreeAttachmentEventArgs e) => LetGoOfPointer();

    // Each time the panel takes a frame of the surface, the host is asked for the next: one drawn per frame shown.
    private void AskFrameOnceShown(SharedSurfaceDescriptor descriptor)
    {
        descriptor.Demand.WhenBeyond(descriptor.Demand.Count, _frameTaken);
    }

    // On the panel's render thread.
    private void OnFrameTaken()
    {
        SharedSurfaceDescriptor descriptor;
        IUniverseHostService host;
        lock (_sync)
        {
            descriptor = _descriptor;
            host = _host;
        }

        if (descriptor == null || host == null)
        {
            return;
        }

        host.AskFrame(descriptor.Submitted + 1);
        descriptor.Demand.WhenBeyond(descriptor.Demand.Count, _frameTaken);
    }

    private void LetGoOfSurface()
    {
        if (_descriptor != null)
        {
            _panel?.ClearSource(_descriptor);
        }

        _surface?.CloseHandles();
        _surface = null;
        _descriptor = null;
        _descriptorBound = false;
    }

    private static void RequestPanelFrame(RenderTargetPanel panel)
    {
        if (panel?.RootVisual?.Window is { } window)
        {
            (window.Renderer ?? window.DefaultRenderer)?.NoteHostedFrame();
        }
    }

    private void MeasurePanel(out uint width, out uint height)
    {
        var panel = _panel;
        if (panel != null
            && _deviceService.ResourceLoaderDevice?.Adapter is { MaxTextureDimension2D: > 0 and var largest })
        {
            _mostPixelsPerPoint = (float)panel.MostPixelsPerUnit(largest);
        }

        var scale = PixelsPerPoint;
        width = panel == null ? 0 : (uint)Math.Round(panel.ActualWidth * scale);
        height = panel == null ? 0 : (uint)Math.Round(panel.ActualHeight * scale);
    }

    private void Resize()
    {
        MeasurePanel(out var width, out var height);
        if (width == 0 || height == 0 || width == _width && height == _height)
        {
            return;
        }

        _width = width;
        _height = height;
        if (LiveHost is { } host)
        {
            TellSize(host);
        }
    }

    // With the panel's own pixels beside the frame's: drawn in fewer of them, the game's HUD is drawn in all of them.
    private void TellSize(IUniverseHostService host)
    {
        var drawn = new OutputSize(_width, _height, PixelsPerPoint);
        var scale = Math.Min((float)_window.MonitorPixelsPerUnit(), _mostPixelsPerPoint);
        var shown = _panel is { } panel && _resolutionScale < 1 && scale > drawn.PixelsPerPoint
            ? new OutputSize((uint)Math.Round(panel.ActualWidth * scale),
                (uint)Math.Round(panel.ActualHeight * scale), scale)
            : drawn;
        host.Resize(drawn, shown);
    }

    // SizeChanged bubbles up from children, so the size is read from the panel itself.
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Resize();

    private void OnPointerMoved(object sender, PointerEventArgs e) =>
        MovePointer(e, _panel.IsPointerDirectlyOver || _panel.IsPointerCaptured);

    // Raised before the panel stops being directly under the pointer, so that is not asked: only a captured one stays.
    private void OnPointerExited(object sender, PointerEventArgs e) => MovePointer(e, _panel.IsPointerCaptured);

    private void MovePointer(PointerEventArgs e, bool isOver)
    {
        var at = e.GetPosition(_panel);
        var scale = PixelsPerPoint;
        Give(() =>
        {
            if (LiveHost is not { } host)
            {
                return;
            }

            host.MovePointer((float)(at.X * scale), (float)(at.Y * scale), isOver);
            PointerSent?.Invoke(this, EventArgs.Empty);
        });
    }

    // Input given to the host behind any not sent yet: at once, or once it is no longer held back.
    private void Give(Action send)
    {
        _unsent.Enqueue(send);
        SendUnsent();
    }

    // One at a time: one that throws leaves the rest in order, and a sent one's PointerSent may hold input back again.
    private void SendUnsent()
    {
        while (!_holdsBackInput && _unsent.TryDequeue(out var send))
        {
            send();
        }
    }

    private void OnKeyboardFocusChanged(object sender, RoutedEventArgs e) => TellFocus();

    // The host lets go of every key once it loses the keyboard, and so does the viewer: a key let go elsewhere would
    // stay held here, and a modifier held for the next press would not be sent.
    private void TellFocus()
    {
        var hasKeyboard = HasKeyboard;
        if (!hasKeyboard)
        {
            _keysDown.Clear();
        }

        Give(() => LiveHost?.Focus(hasKeyboard));
    }

    private void OnAttachedToVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
        WatchWindow();
        Resize();
    }

    private void WatchWindow()
    {
        var window = _panel.RootVisual?.Window;
        if (ReferenceEquals(window, _window))
        {
            return;
        }

        UnwatchWindow();
        _window = window;
        if (window != null)
        {
            window.DpiChanged += OnDpiChanged;
            window.DisplayPixelRatioChanged += OnDpiChanged;
            window.PropertyChanged += OnWindowPropertyChanged;
        }
    }

    private void UnwatchWindow()
    {
        if (_window == null)
        {
            return;
        }

        _window.DpiChanged -= OnDpiChanged;
        _window.DisplayPixelRatioChanged -= OnDpiChanged;
        _window.PropertyChanged -= OnWindowPropertyChanged;
        _window = null;
    }

    private void OnResolutionScaleChanged(object sender, EventArgs e)
    {
        _resolutionScale = (float)_panel.ResolutionScale;
        OnDpiChanged(sender, e);
    }

    private void OnDpiChanged(object sender, EventArgs e)
    {
        _width = 0;
        Resize();
    }

    private void OnWindowPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == WindowBase.IsActiveProperty)
        {
            TellFocus();
        }
    }

    bool IUniverseInputTarget.IsKeyDown(Keys key) => _keysDown.Contains(key);

    bool IUniverseInputTarget.IsUniverseInput(RoutedEventArgs e) => ReferenceEquals(e.OriginalSource, _panel);

    bool IUniverseInputTarget.SpendsKey(KeyEventArgs e) => _panel.SpendsKey(e);

    void IUniverseInputTarget.TakeKeyboardInput(KeyboardInput input)
    {
        if (input.InputType == InputType.Down)
        {
            _keysDown.Add(input.Key);
        }
        else if (input.InputType == InputType.Up)
        {
            _keysDown.Remove(input.Key);
        }

        Give(() => LiveHost?.TakeKeyboardInput(input));
    }

    void IUniverseInputTarget.TakeMouseInput(MouseInput input)
    {
        if (input.InputType == InputType.Down)
        {
            _buttonsDown.Add(input.Button);
        }
        else if (input.InputType == InputType.Up)
        {
            _buttonsDown.Remove(input.Button);
        }

        Give(() =>
        {
            if (LiveHost is not { } host)
            {
                return;
            }

            host.TakeMouseInput(input);
            // A move and a leaving were told as the pointer was moved on the host.
            if (input.InputType is not (InputType.Move or InputType.Leave))
            {
                PointerSent?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    void IUniverseInputTarget.TakeGestureInput(GestureInput input) => Give(() => LiveHost?.TakeGestureInput(input));

    void IUniverseInputTarget.TakeText(string text) => Give(() => LiveHost?.TakeText(text));
}
