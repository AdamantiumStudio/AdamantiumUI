using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Navigation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Resources;

namespace Adamantium.XamlTests;

// Shared no-op IUIApplication for tests that only need a live UIAppContext (a resolver + a no-op theme).
// ResourceManager is settable so a test can inject a real dictionary; every other member is inert. A component, as the
// application is, so it can own the application's dictionaries.
internal sealed class FakeApp : AdamantiumComponent, IUIApplication
{
    private readonly IDependencyResolver _resolver;
    private IResourceManager _resources;
    private IThemeManager _themes;
    private IDispatcher _dispatcher = new LoopDispatcher();

    public FakeApp(IDependencyResolver resolver)
    {
        _resolver = resolver;
        MakeContext();
    }

    // The context of the application's windows, made again as a test gives it other themes, resources or a dispatcher.
    public UIContext UIContext { get; private set; }

    private void MakeContext() => UIContext = new UIContext(_dispatcher, _themes, _resources, _resolver, this);
    public IWindow MainWindow { get; set; }
    public IWindow ActiveWindow { get; set; }
    public IReadOnlyList<IWindow> Windows { get; set; } = Array.Empty<IWindow>();
    public INavigationService Navigation => null;
    // Kept by the application's instance, as the real application gives its loop its own.
    public IResourceManager ResourceManager
    {
        get => _resources;
        set
        {
            _resources = value;
            MakeContext();
        }
    }

    // Settable: a theme's PALETTE is reached through the current theme, so a test about resources resolving cannot use
    // an application that has no theme manager at all - it would exercise a path the real application never takes.
    public IThemeManager ThemeManager
    {
        get => _themes;
        set
        {
            _themes = value;
            MakeContext();
        }
    }
    public IGraphicsContext GraphicsContext => null;
    // Only a loop, as an application with no window has: the test works it.
    public IDispatcher Dispatcher
    {
        get => _dispatcher;
        set
        {
            _dispatcher = value;
            MakeContext();
        }
    }
    public void AddWindow(IWindow window) => Windows = [.. Windows, window];
    public void RemoveWindow(IWindow window) => Windows = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(Windows, listed => !ReferenceEquals(listed, window)));
    public void SetActiveWindow(IWindow window) { }
    public void InactivateWindow(IWindow window) { }
    public void ExecuteOnUIThread(Action action) => action();
    public Task ExecuteOnUIThreadAsync(Action action) { action(); return Task.CompletedTask; }
    public bool IsFixedTimeStep { get; set; }
    public double TimeStep => 0;
    public uint DesiredFPS { get; set; }
    public bool DisableRendering { get; set; }
}
