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

/// <summary>The context a set of UI trees lives in: its UI thread's dispatcher, themes, resources, bindings, animations.
/// Set on a root and inherited by its tree (<see cref="FundamentalUIComponent.UIContext"/>).</summary>
public interface IUIContext
{
    /// <summary>A context on <paramref name="dispatcher"/>'s UI thread, wearing <paramref name="themes"/>, dragging with
    /// <paramref name="drag"/>, its services from <paramref name="services"/>, made by <paramref name="application"/> if any.
    /// </summary>
    static IUIContext Create(IDispatcher dispatcher, IThemeManager themes, IResourceManager resources, IDragSession drag,
        IDependencyResolver services = null, IUIApplication application = null) =>
        new UIContext(dispatcher, themes, resources, drag, services, application);

    /// <summary>The context whose UI thread the calling thread is; none on any other thread.</summary>
    static IUIContext OfThisThread => UISynchronizationContext.ContextOfThisThread;

    /// <summary>Brings work to the context's UI thread, and runs its frames.</summary>
    IDispatcher Dispatcher { get; }

    /// <summary>The synchronization context of the context's UI thread: whoever runs that thread installs it there, so
    /// what follows an <c>await</c> comes back to it and the thread knows its context.</summary>
    SynchronizationContext SynchronizationContext { get; }

    /// <summary>The application that made the context; none for a universe's scene controls in a game.</summary>
    IUIApplication UIApplication { get; }

    /// <summary>The themes the context's trees wear: its own - another context's theme changing leaves it as it is.
    /// </summary>
    IThemeManager ThemeManager { get; }

    /// <summary>The resources the context's trees find theirs in, given with its <see cref="ThemeManager"/>.</summary>
    IResourceManager ResourceManager { get; }

    /// <summary>The context's bindings waiting to push their values to their targets, applied before each layout pass.
    /// </summary>
    BindingUpdateQueue Bindings { get; }

    /// <summary>The render marks of the context's trees: their scopes, their clear, and their frame.</summary>
    RenderMarks RenderMarks { get; }

    /// <summary>The animations of the context's trees the render thread plays, and the number of the frame being built.
    /// </summary>
    Compositor Compositor { get; }

    /// <summary>The context's animations and tickers, advanced once a frame.</summary>
    AnimationManager Animations { get; }

    /// <summary>The context's discarded elements, released in batches between its frames.</summary>
    DiscardQueue Discards { get; }

    /// <summary>The views the context keeps between visits (<c>x:KeepAlive</c>).</summary>
    ParkedVisuals Parked { get; }

    /// <summary>The context's pointers: what each is over among its elements, what holds it, what it clicked.</summary>
    PointerDevice Pointers { get; }

    /// <summary>The cursor the context shows, on the root of the element that asked for it.</summary>
    CursorState CursorState { get; }

    /// <summary>The keyboard as the context has it: the element its keys go to, and the keys its events pressed.</summary>
    KeyboardDevice Keyboard { get; }

    /// <summary>Where the context's keys go: its focused element and focus scopes - another context's focus moving
    /// leaves it as it is.</summary>
    KeyboardFocus Focus { get; }

    /// <summary>The drag of the context's trees.</summary>
    IDragSession Drag { get; }

    /// <summary>Raised after a layout pass of one of the context's trees found nothing to do: that tree has settled.
    /// </summary>
    event Action<LayoutManager> LayoutSettled;

    /// <summary>The service of <typeparamref name="T"/> the context's services give; default without any.</summary>
    T Resolve<T>(string name = "");

    /// <summary>The service of <paramref name="type"/> the context's services give; null without any.</summary>
    object Resolve(Type type, string name = "");

    /// <summary>Whether the context's services give a service of <paramref name="type"/>: for one the UI can do without,
    /// such as a drag's ghost window, which only a desktop platform provides.</summary>
    bool Provides(Type type);

    /// <summary>The context's ask for its command sources to ask their commands again.</summary>
    internal CommandRequery Requery { get; }

    /// <summary>The values the context's bindings converted, kept per source.</summary>
    internal ConvertedValues Converted { get; }

    /// <summary>The context's background builds of views, one at a time.</summary>
    internal SemaphoreSlim BackgroundBuilds { get; }

    /// <summary>The layout managers of the context's roots, kept weakly by root so they go with their trees.</summary>
    internal ConditionalWeakTable<IUIComponent, LayoutManager> LayoutManagers { get; }

    /// <summary>The bindings of the context that write again when the language changes.</summary>
    internal LanguageFollowers LanguageFollowers { get; }

    /// <summary>The elements of the context that follow the OS appearance, held weakly.</summary>
    internal List<WeakReference<FundamentalUIComponent>> SystemFollowers { get; }

    /// <summary>The brushes the context's elements paint with, held weakly.</summary>
    internal ConditionalWeakTable<Brush, object> BrushesWithOwners { get; }

    internal void NotifyLayoutSettled(LayoutManager manager);
}
