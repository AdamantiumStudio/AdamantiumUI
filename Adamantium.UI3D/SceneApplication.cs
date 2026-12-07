using Adamantium.UI;
using Adamantium.UI.Core;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.MacOsTheme;

namespace Adamantium.UI3D;

/// <summary>The application the scene's controls are styled in: the process's own - the editor's - or, in a process with
/// none - a game's -, one with no window and no loop, on the theme an application opens on by default: macOS on macOS,
/// Fluent elsewhere.</summary>
internal static class SceneApplication
{
    private static volatile bool _madeHere;

    /// <summary>Whether the process's application is the one made here: the scene's controls are then the only trees
    /// and have no loop but the thread that draws them.</summary>
    public static bool MadeHere => _madeHere;

    /// <summary>Starts an application with no window when the process has none.</summary>
    public static void StartIfNone()
    {
        if (UIAppContext.Current != null)
        {
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            HeadlessApplication.Start<MacOs>();
        }
        else
        {
            HeadlessApplication.Start<Fluent>();
        }

        _madeHere = true;
    }
}
