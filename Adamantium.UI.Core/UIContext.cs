using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Localization;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Core;

/// <summary>The UI context: its parts made on its dispatcher, each reaching its siblings through it.</summary>
internal sealed class UIContext : IUIContext
{
    private readonly IDependencyResolver _services;
    // The parts higher layers keep per context, by their type.
    private readonly Dictionary<Type, object> _parts = [];
    private readonly CommandRequery _requery;
    private readonly ConvertedValues _converted = new();
    private readonly SemaphoreSlim _backgroundBuilds = new(1, 1);
    private readonly ConditionalWeakTable<IUIComponent, LayoutManager> _layoutManagers = new();
    private readonly LanguageFollowers _languageFollowers = new();
    private readonly List<WeakReference<FundamentalUIComponent>> _systemFollowers = new();
    private readonly ConditionalWeakTable<Brush, object> _brushesWithOwners = new();

    public UIContext(IDispatcher dispatcher, IThemeManager themes, IResourceManager resources,
        IDependencyResolver services, IUIApplication application)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        Dispatcher = dispatcher;
        ThemeManager = themes;
        ResourceManager = resources;
        _services = services;
        UIApplication = application;

        Bindings = new BindingUpdateQueue(this);
        RenderMarks = new RenderMarks(this);
        Compositor = new Compositor(this);
        Animations = new AnimationManager(this);
        _requery = new CommandRequery(this);
        Discards = new DiscardQueue(this);
        Parked = new ParkedVisuals();
        Keyboard = new KeyboardDevice();
        Focus = new KeyboardFocus(Keyboard);
        Pointers = new PointerDevice(Discards, Focus);
        if (resources != null)
        {
            resources.Dispatcher = dispatcher;
        }

        if (themes is ThemeManager manager)
        {
            manager.Context = this;
        }

        SynchronizationContext = new UISynchronizationContext(this);

        // What the whole process tells - the OS turning dark, the language changing - each context takes on its own
        // UI thread, for its own trees.
        ProcessWideChanges.Hear(this);
    }

    public SynchronizationContext SynchronizationContext { get; }

    public IDispatcher Dispatcher { get; }

    public IUIApplication UIApplication { get; }

    public IThemeManager ThemeManager { get; }

    public IResourceManager ResourceManager { get; }

    public BindingUpdateQueue Bindings { get; }

    public RenderMarks RenderMarks { get; }

    public Compositor Compositor { get; }

    public AnimationManager Animations { get; }

    public DiscardQueue Discards { get; }

    public ParkedVisuals Parked { get; }

    public PointerDevice Pointers { get; }

    public CursorState CursorState { get; } = new();

    public KeyboardDevice Keyboard { get; }

    public KeyboardFocus Focus { get; }

    public event Action<LayoutManager> LayoutSettled;

    public T Part<T>() where T : class, new()
    {
        lock (_parts)
        {
            if (!_parts.TryGetValue(typeof(T), out var part))
            {
                part = new T();
                _parts.Add(typeof(T), part);
            }

            return (T)part;
        }
    }

    public T Resolve<T>(string name = "") => _services == null ? default : (T)_services.Resolve(typeof(T), name);

    public object Resolve(Type type, string name = "") => _services?.Resolve(type, name);

    CommandRequery IUIContext.Requery => _requery;

    ConvertedValues IUIContext.Converted => _converted;

    SemaphoreSlim IUIContext.BackgroundBuilds => _backgroundBuilds;

    ConditionalWeakTable<IUIComponent, LayoutManager> IUIContext.LayoutManagers => _layoutManagers;

    LanguageFollowers IUIContext.LanguageFollowers => _languageFollowers;

    List<WeakReference<FundamentalUIComponent>> IUIContext.SystemFollowers => _systemFollowers;

    ConditionalWeakTable<Brush, object> IUIContext.BrushesWithOwners => _brushesWithOwners;

    void IUIContext.NotifyLayoutSettled(LayoutManager manager) => LayoutSettled?.Invoke(manager);
}
