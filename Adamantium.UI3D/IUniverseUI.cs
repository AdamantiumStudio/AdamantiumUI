using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>The instance of the UI a universe's scene controls live in, as a game sees it: the themes they wear - changed
/// here, by the game's own command - and the resources they find theirs in.</summary>
public interface IUniverseUI
{
    /// <summary>The themes the scene's controls wear.</summary>
    IThemeManager ThemeManager { get; }

    /// <summary>The resources the scene's controls find theirs in.</summary>
    IResourceManager ResourceManager { get; }
}
