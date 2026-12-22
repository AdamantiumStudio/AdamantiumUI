using System.Runtime.Versioning;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The cursors as CSS names them; one from a file is the arrow.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserCursors : INativeCursors
{
    private string _shown;

    public void Apply(Cursor cursor)
    {
        if (cursor == null)
        {
            return;
        }

        var name = NameOf(cursor.Type);
        if (name != _shown)
        {
            _shown = name;
            BrowserPage.SetCursor(name);
        }
    }

    private static string NameOf(CursorType type) => type switch
    {
        CursorType.None => "none",
        CursorType.AppStarting => "progress",
        CursorType.Crosshair => "crosshair",
        CursorType.Hand => "pointer",
        CursorType.Help => "help",
        CursorType.IBeam => "text",
        CursorType.No => "not-allowed",
        CursorType.SizeAll => "move",
        CursorType.SizeNESW => "nesw-resize",
        CursorType.SizeNS => "ns-resize",
        CursorType.SizeNWSE => "nwse-resize",
        CursorType.SizeWE => "ew-resize",
        CursorType.UpArrow => "n-resize",
        CursorType.Wait => "wait",
        CursorType.DragCopy => "copy",
        CursorType.DragLink => "alias",
        CursorType.DragMove => "grabbing",
        CursorType.Grab => "grab",
        CursorType.Grabbing => "grabbing",
        _ => "default"
    };
}
