using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>The instance of the UI a universe's scene controls live in: the themes they wear - changed here, by the
/// game's own command - and the resources they find theirs in; and the frames the universe runs it by, on its thread. A
/// game gives the world its own, under this type, before its first scene control is shown.</summary>
public interface IUniverseUI
{
    /// <summary>The context the scene's controls live in: their thread, themes, resources and the universe's services.
    /// </summary>
    IUIContext UIContext { get; }

    /// <summary>The themes the scene's controls wear.</summary>
    IThemeManager ThemeManager { get; }

    /// <summary>The instance runs in <paramref name="universe"/>: the scene's controls resolve their services - a view
    /// model of <c>x:ViewModel</c> - from the application's container the universe has (<c>Container</c>), and work posted
    /// to the instance from another thread - a theme's variant chosen in the window - asks the universe for a frame
    /// through the watcher among its own (<c>Satellites</c>), as a universe drawing on demand sleeps until asked. The
    /// universe calls it as it takes the instance (<see cref="UniverseUIBuilder"/>).</summary>
    void RunIn(Adamantium.Multiverse.IUniverse universe);

    /// <summary>The resources the scene's controls find theirs in.</summary>
    IResourceManager ResourceManager { get; }

    /// <summary>The dispatcher of the scene's controls: what joins the scene's overlay takes it.</summary>
    IDispatcher Dispatcher { get; }

    /// <summary>Where a binding on another thread - a window's inspector - writes the scene's controls: on
    /// <see cref="Dispatcher"/>.</summary>
    ISourceThread SourceThread { get; }

    /// <summary>Begins a frame of the universe, on its thread, before its scene controls are laid out and recorded.
    /// </summary>
    void BeginFrame();

    /// <summary>Ends the frame, once its scene controls were laid out and recorded - or had nothing to record.</summary>
    void EndFrame();

    /// <summary>The overlay of one of the universe's outputs is drawn from now on: a theme swap restyles it.</summary>
    void Show(IRootVisualComponent overlay);

    /// <summary>The overlay is drawn no more.</summary>
    void Forget(IRootVisualComponent overlay);
}
