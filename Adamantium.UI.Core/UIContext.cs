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

/// <summary>The context a set of UI trees lives in - the application's windows one, a universe's scene controls another
/// - and never shares with another: the dispatcher that brings work to its threads, its themes and resources, its
/// bindings, render marks, animations and the elements it lets go of. Set on a root and inherited by its whole tree
/// (<see cref="FundamentalUIComponent.UIContext"/>), as the data context is.</summary>
public sealed class UIContext
{
    private readonly IDependencyResolver _resolver;

    /// <summary>A context of its own on <paramref name="dispatcher"/>'s threads, wearing <paramref name="themes"/>. Its
    /// services come from <paramref name="resolver"/>, the application that made it, if any, is
    /// <paramref name="application"/>.</summary>
    public UIContext(IDispatcher dispatcher, IThemeManager themes, IResourceManager resources,
        IDependencyResolver resolver = null, IUIApplication application = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        Dispatcher = dispatcher;
        ThemeManager = themes;
        ResourceManager = resources;
        _resolver = resolver;
        UIApplication = application;

        var loop = dispatcher.Loop;
        Bindings = new BindingUpdateQueue(this);
        RenderMarks = new RenderMarks(this);
        Compositor = new Compositor(this);
        Animations = new AnimationManager(this);
        Requery = new CommandRequery(this);
        Discards = new DiscardQueue(this);
        Parked = new ParkedVisuals();
        if (resources != null)
        {
            resources.Loop = loop;
        }

        if (themes is ThemeManager manager)
        {
            manager.Context = this;
        }

        // The context whose trees the loop's thread works: what has only that thread finds it there.
        loop.Context = this;

        // What the whole process tells - the OS turning dark, the language changing - each context takes on its own
        // thread, for its own trees.
        ProcessWideChanges.Hear(this);
    }

    // Everything of the shared context but its dispatcher and services: a window shown on the same trees' thread through
    // a connection of its own, as the splash window is.
    private UIContext(UIContext shared, IDispatcher dispatcher, IDependencyResolver resolver)
    {
        Dispatcher = dispatcher;
        ThemeManager = shared.ThemeManager;
        ResourceManager = shared.ResourceManager;
        _resolver = resolver;
        UIApplication = shared.UIApplication;
        Bindings = shared.Bindings;
        RenderMarks = shared.RenderMarks;
        Compositor = shared.Compositor;
        Animations = shared.Animations;
        Requery = shared.Requery;
        Discards = shared.Discards;
        Parked = shared.Parked;
        Converted = shared.Converted;
        BackgroundBuilds = shared.BackgroundBuilds;
        LayoutManagers = shared.LayoutManagers;
        LanguageFollowers = shared.LanguageFollowers;
        SystemFollowers = shared.SystemFollowers;
        BrushesWithOwners = shared.BrushesWithOwners;
        _sharedSettled = shared;
    }

    // The context whose layout-settled event this one raises: its own, or the one it shares the trees with.
    private readonly UIContext _sharedSettled;

    /// <summary>A context with everything of this one - themes, resources, bindings, animations - but its dispatcher
    /// and the services it resolves: for a window on the same trees' thread that talks to the desktop its own way.
    /// </summary>
    public UIContext SharedThrough(IDispatcher dispatcher, IDependencyResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        return new UIContext(this, dispatcher, resolver);
    }

    /// <summary>The context whose trees the calling thread works, as its loop tells; none off any loop.</summary>
    public static UIContext OfThisThread => DispatcherLoop.OfThisThread?.Context;

    /// <summary>Brings work to the context's threads: the trees' loop, and the desktop's where there is one.</summary>
    public IDispatcher Dispatcher { get; }

    /// <summary>The application that made the context; none for a universe's scene controls in a game.</summary>
    public IUIApplication UIApplication { get; }

    /// <summary>The themes the context's trees wear: its own - another context's theme changing leaves it as it is.
    /// </summary>
    public IThemeManager ThemeManager { get; }

    /// <summary>The resources the context's trees find theirs in, given with its <see cref="ThemeManager"/>.</summary>
    public IResourceManager ResourceManager { get; }

    /// <summary>The context's bindings waiting to push their values to their targets, applied before each layout pass.
    /// </summary>
    public BindingUpdateQueue Bindings { get; }

    /// <summary>The render marks of the context's trees: their scopes, their clear, and their frame.</summary>
    public RenderMarks RenderMarks { get; }

    /// <summary>The animations of the context's trees the render thread plays, and the number of the frame being built.
    /// </summary>
    public Compositor Compositor { get; }

    /// <summary>The context's animations and tickers, advanced once a frame.</summary>
    public AnimationManager Animations { get; }

    /// <summary>The context's discarded elements, released in batches between its frames.</summary>
    public DiscardQueue Discards { get; }

    /// <summary>The views the context keeps between visits (<c>x:KeepAlive</c>).</summary>
    public ParkedVisuals Parked { get; }

    /// <summary>The context's ask for its command sources to ask their commands again.</summary>
    internal CommandRequery Requery { get; }

    /// <summary>The values the context's bindings converted, kept per source.</summary>
    internal ConvertedValues Converted { get; } = new();

    /// <summary>The context's background builds of views (a deferred content's template), one at a time: a build left
    /// behind is posted for adoption before the next starts, so the next can take up the parked one instead.</summary>
    internal SemaphoreSlim BackgroundBuilds { get; } = new(1, 1);

    /// <summary>The layout managers of the context's roots, kept weakly by root so they go with their trees.</summary>
    internal ConditionalWeakTable<IUIComponent, LayoutManager> LayoutManagers { get; } = new();

    /// <summary>The bindings of the context that write again when the language changes.</summary>
    internal LanguageFollowers LanguageFollowers { get; } = new();

    /// <summary>The elements of the context that asked to follow the OS appearance (<c>ThemeContext.Variant</c> System),
    /// held weakly: restyled on its loop when it changes.</summary>
    internal List<WeakReference<FundamentalUIComponent>> SystemFollowers { get; } = new();

    /// <summary>The brushes the context's elements paint with, held weakly: a theme swap here sweeps from them the
    /// elements of this context that are gone.</summary>
    internal ConditionalWeakTable<Brush, object> BrushesWithOwners { get; } = new();

    /// <summary>Raised after a layout pass of one of the context's trees found nothing to do: that tree has settled.
    /// </summary>
    public event Action<LayoutManager> LayoutSettled
    {
        add
        {
            if (_sharedSettled != null) _sharedSettled.LayoutSettled += value;
            else _layoutSettled += value;
        }
        remove
        {
            if (_sharedSettled != null) _sharedSettled.LayoutSettled -= value;
            else _layoutSettled -= value;
        }
    }

    private Action<LayoutManager> _layoutSettled;

    internal void NotifyLayoutSettled(LayoutManager manager)
    {
        if (_sharedSettled != null) _sharedSettled.NotifyLayoutSettled(manager);
        else _layoutSettled?.Invoke(manager);
    }

    /// <summary>The service of <typeparamref name="T"/> the context's services give; default without any.</summary>
    public T Resolve<T>(string name = "") => _resolver == null ? default : (T)_resolver.Resolve(typeof(T), name);

    /// <summary>The service of <paramref name="type"/> the context's services give; null without any.</summary>
    public object Resolve(Type type, string name = "") => _resolver?.Resolve(type, name);
}
