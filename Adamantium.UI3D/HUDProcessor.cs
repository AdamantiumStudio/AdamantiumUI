using System.Reflection;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering;
using Serilog;

[assembly: SceneRenderingProcessor(typeof(Adamantium.UI3D.HUDProcessor))]

namespace Adamantium.UI3D;

/// <summary>Draws the HUD (<see cref="Hud"/>) of its output over everything the output shows - the scene, its controls,
/// the tools - laid out over the whole output as a window's content is, its view model taken as a window's view takes
/// its own (<c>x:ViewModel</c>). The HUD is the one the output's scene starts with (<see cref="Scene.Hud"/>), else the one
/// the game's code starts with in any scene (<see cref="StartupHudAttribute"/>). Under it lies the HUD of what the
/// player is in charge of in the scene (<see cref="Scene.PlayerControlled"/>), whichever camera is looked through; it
/// comes and goes with the player. With none of them, the processor draws nothing and costs nothing. Its mouse and keys
/// reach the HUD as they reach the scene's controls. Over a frame drawn smaller than it is shown, the HUD is drawn at
/// the size shown (<see cref="UniverseOutput.ShownSize"/>), as sharp as a window's content; what other tools draw on
/// top of all then lies under it. One for each output, attached as the output is.</summary>
public sealed class HUDProcessor : RenderingProcessor, IShownFrameDrawer
{
    private IUniverseUI _ui;
    private SceneControlsInput _input;
    private IUniverseWatcher _frames;
    private RenderUnitFactory _units;
    private RenderCache _drawing;
    private RenderDirtyScope _marks = new();
    private volatile bool _draws;
    // The size the HUD is drawn at in this frame, and whether that is apart from the frame, over it as it is shown.
    private OutputSize _size;
    private bool _drawsApart;
    private ShownFrame _shownFrame;
    private Action _render;
    private SceneOverlay _overlay;
    // The code and the scene's HUD the startup HUD was looked up by, and what was found.
    private IReadOnlyList<Assembly> _lookedIn;
    private string _sceneHudLookedUp;
    private Type _startup;
    private HudLayer _games = new();
    // What the HUD of what the player is in charge of was looked up by, and what was found.
    private IReadOnlyList<Assembly> _playedLookedIn;
    private string _playedHudLookedUp;
    private string _standardLookedUp;
    private Type _playedHud;
    private HudLayer _played = new();

    /// <summary>Over everything an output draws: last but the editor's tools drawn on top of all.</summary>
    public override int Order => int.MaxValue - 1;

    /// <summary>Whether the HUD is shown only while a game plays the output's scene (<see cref="Scene.IsPlayed"/>): in
    /// an editor's views, where the scene is edited between the games played on it. A game's own output shows it always.
    /// </summary>
    public bool ShowsOnlyWhilePlayed { get; init; }

    /// <summary>How far in from the output's edges the HUD is laid out: clear of what the output's own host draws over
    /// the scene there, as an editor's view its tool bars. None for a game's own output.</summary>
    public Thickness Inset { get; init; }

    /// <summary>The scene's or the game's HUD shown on the output; null while none is.</summary>
    public Hud Shown => _games.Shown;

    /// <summary>The HUD shown on the output of what the player is in charge of; null while none is.</summary>
    public Hud ShownOfPlayed => _played.Shown;

    protected override void CreateDeviceResources()
    {
        DisposeResources();
        TakeUniverseUI();
        EntityWorld?.Satellites.TryGet(out _frames);
        _units = new RenderUnitFactory(GraphicsDevice, new ResourceFactory(GraphicsDeviceService), UIDepthTest.PaintOrder);
        _drawing = new RenderCache(new DrawingContext(), _units) { Dirty = _marks };
        _marks.MarkStructural();
        Window.ShownFrameDrawer = this;
        base.CreateDeviceResources();
    }

    protected override void ReleaseDeviceResources()
    {
        DisposeResources();
        base.ReleaseDeviceResources();
    }

    protected override void OnDetached()
    {
        DisposeResources();
        Forget();
        if (ReferenceEquals(Window.ShownFrameDrawer, this))
        {
            Window.ShownFrameDrawer = null;
        }

        base.OnDetached();
    }

    /// <summary>Has the HUD laid out over the output and recorded, in the frame of the universe's instance of the UI, before
    /// the frame's rendering begins: made once the code names it, taken away once it names none. At a breakpoint only the
    /// last record is drawn.</summary>
    public override void PreRender()
    {
        var camera = Window?.Camera;
        var drawing = _drawing;
        if (camera == null || drawing == null || _ui is not { } ui)
        {
            return;
        }

        if (EntityWorld.ServiceManager.DrawsAtBreakpoint)
        {
            drawing.PreRender();
            return;
        }

        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ui.UIContext.SynchronizationContext);
        try
        {
            if (!Follow(ui))
            {
                _draws = false;
                ReleaseShownFrame();
                return;
            }

            _size = Window.ShownSize;
            // The panel's size as it is now: none once it is collapsed, with a frame of the size before still drawn.
            _drawsApart = _size is { Width: > 0, Height: > 0 } && _size.PixelsPerPoint > camera.PixelsPerPoint;
            if (!_drawsApart)
            {
                _size = new OutputSize(camera.Width, camera.Height, camera.PixelsPerPoint);
                ReleaseShownFrame();
            }

            var scale = _size.PixelsPerPoint;
            _overlay.RenderScale = scale;
            _overlay.UpdateLayout(_size.Width / scale, _size.Height / scale);
            ui.UIContext.Pointers.RefreshPointerOver(_overlay);
            drawing.RecordFrame(_overlay);
            _draws = true;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }

        drawing.ApplyFrame();
        if (drawing.NeedsTransformRebake)
        {
            drawing.ProcessCommands(drawing.AppliedProjection, _size.PixelsPerPoint);
        }

        drawing.PreRender();
    }

    public override void Draw(AppTime appTime)
    {
        if (Window?.Camera == null)
        {
            return;
        }

        FontAtlasStore.PumpReadyGlyphs();
        if (!_drawsApart)
        {
            Render();
        }

        // Letters still being made were left out: drawn again as they land, as a window is.
        if (_draws && FontAtlasStore.HasPendingGlyphs)
        {
            _frames?.Invalidate(Window);
        }
    }

    /// <summary>The frame as large as it is shown with the HUD over it, when that is larger than it is drawn; else
    /// null: the HUD is in the frame already, or there is none.</summary>
    public ITexture DrawShownFrame()
    {
        if (!IsEnabled || !_draws || !_drawsApart || _drawing == null)
        {
            return null;
        }

        _shownFrame ??= new ShownFrame(GraphicsDevice);
        return _shownFrame.Draw(Window, _size, _render ??= Render);
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // The HUDs named now, made and shown on the output; those named no more let go of. True while one is shown.
    private bool Follow(IUniverseUI ui)
    {
        var shows = !ShowsOnlyWhilePlayed || Scene is { IsPlayed: true };
        var startup = shows ? StartupHud() : null;
        var played = shows ? PlayedHud() : null;
        if (_games.Differs(startup) || _played.Differs(played))
        {
            if (_overlay == null)
            {
                _overlay = new SceneOverlay { UIContext = ui.UIContext, FillsView = true, Inset = Inset };
                _overlay.ClaimRenderScope(_marks);
                ui.Show(_overlay);
                _input?.Show(_overlay, Window);
            }

            if (_played.Differs(played))
            {
                _played.Show(played, _overlay, isUnder: true);
            }

            if (_games.Differs(startup))
            {
                _games.Show(startup, _overlay, isUnder: false);
            }
        }

        return Shown != null || ShownOfPlayed != null;
    }

    // The HUD of what the player is in charge of: its own, of the world's code, else the one it comes with, whose
    // assembly is brought in for it. Looked up again once the code is replaced or another is named.
    private Type PlayedHud()
    {
        if (Scene?.PlayerControlled is not { } played)
        {
            return null;
        }

        var hasCode = EntityWorld.Satellites.TryGet(out IWorldCode worldCode);
        var code = hasCode ? worldCode.Assemblies : [];
        if (ReferenceEquals(code, _playedLookedIn) && played.Hud == _playedHudLookedUp
            && played.StandardHud == _standardLookedUp)
        {
            return _playedHud;
        }

        _playedLookedIn = code;
        _playedHudLookedUp = played.Hud;
        _standardLookedUp = played.StandardHud;
        _playedHud = null;
        if (played.Hud is { Length: 0 })
        {
            return null;
        }

        if (played.Hud != null)
        {
            _playedHud = hasCode ? worldCode.FindType<Hud>(played.Hud) : null;
            if (_playedHud != null)
            {
                return _playedHud;
            }

            Log.Logger.Warning("The HUD {Hud} of {Entity} is not of the game's code: the one it comes with is shown",
                played.Hud, played.Owner.Name);
        }

        if (played.StandardHud != null)
        {
            var standard = Type.GetType(played.StandardHud, throwOnError: false);
            _playedHud = typeof(Hud).IsAssignableFrom(standard) ? standard : null;
        }

        return _playedHud;
    }

    // The scene's startup HUD, else the game's, of the world's code: looked up again once the code is replaced or the
    // scene names another.
    private Type StartupHud()
    {
        var hasCode = EntityWorld.Satellites.TryGet(out IWorldCode worldCode);
        var code = hasCode ? worldCode.Assemblies : [];
        var sceneHud = Scene?.Hud;
        if (ReferenceEquals(code, _lookedIn) && sceneHud == _sceneHudLookedUp)
        {
            return _startup;
        }

        _lookedIn = code;
        _sceneHudLookedUp = sceneHud;
        _startup = null;
        if (hasCode && !string.IsNullOrEmpty(sceneHud))
        {
            _startup = worldCode.FindType<Hud>(sceneHud);
            if (_startup != null)
            {
                return _startup;
            }

            Log.Logger.Warning("The scene's HUD {Hud} is not of the game's code: the game's own is shown", sceneHud);
        }

        foreach (var assembly in code)
        {
            if (assembly.GetCustomAttribute<StartupHudAttribute>()?.Hud is { } hud && typeof(Hud).IsAssignableFrom(hud))
            {
                _startup = hud;
                break;
            }
        }

        return _startup;
    }

    private void TakeUniverseUI()
    {
        if (_ui != null || EntityWorld == null)
        {
            return;
        }

        if (EntityWorld.Satellites.TryGet(out IUniverseUI ui))
        {
            _ui = ui;
            EntityWorld.Satellites.TryGet(out _input);
            return;
        }

        Log.Logger.Warning("The universe was made with no instance of the UI (WithUI): its HUD is not drawn");
    }

    private void Render()
    {
        var drawing = _drawing;
        if (!_draws || drawing == null)
        {
            return;
        }

        var device = GraphicsDevice;
        var scissor = device.CurrentScissors[0];
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        var depthCompare = device.DepthCompareFunction;
        var blend = device.ColorBlendEnabled;
        var blendEquation = device.ColorBlendEquation;
        var colorWrite = device.ColorComponentFlags;
        var topology = device.PrimitiveTopology;
        var restart = device.PrimitiveRestartEnable;
        try
        {
            // Over all of it, whatever stands nearer in the scene: painted in order, as a window is.
            DepthTesting.Apply(device, UIDepthTest.PaintOrder);
            drawing.Render(device, scissor);
        }
        finally
        {
            device.SetScissors(scissor);
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
            device.DepthCompareFunction = depthCompare;
            device.ColorBlendEnabled = blend;
            device.ColorBlendEquation = blendEquation;
            device.ColorComponentFlags = colorWrite;
            device.PrimitiveTopology = topology;
            device.PrimitiveRestartEnable = restart;
        }
    }

    private void DisposeResources()
    {
        _drawing?.DisposeDeviceResources();
        _units?.Dispose();
        ReleaseShownFrame();
        _drawing = null;
        _units = null;
        _draws = false;
    }

    private void ReleaseShownFrame()
    {
        _shownFrame?.Dispose();
        _shownFrame = null;
    }

    // The HUD let go of on the universe's thread, and its marks with it: attached again, the processor makes it anew.
    private void Forget()
    {
        var overlay = _overlay;
        var games = _games;
        var played = _played;
        var marks = _marks;
        _games = new HudLayer();
        _played = new HudLayer();
        _marks = new RenderDirtyScope();
        _overlay = null;
        _lookedIn = null;
        _playedLookedIn = null;
        if (_ui is not { } ui || overlay == null)
        {
            return;
        }

        ui.Forget(overlay);
        var input = _input;
        ui.Dispatcher.Invoke(() =>
        {
            input?.Forget(overlay);
            overlay.Children.Clear();
            games.Release();
            played.Release();
            marks.Retire();
        });
    }
}
