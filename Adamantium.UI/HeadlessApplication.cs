using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Navigation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;

namespace Adamantium.UI;

/// <summary>An application with no window of the system and no loop of its own: resources, a theme with its style sets -
/// everything a tree needs to be styled and laid out. A headless test builds its windows in one; a game's process with no
/// application of its own holds the scene's controls in one. Starting one makes it the current application; a test starts
/// a fresh one for each test.</summary>
public sealed class HeadlessApplication : IUIApplication, IWindowPlatformService
{
    private readonly AdamantiumDependencyContainer _container = new();
    private readonly ThemeManager _themes;

    private HeadlessApplication()
    {
        ResourceManager = new ResourceManager();
        // What a closed window asks for on its way out, as UIApplication registers it.
        IDependencyContainer container = _container;
        container.RegisterInstance<IDependencyResolver>(container);
        container.RegisterSingleton<IRegionManager, RegionManager>();
        _themes = new ThemeManager(ResourceManager, () => _windows);
        UIContext = IUIContext.Create(Dispatcher, _themes, ResourceManager, new DragSession(), _container, this);
        UIAppContext.Initialize(this, this);
        UIAppContext.Replace(this, this);
    }

    /// <summary>Starts a headless application on the theme <typeparamref name="TTheme"/> - the one the application under
    /// test starts on - and makes it the current one.</summary>
    public static HeadlessApplication Start<TTheme>() where TTheme : ITheme, new()
    {
        var application = new HeadlessApplication();
        application.UseTheme(new TTheme());
        return application;
    }

    /// <summary>Switches to <paramref name="theme"/>, made while this application is the current one.</summary>
    public void UseTheme(ITheme theme) => UIContext.RunAsTheLoop(() =>
    {
        _themes.AddTheme(theme.Name, theme);
        _themes.SetTheme(theme);
    });

    /// <summary>Where the application's own resources go:
    /// <see cref="IResourceManager.AddSource(IAdamantiumComponent, Type, ResourceScope)"/> them as the application
    /// does.</summary>
    public IResourceManager ResourceManager { get; }

    /// <summary>The themes; style sets the application adds at start go here too.</summary>
    public IThemeManager ThemeManager => _themes;

    public IWindow MainWindow { get; set; }

    public IWindow ActiveWindow => null;

    // Listed by whoever brings a window up, as a platform window lists itself: a theme swap and a new language reach them.
    private readonly List<IWindow> _windows = [];

    public IReadOnlyList<IWindow> Windows => _windows;

    public INavigationService Navigation => null;

    public IGraphicsContext GraphicsContext => null;

    /// <summary>Worked by whoever drains it - a test, or the thread drawing a game's scene.</summary>
    public IDispatcher Dispatcher { get; } = new UIDispatcher();

    public IUIContext UIContext { get; }

    public bool IsFixedTimeStep { get; set; }

    public double TimeStep => 0;

    public uint DesiredFPS { get; set; }

    public bool DisableRendering { get; set; } = true;

    /// <summary>None: a headless window has no window of the system behind it.</summary>
    public IWindowWorkerService GetWindowWorker(IUIContext uiContext, IWindowSystem windowSystem) => null;

    public void AddWindow(IWindow window)
    {
        if (_windows.Contains(window))
        {
            return;
        }

        _windows.Add(window);
        window.UpdateLanguage();
    }

    public void RemoveWindow(IWindow window) => _windows.Remove(window);

    public void SetActiveWindow(IWindow window)
    {
    }

    public void InactivateWindow(IWindow window)
    {
    }

    /// <summary>None: what is asked of the window system runs at once.</summary>
    public IWindowSystem WindowSystem { get; } = new NoWindowSystem();
}
