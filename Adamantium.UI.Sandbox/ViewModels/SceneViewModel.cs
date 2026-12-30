using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.Multiverse;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Sandbox.Content;
using Adamantium.UI.Universes;
using Adamantium.UI3D;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Scene tab: the 3D universe behind an overlay menu. The view-model makes the universe as soon as it is made
/// itself, off the UI thread, and the view shows it through <see cref="Universe"/>.</summary>
[ViewModel]
public partial class SceneViewModel : TabPageViewModel
{
    private DispatcherTimer _pulse;

    /// <summary>The universe the view shows; null until it has started.</summary>
    [Bindable] private DemoUniverse _universe;

    /// <summary>Starts the universe at once, off the UI thread - except in the designer, where a preview would make one
    /// per render.</summary>
    public SceneViewModel(IUniverseService universes, IGraphicsDeviceService graphics, IDependencyContainer container)
        : base("Scene")
    {
        if (Design.IsDesignMode)
        {
            return;
        }

        _ = Start(universes, graphics, container);
    }

    [Bindable]
    private Light _light;

    /// <summary>Whether the scene draws only when something changes in it, not every frame the window shows.</summary>
    [Bindable]
    private bool _framesOnDemand = true;

    /// <summary>Whether the scene's frames reach the panel through a shared surface, as from another device, rather
    /// than within the UI's own - to try that path.</summary>
    [Bindable, Affects(nameof(FrameSharing))]
    private bool _framesInSharedSurface;

    /// <summary>How the panel is handed the scene's frames.</summary>
    public FrameSharing FrameSharing => FramesInSharedSurface ? FrameSharing.SharedSurface : FrameSharing.Auto;

    partial void OnFramesOnDemandChanged(bool value)
    {
        if (Universe != null)
        {
            Universe.FrameMode = value ? FrameMode.OnDemand : FrameMode.Continuous;
        }
    }

    /// <summary>The themes the scene's controls can wear. Theirs, apart from the window's: the scene is the game's, and
    /// changes its look only by its own command - this one.</summary>
    [Bindable] private IReadOnlyList<string> _sceneThemes = [];

    /// <summary>The theme the scene's controls wear; chosen, it is put on them.</summary>
    [Bindable] private string _sceneTheme;

    /// <summary>The variants of <see cref="SceneTheme"/>: light, dark, or its own.</summary>
    [Bindable] private IReadOnlyList<string> _sceneVariants = [];

    /// <summary>The variant the scene's controls wear; chosen, it is put on them.</summary>
    [Bindable] private string _sceneVariant;

    // The scene's own instance of the UI, made with the universe.
    private UniverseUI _sceneUI;

    partial void OnSceneThemeChanged(string value)
    {
        if (_sceneUI?.ThemeManager[value] is not { } theme)
        {
            return;
        }

        _sceneUI.ThemeManager.SetTheme(theme);
        SceneVariants = VariantsOf(theme);
        // The variant worn goes on with the new theme when it has one of that name; else the theme's first.
        var variant = SceneVariants.Contains(SceneVariant) ? SceneVariant : SceneVariants.FirstOrDefault();
        if (variant != null)
        {
            _sceneUI.ThemeManager.SetVariant(ThemeVariant.Named(variant));
        }

        SceneVariant = variant;
    }

    partial void OnSceneVariantChanged(string value)
    {
        if (_sceneUI != null && !string.IsNullOrEmpty(value))
        {
            _sceneUI.ThemeManager.SetVariant(ThemeVariant.Named(value));
        }
    }

    private static string[] VariantsOf(ITheme theme) => [.. theme.VariantsByKey.Keys.Select(variant => variant.Key)];

    // The scene starts on the window's theme and variant, said outright, so the selectors show what it wears from the
    // first frame; chosen there, they are the scene's own from then on.
    private UniverseUI MakeSceneUI()
    {
        var shown = UIAppContext.Current?.ThemeManager?.CurrentTheme;
        var ui = new UniverseUI();
        if (shown != null && ui.ThemeManager[shown.Name] is { } same)
        {
            ui.StartupThemeName = same.Name;
            ui.StartupThemeVariant = shown.CurrentVariant;
            _sceneTheme = same.Name;
            _sceneVariants = VariantsOf(same);
            _sceneVariant = shown.CurrentVariant.Key;
        }

        _sceneThemes = [.. ui.ThemeManager.Themes.Select(theme => theme.Name)];
        return ui;
    }

    private async Task Start(IUniverseService universes, IGraphicsDeviceService graphics, IDependencyContainer container)
    {
        try
        {
            _sceneUI = MakeSceneUI();
            RaisePropertyChanged(nameof(SceneThemes));
            RaisePropertyChanged(nameof(SceneTheme));
            RaisePropertyChanged(nameof(SceneVariants));
            RaisePropertyChanged(nameof(SceneVariant));
            var sceneUI = _sceneUI;
            var universe = await universes.CreateUniverseAsync(nameof(DemoUniverse),
                () => new DemoUniverse(graphics, graphics.IsInDebugMode, container).WithUI(sceneUI));
            universe.UseTool(Tool);
            universe.IsSimulationPaused = IsMenuVisible;
            universe.FrameMode = FramesOnDemand ? FrameMode.OnDemand : FrameMode.Continuous;
            Universe = universe;
            Status = SceneStatus.Ready;

            _pulse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.25) };
            _pulse.Tick += OnPulse;
            _pulse.Start();
        }
        catch (Exception exception)
        {
            LoadError = exception.GetBaseException().Message;
            Status = SceneStatus.StartFailed;
            Console.WriteLine(exception);
        }
    }

    /// <summary>What the UNIVERSE's own rendering could sustain, and what one of its frames costs. Not the rate the panel
    /// ticks it at - hosted, that would only ever report the interface.</summary>
    [Bindable] private float _fps;

    [Bindable] private double _frameCostMs;

    /// <summary>How fast the camera travels through the world, in meters per second.</summary>
    [Bindable] private double _cameraSpeed = 4;

    // What we last handed the camera. The universe doubles and halves the velocity on its own keys (numpad + / -), so
    // anything else found there came from the keyboard and the box should follow it rather than fight it.
    private double _handed = 4;

    // Where the camera stood the first time we saw it. Remembered rather than assumed: whatever the engine placed it
    // at IS home, and that is the one place a lost person can be put back.
    private WorldPosition? _home;
    private QuaternionF _homeRotation;

    private void OnPulse(object sender, EventArgs e)
    {
        if (_universe == null) return;

        Fps = _universe.RenderFps;
        FrameCostMs = _universe.DrawTimeMs;
        SyncLight();

        if (_universe.MainOutput?.Camera is not { } camera) return;

        if (_home == null)
        {
            _home = camera.Owner.Transform.Position;
            _homeRotation = camera.Rotation;

            // The camera exists now, so the speed the tab is showing becomes the speed it actually travels at.
            camera.Velocity = CameraSpeed;
            _handed = CameraSpeed;
            return;
        }

        if (Math.Abs(camera.Velocity - _handed) < 1e-9) return;

        _handed = camera.Velocity;
        CameraSpeed = camera.Velocity;
    }

    /// <summary>Puts the camera back where it started - the way out of being lost in a world with no landmarks.</summary>
    [Command] private void ResetCamera()
    {
        if (_home is not { } home || _universe?.MainOutput?.Camera is not { } camera) return;

        // Flown, not teleported - and the rotation first, because both share the field that records where the travel
        // started. The orientation gizmo mirrors the camera, so it swings back along with it.
        camera.RotateAroundSelectedObject(_homeRotation, ResetMilliseconds);
        camera.MoveTo(home, ResetMilliseconds);
    }

    private const int ResetMilliseconds = 500;

    partial void OnCameraSpeedChanged(double value)
    {
        _handed = value;

        if (_universe?.MainOutput?.Camera is { } camera) camera.Velocity = value;
    }

    /// <summary>The tool the mouse works with in the universe.</summary>
    [Bindable, Affects(nameof(IsSelecting), nameof(IsMoving), nameof(IsRotating), nameof(IsScaling), nameof(IsMovingPivot))]
    private EditTool _tool = EditTool.Select;

    public bool IsSelecting
    {
        get => Tool == EditTool.Select;
        set => Choose(EditTool.Select, value);
    }

    public bool IsMoving
    {
        get => Tool == EditTool.Move;
        set => Choose(EditTool.Move, value);
    }

    public bool IsRotating
    {
        get => Tool == EditTool.Rotate;
        set => Choose(EditTool.Rotate, value);
    }

    public bool IsScaling
    {
        get => Tool == EditTool.Scale;
        set => Choose(EditTool.Scale, value);
    }

    public bool IsMovingPivot
    {
        get => Tool == EditTool.Pivot;
        set => Choose(EditTool.Pivot, value);
    }

    private void Choose(EditTool tool, bool chosen)
    {
        if (chosen)
        {
            Tool = tool;
        }
    }

    partial void OnToolChanged(EditTool value)
    {
        _universe?.UseTool(value);
    }

    /// <summary>Whether a light is selected, so the panel shows its settings.</summary>
    [Bindable] private bool _hasSelectedLight;

    [Bindable] private LightType _selectedLightType;

    /// <summary>Whether the selected light has a range: every kind but a directional one.</summary>
    [Bindable] private bool _hasRange;

    [Bindable] private bool _isSpotSelected;

    [Bindable] private double _lightIntensity = 1;

    [Bindable] private double _lightRange = 8;

    /// <summary>The whole opening of the selected spot light's cone, in degrees.</summary>
    [Bindable] private double _coneAngle = 60;

    [Command] private void AddPointLight() => AddLight(LightType.Point);

    [Command] private void AddSpotLight() => AddLight(LightType.Spot);

    [Command] private void AddDirectionalLight() => AddLight(LightType.Directional);

    [Command] private void RemoveLight()
    {
        _universe?.RemoveSelectedLight();
        Light = null;
        HasSelectedLight = false;
    }

    private void AddLight(LightType type)
    {
        if (_universe == null)
        {
            Status = SceneStatus.NotReady;
            return;
        }

        Show(_universe.AddLight(type).GetComponent<Light>());
    }

    private void SyncLight()
    {
        var light = _universe.SelectedLight;
        if (light == null)
        {
            Light = null;
            HasSelectedLight = false;
            return;
        }

        if (light != Light || Math.Abs(light.Range - LightRange) > 1e-4 || Math.Abs(ConeOf(light) - ConeAngle) > 1e-3)
        {
            Show(light);
        }
    }

    private void Show(Light light)
    {
        Light = null;
        SelectedLightType = light.Type;
        HasRange = light.Type != LightType.Directional;
        IsSpotSelected = light.Type == LightType.Spot;
        LightIntensity = light.Intensity;
        LightRange = light.Range;
        ConeAngle = ConeOf(light);
        HasSelectedLight = true;
        Light = light;
    }

    private static double ConeOf(Light light)
    {
        return float.RadiansToDegrees(light.OuterSpotAngle) * 2;
    }

    partial void OnLightIntensityChanged(double value)
    {
        _light?.Intensity = (float)Math.Max(value, 0);
    }

    partial void OnLightRangeChanged(double value)
    {
        if (_light != null)
        {
            _light.Range = (float)Math.Max(value, 0.01);
        }
    }

    partial void OnConeAngleChanged(double value)
    {
        if (_light != null)
        {
            _light.OuterSpotAngle = (float)double.DegreesToRadians(Math.Clamp(value, 2, 179) / 2);
        }
    }

    /// <summary>While the menu is open the game is paused; the scene is still drawn.</summary>
    [Bindable, Affects(nameof(MouseLookEnabled))] private bool _isMenuVisible = true;

    /// <summary>Mouse-look is allowed only while the menu is HIDDEN - so a click on the panel with the menu up doesn't
    /// grab and hide the cursor. Bound to the panel's IsMouseLookEnabled.</summary>
    public bool MouseLookEnabled => !IsMenuVisible;

    [Command] private void ToggleMenu() => IsMenuVisible = !IsMenuVisible;

    partial void OnIsMenuVisibleChanged(bool value)
    {
        if (_universe != null)
        {
            _universe.IsSimulationPaused = value;
        }
    }

    /// <summary>Where the universe and its model stand, which model that is, and why it failed if it did.</summary>
    [Bindable] private SceneStatus _status = SceneStatus.Starting;

    [Bindable] private string _model = "F-15C Eagle";

    [Bindable] private string _loadError;

    [Command] private Task LoadF15() => Load(SandboxContentAssets.Models.F15C.F_15C_Eagle_dae, "F-15C Eagle");

    [Command] private Task LoadMonkey() => Load(SandboxContentAssets.Models.Monkey.Monkey_dae, "Monkey");

    private async Task Load(string path, string name)
    {
        if (_universe == null)
        {
            Status = SceneStatus.NotReady;
            return;
        }

        Model = name;
        Status = SceneStatus.Loading;
        try
        {
            await _universe.LoadAndAddModel(path, name);
            Status = SceneStatus.Loaded;
        }
        catch (Exception exception)
        {
            // Otherwise the line would sit at "Loading …" while the cause went into an unobserved Task
            LoadError = exception.GetBaseException().Message;
            Status = SceneStatus.Failed;
            Console.WriteLine(exception);
        }
    }
}
