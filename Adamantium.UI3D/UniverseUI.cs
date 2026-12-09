using System.Diagnostics;
using Adamantium.ECS;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;

namespace Adamantium.UI3D;

/// <summary>The instance of the UI a universe's scene controls live in: their loop - run by the universe's frames, on its
/// thread - and the themes and resources they wear. It starts on the theme the process's application wears, or the
/// platform's in a process with none - a game's -, and changes only by its own command: the editor's theme changing
/// leaves the scene as it is. Open to be extended: a game gives the world its own, under <see cref="IUniverseUI"/>, before
/// its first scene control is shown.</summary>
public class UniverseUI : IUniverseUI
{
    // As the application's frames: a stall moves animations by a sliver only, and teardowns are paid a bounded number at
    // a time and never on a stall.
    private const double StallFrameSeconds = 1.0 / 20.0;
    private const double StallAnimationStep = 0.004;
    private const int DiscardReleasesPerFrame = 128;

    private readonly LoopDispatcher _dispatcher = new();
    private readonly ThemeManager _themes;
    // What the scene's controls are drawn in - one overlay for each of the universe's outputs - which a swap restyles.
    private readonly List<IRootVisualComponent> _roots = [];
    private readonly Lock _rootsGate = new();
    private readonly Stopwatch _clock = new();
    // The universe's thread's own context, given back as each frame ends.
    private SynchronizationContext _contextBefore;

    public UniverseUI()
    {
        var loop = _dispatcher.Loop;
        var resources = new ResourceManager { Loop = loop };
        _themes = new ThemeManager(resources, Roots);
        loop.ResourceManager = resources;
        loop.ThemeManager = _themes;
        foreach (Theme theme in new Theme[] { new Fluent(), new Graphite(), new MacOs() })
        {
            _themes.AddTheme(theme.Name, theme);
        }

        _themes.SetTheme(StartingTheme());
    }

    /// <inheritdoc />
    public IThemeManager ThemeManager => _themes;

    /// <inheritdoc />
    public IResourceManager ResourceManager => _themes.ResourceManager;

    /// <inheritdoc />
    public IDispatcher Dispatcher => _dispatcher;

    /// <summary>The instance of <paramref name="world"/>'s universe, made on its first asking - where a game changes the
    /// theme its scene's controls wear.</summary>
    public static IUniverseUI Of(EntityWorld world) =>
        world.Satellites.GetOrAdd<IUniverseUI>(static () => new UniverseUI());

    /// <inheritdoc />
    /// <remarks>As the application begins a frame of its loop: the universe's thread takes the loop on the first one and
    /// works as the loop's until the frame ends - what is made there answers there - then the loop runs what was posted
    /// to it, plays its animations and lets go of what was discarded.</remarks>
    public virtual void BeginFrame()
    {
        var loop = _dispatcher.Loop;
        if (!loop.IsClaimed)
        {
            loop.Claim();
            _clock.Start();
        }

        _contextBefore = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new LoopSynchronizationContext(loop));
        var step = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        loop.Drain();
        loop.Animations.Tick(step < StallFrameSeconds ? step : StallAnimationStep);
        if (step < StallFrameSeconds)
        {
            loop.Discards.Drain(DiscardReleasesPerFrame);
        }
    }

    /// <inheritdoc />
    /// <remarks>As the application ends a cycle: the animations the render thread plays start, what waits on a recorded
    /// frame - a theme swap putting its busy look up first - goes on, and the thread is its own again.</remarks>
    public virtual void EndFrame()
    {
        var loop = _dispatcher.Loop;
        loop.Compositor.StartPending();
        loop.Compositor.EndFrame();
        loop.RenderMarks.EndFrame();
        loop.Compositor.FrameRecorded();
        SynchronizationContext.SetSynchronizationContext(_contextBefore);
        _contextBefore = null;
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

    // The theme the process's application wears, by its name; the platform's own in a process with none.
    private ITheme StartingTheme()
    {
        if (UIAppContext.Current?.ThemeManager?.CurrentTheme is { } worn && _themes[worn.Name] is { } same)
        {
            return same;
        }

        return OperatingSystem.IsMacOS() ? _themes.Themes.First(theme => theme is MacOs) : _themes.Themes.First(theme => theme is Fluent);
    }
}
