using Adamantium.Core.DependencyInjection;
using System.Diagnostics;
using Adamantium.ECS;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;

namespace Adamantium.UI3D;

/// <summary>The instance of the UI a universe's scene controls live in: their loop - run by the universe's frames, on its
/// thread - and the themes and resources they wear. It starts on the theme it is told before it starts
/// (<see cref="StartupTheme"/>, <see cref="StartupThemeName"/>, <see cref="StartupThemeVariant"/>, as an application
/// is), else on the one the process's application wears, or the platform's in a process with none - a game's -, and
/// changes only by its own command: the editor's theme changing leaves the scene as it is. A universe is given one as
/// it is made (<see cref="UniverseUIBuilder"/>); open to be extended.</summary>
public class UniverseUI : IUniverseUI
{
    // As the application's frames: a stall moves animations by a sliver only, and teardowns are paid a bounded number at
    // a time and never on a stall.
    private const double StallFrameSeconds = 1.0 / 20.0;
    private const double StallAnimationStep = 0.004;
    private const int DiscardReleasesPerFrame = 128;

    private readonly UIDispatcher _dispatcher;
    // The watcher of the universe it runs in (RunIn), asked for frames: a universe drawing on demand sleeps until asked,
    // and work posted to the instance from elsewhere is such an ask.
    private volatile IUniverseWatcher _frames;
    // Wakes the universe for the endless tickers' next step - a caret's blink - while nothing else asks for frames; 1 while
    // the frame it asks for is theirs, its time a step and not a stall.
    private readonly Timer _tickerWake;
    private int _wokeForTickers;
    // From the start of a frame to its end, on the universe's thread.
    private volatile bool _inFrame;
    private readonly ThemeManager _themes;
    // The application's services, as the universe it runs in has them (RunIn): what the scene's controls resolve.
    private readonly ApplicationServices _services = new();
    // What the scene's controls are drawn in - one overlay for each of the universe's outputs - which a swap restyles.
    private readonly List<IRootVisualComponent> _roots = [];
    private readonly Lock _rootsGate = new();
    private readonly Stopwatch _clock = new();
    private Type _startupTheme;
    private string _startupThemeName;
    private ThemeVariant _startupThemeVariant;

    public UniverseUI()
    {
        _tickerWake = new Timer(_ => WakeForTickers());
        _dispatcher = new UIDispatcher(AskForAFrame);
        SourceThread = new ControlsSourceThread(_dispatcher);
        var resources = new ResourceManager();
        _themes = new ThemeManager(resources, Roots);
        UIContext = IUIContext.Create(_dispatcher, _themes, resources, new DragSession(), _services);
        foreach (Theme theme in new Theme[] { new Fluent(), new Graphite(), new MacOs() })
        {
            _themes.AddTheme(theme.Name, theme);
        }
    }

    /// <inheritdoc />
    public IUIContext UIContext { get; }

    /// <inheritdoc />
    public IThemeManager ThemeManager => _themes;

    /// <inheritdoc />
    public void RunIn(IUniverse universe)
    {
        ArgumentNullException.ThrowIfNull(universe);
        _services.ResolveFrom(universe.Container);
        universe.Satellites.TryGet(out IUniverseWatcher watcher);
        _frames = watcher;
    }

    // Woken from the window's thread or between frames: the universe draws its next frame. Inside a frame that frame
    // draws the change; what it leaves posted, its end asks for.
    private void AskForAFrame()
    {
        if (!_inFrame || !_dispatcher.IsLoopThread)
        {
            _frames?.Watch();
        }
    }

    /// <summary>The theme the instance starts on: Fluent, Graphite, MacOs or one of the game's own, which is added to the
    /// themes. Set before the instance starts - its first frame, where it is worn -, as an application's is before it
    /// runs.</summary>
    /// <exception cref="InvalidOperationException">The instance has started: its theme changes by
    /// <see cref="IThemeManager.SetTheme"/>.</exception>
    public Type StartupTheme
    {
        get => _startupTheme;
        set
        {
            RefuseOnceStarted();
            _startupTheme = value;
        }
    }

    /// <summary>The theme the instance starts on, by name - "Fluent", "Graphite", "macOS": wins over
    /// <see cref="StartupTheme"/>; a name no theme has is passed over for it.</summary>
    /// <exception cref="InvalidOperationException">The instance has started.</exception>
    public string StartupThemeName
    {
        get => _startupThemeName;
        set
        {
            RefuseOnceStarted();
            _startupThemeName = value;
        }
    }

    /// <summary>The variant of the theme the instance starts on: Light, Dark, System or one of the theme's own; unset
    /// starts on the theme's default.</summary>
    /// <exception cref="InvalidOperationException">The instance has started.</exception>
    public ThemeVariant StartupThemeVariant
    {
        get => _startupThemeVariant;
        set
        {
            RefuseOnceStarted();
            _startupThemeVariant = value;
        }
    }

    /// <inheritdoc />
    public IResourceManager ResourceManager => _themes.ResourceManager;

    /// <inheritdoc />
    public IDispatcher Dispatcher => _dispatcher;

    /// <inheritdoc />
    public ISourceThread SourceThread { get; }

    /// <inheritdoc />
    /// <remarks>As the application begins a frame of its loop: the universe's thread takes the loop on the first one, then,
    /// working as the loop's - what is made there answers there -, runs what was posted to it, plays its animations and
    /// lets go of what was discarded.</remarks>
    public virtual void BeginFrame()
    {
        var dispatcher = _dispatcher;
        if (!dispatcher.IsClaimed)
        {
            dispatcher.Claim();
            _clock.Start();
            StartOnTheChosenTheme();
        }

        _inFrame = true;
        RunAsTheLoop(() =>
        {
            var step = _clock.Elapsed.TotalSeconds;
            _clock.Restart();
            dispatcher.Drain();
            // Woken for the tickers' step, the time since is that step, not a stall: a caret blinks on it.
            var stalled = step >= StallFrameSeconds && Interlocked.Exchange(ref _wokeForTickers, 0) == 0;
            UIContext.Animations.Tick(stalled ? StallAnimationStep : step);
            if (step < StallFrameSeconds)
            {
                UIContext.Discards.Drain(DiscardReleasesPerFrame);
            }
        });
    }

    /// <inheritdoc />
    /// <remarks>As the application ends a cycle: the animations the render thread plays start, what waits on a recorded
    /// frame - a theme swap putting its busy look up first - goes on; then, as its loop does between frames, the work
    /// waiting between frames runs and the thread takes what woke it - a wake raised inside the frame, which asked the
    /// universe for nothing, no longer holds back the next one from the window's thread.</remarks>
    public virtual void EndFrame()
    {
        var compositor = UIContext.Compositor;
        compositor.StartPending();
        compositor.EndFrame();
        UIContext.RenderMarks.EndFrame();
        compositor.FrameRecorded();
        _inFrame = false;
        RunAsTheLoop(() => _dispatcher.RunBetweenFrames());
        // Posted after this frame took its work - by its layout, its drawing: the next frame runs it.
        if (_dispatcher.HasPostedWork)
        {
            _frames?.Watch();
        }

        AskForTheAnimationsFrames();
    }

    // As the application's loop ticks while its animations run: one settling - a fade, inertia - has the next frame; the
    // endless ones alone - a caret blinking - wake the universe at their step, not every frame, its whole scene drawn each.
    private void AskForTheAnimationsFrames()
    {
        var animations = UIContext.Animations;
        if (animations.IsSettling)
        {
            _frames?.Watch();
            return;
        }

        if (!animations.HasActiveAnimations)
        {
            return;
        }

        var step = animations.EndlessStep;
        if (step <= 0)
        {
            _frames?.Watch();
            return;
        }

        _tickerWake.Change(TimeSpan.FromSeconds(step), Timeout.InfiniteTimeSpan);
    }

    private void WakeForTickers()
    {
        Interlocked.Exchange(ref _wokeForTickers, 1);
        _frames?.Watch();
    }

    // Working as the instance's loop: what is made there answers there.
    private void RunAsTheLoop(Action work)
    {
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(UIContext.SynchronizationContext);
        try
        {
            work();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    /// <inheritdoc />
    public virtual void Show(IRootVisualComponent overlay)
    {
        lock (_rootsGate)
        {
            _roots.Add(overlay);
        }
    }

    /// <inheritdoc />
    public virtual void Forget(IRootVisualComponent overlay)
    {
        lock (_rootsGate)
        {
            _roots.Remove(overlay);
        }
    }

    private IEnumerable<IRootVisualComponent> Roots()
    {
        lock (_rootsGate)
        {
            return [.. _roots];
        }
    }

    private void RefuseOnceStarted()
    {
        if (_dispatcher.IsClaimed)
        {
            throw new InvalidOperationException(
                "The scene's UI has started: its theme changes by its own command (ThemeManager.SetTheme).");
        }
    }

    // As the instance starts, the theme and variant it was told - or a theme the game set before - worn first, so
    // nothing is restyled: as an application wears its startup theme as it runs.
    private void StartOnTheChosenTheme()
    {
        if (_themes.CurrentTheme != null)
        {
            return;
        }

        var theme = StartingTheme();
        _themes.SetTheme(theme);
        if (!_startupThemeVariant.IsUnspecified && !_themes.SetVariant(_startupThemeVariant))
        {
            throw new InvalidOperationException(
                $"The theme '{theme.Name}' has no variant '{_startupThemeVariant}'. Its variants are: {string.Join(", ", theme.VariantsByKey.Keys)}" +
                (_startupThemeVariant.FollowsSystem ? "; System needs a light and a dark one." : "."));
        }
    }

    // The theme told by name, else by type, else the one the process's application wears, by its name; the platform's
    // own in a process with none.
    private ITheme StartingTheme()
    {
        if (!string.IsNullOrEmpty(_startupThemeName) && _themes[_startupThemeName] is { } named)
        {
            return named;
        }

        if (_startupTheme != null)
        {
            if (_themes.Themes.FirstOrDefault(theme => theme.GetType() == _startupTheme) is { } known)
            {
                return known;
            }

            var own = (ITheme)Activator.CreateInstance(_startupTheme);
            _themes.AddTheme(own.Name, own);
            return own;
        }

        if (UIAppContext.Current?.ThemeManager?.CurrentTheme is { } worn && _themes[worn.Name] is { } same)
        {
            return same;
        }

        return OperatingSystem.IsMacOS() ? _themes.Themes.First(theme => theme is MacOs) : _themes.Themes.First(theme => theme is Fluent);
    }
}
