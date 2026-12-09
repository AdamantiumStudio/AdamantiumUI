using System.Reflection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>The instance of the UI a universe's scene controls live in: the themes they wear - changed here, by the
/// game's own command - and the resources they find theirs in; and the frames the universe runs it by, on its thread. A
/// game gives the world its own, under this type, before its first scene control is shown.</summary>
public interface IUniverseUI
{
    /// <summary>The themes the scene's controls wear.</summary>
    IThemeManager ThemeManager { get; }

    /// <summary>The resources the scene's controls find theirs in.</summary>
    IResourceManager ResourceManager { get; }

    /// <summary>The dispatcher of the scene's controls: what joins the scene's overlay takes it.</summary>
    IDispatcher Dispatcher { get; }

    /// <summary>Begins a frame of the universe, on its thread, before its scene controls are laid out and recorded.
    /// </summary>
    void BeginFrame();

    /// <summary>Ends the frame, once its scene controls were laid out and recorded - or had nothing to record.</summary>
    void EndFrame();

    /// <summary>The overlay of one of the universe's outputs is drawn from now on: a theme swap restyles it.</summary>
    void Show(IRootVisualComponent overlay);

    /// <summary>The overlay is drawn no more.</summary>
    void Forget(IRootVisualComponent overlay);

    /// <summary>Takes the resource dictionaries compiled into <paramref name="assembly"/> - the game's code, a mod's -
    /// into the scene controls' resources: the styles and templates of its plates. On the universe's thread.</summary>
    void AttachResourcesOf(Assembly assembly);

    /// <summary>Lets go of the resource dictionaries of <paramref name="assembly"/>, its code replaced. On the universe's
    /// thread.</summary>
    void DetachResourcesOf(Assembly assembly);
}
