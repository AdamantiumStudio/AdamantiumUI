using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Universes;

/// <summary>The cursor a universe asks for, as a component shows it.</summary>
internal static class OutputCursorExtensions
{
    public static Cursor ToCursor(this OutputCursor cursor) => cursor switch
    {
        OutputCursor.AppStarting => Cursors.AppStarting,
        OutputCursor.CrossHair => Cursors.Crosshair,
        OutputCursor.Hand => Cursors.Hand,
        OutputCursor.Help => Cursors.Help,
        OutputCursor.IBeam => Cursors.IBeam,
        OutputCursor.No => Cursors.No,
        OutputCursor.None => Cursors.None,
        OutputCursor.SizeAll => Cursors.SizeAll,
        OutputCursor.SizeNWSE => Cursors.SizeNWSE,
        OutputCursor.SizeWE => Cursors.SizeWE,
        OutputCursor.SizeNESW => Cursors.SizeNESW,
        OutputCursor.SizeNS => Cursors.SizeNS,
        OutputCursor.UpArrow => Cursors.UpArrow,
        OutputCursor.Wait => Cursors.Wait,
        _ => Cursors.Arrow
    };
}
