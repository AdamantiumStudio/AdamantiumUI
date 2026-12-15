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
        OutputCursor.Grab => Cursors.Grab,
        OutputCursor.Grabbing => Cursors.Grabbing,
        OutputCursor.DragMove => Cursors.DragMove,
        OutputCursor.DragCopy => Cursors.DragCopy,
        OutputCursor.DragLink => Cursors.DragLink,
        _ => Cursors.Arrow
    };

    /// <summary>A component's cursor as a universe's output carries it: by its kind; one of its own picture - a scrub's
    /// arrows - as the arrow.</summary>
    public static OutputCursor ToOutputCursor(this Cursor cursor) => cursor?.Type switch
    {
        CursorType.AppStarting => OutputCursor.AppStarting,
        CursorType.Crosshair => OutputCursor.CrossHair,
        CursorType.Hand => OutputCursor.Hand,
        CursorType.Help => OutputCursor.Help,
        CursorType.IBeam => OutputCursor.IBeam,
        CursorType.No => OutputCursor.No,
        CursorType.None => OutputCursor.None,
        CursorType.SizeAll => OutputCursor.SizeAll,
        CursorType.SizeNWSE => OutputCursor.SizeNWSE,
        CursorType.SizeWE => OutputCursor.SizeWE,
        CursorType.SizeNESW => OutputCursor.SizeNESW,
        CursorType.SizeNS => OutputCursor.SizeNS,
        CursorType.UpArrow => OutputCursor.UpArrow,
        CursorType.Wait => OutputCursor.Wait,
        CursorType.Grab => OutputCursor.Grab,
        CursorType.Grabbing => OutputCursor.Grabbing,
        CursorType.DragMove => OutputCursor.DragMove,
        CursorType.DragCopy => OutputCursor.DragCopy,
        CursorType.DragLink => OutputCursor.DragLink,
        _ => OutputCursor.Arrow
    };
}
