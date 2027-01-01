using System.Reflection;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.UI3D;

/// <summary>Gives a universe its instance of the UI as it is made, for the scene's controls to live in:
/// <c>new GameWorld(...).WithUI()</c>, <c>.WithUI&lt;MyUniverseUI&gt;()</c> or <c>.WithUI(myUniverseUI)</c>.</summary>
public static class UniverseUIBuilder
{
    /// <summary>Gives <paramref name="universe"/> <paramref name="ui"/>: the scene's controls live in it, it runs by the
    /// universe's frames, and the mouse over the universe's outputs reaches the controls first.</summary>
    public static TUniverse WithUI<TUniverse>(this TUniverse universe, IUniverseUI ui) where TUniverse : Universe
    {
        ArgumentNullException.ThrowIfNull(universe);
        ArgumentNullException.ThrowIfNull(ui);
        ui.RunIn(universe);
        universe.Satellites.Add(ui);
        var inspection = new ControlsInspection(ui.Dispatcher);
        var input = new SceneControlsInput(ui, inspection);
        universe.Satellites.Add<IControlsInspection>(inspection);
        universe.Satellites.Add<IInputOverlay>(input);
        universe.Satellites.Add<IControlsPicking>(input);
        universe.Satellites.Add(input);
        universe.Satellites.Add(new UIRoot3DKinds());
        universe.Satellites.Add(new UIRoot3DOptions());
        universe.Satellites.Add(new UIRoot3DLibraries());
        universe.EntityWorld.AddServices(new UniverseUIService(universe.EntityWorld, ui));
        return universe;
    }

    /// <summary>Has <paramref name="universe"/>, given its instance of the UI first (<c>WithUI</c>), put the roots the map
    /// of <paramref name="library"/> maps to entities, besides those of its world's code: the labels a library brings for
    /// its own components.</summary>
    public static TUniverse WithMapOf<TUniverse>(this TUniverse universe, Assembly library) where TUniverse : Universe
    {
        ArgumentNullException.ThrowIfNull(universe);
        if (!universe.Satellites.TryGet(out UIRoot3DLibraries libraries))
        {
            throw new InvalidOperationException("Give the universe its instance of the UI (WithUI) before a library's map");
        }

        libraries.Add(library);
        return universe;
    }

    /// <summary>Gives <paramref name="universe"/> a new <typeparamref name="TUI"/>.</summary>
    public static Universe WithUI<TUI>(this Universe universe) where TUI : IUniverseUI, new() => universe.WithUI(new TUI());

    /// <summary>Gives <paramref name="universe"/> the instance of the UI as it comes.</summary>
    public static TUniverse WithUI<TUniverse>(this TUniverse universe) where TUniverse : Universe =>
        universe.WithUI<TUniverse>(new UniverseUI());
}
