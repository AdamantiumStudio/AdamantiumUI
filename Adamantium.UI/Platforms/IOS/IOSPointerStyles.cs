using System;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The looks of the pointer for the cursors. iPadOS has the arrow and the line for text,
/// <see cref="IOSPointerOutlines"/> draws the rest, each whole: a <see cref="UIPointerAccessory"/> beside a shape is
/// black where the shape is not, and is not seen on a dark window.</summary>
internal static class IOSPointerStyles
{
    private const double BeamLength = 22;

    /// <summary>A look (<see cref="UIPointerStyle"/>) for <paramref name="cursor"/>, autoreleased.</summary>
    internal static IntPtr Create(CursorType cursor) => cursor switch
    {
        CursorType.None => UIPointerStyle.CreateHidden(),
        CursorType.IBeam => UIPointerStyle.Create(UIPointerShape.CreateBeam(BeamLength, true)),
        CursorType.Crosshair => CreateOutlined(IOSPointerOutlines.CreateCrosshair()),
        CursorType.SizeWE => CreateOutlined(IOSPointerOutlines.CreateSizeAcross()),
        CursorType.SizeNS => CreateOutlined(IOSPointerOutlines.CreateSizeUpright()),
        CursorType.SizeNWSE => CreateOutlined(IOSPointerOutlines.CreateSizeFalling()),
        CursorType.SizeNESW => CreateOutlined(IOSPointerOutlines.CreateSizeRising()),
        CursorType.SizeAll => CreateOutlined(IOSPointerOutlines.CreateSizeAll()),
        CursorType.Hand => CreateOutlined(IOSPointerOutlines.CreatePointingHand()),
        CursorType.Grab => CreateOutlined(IOSPointerOutlines.CreateOpenHand()),
        CursorType.Grabbing => CreateOutlined(IOSPointerOutlines.CreateClosedHand()),
        CursorType.Wait => CreateOutlined(IOSPointerOutlines.CreateHourglass()),
        CursorType.UpArrow => CreateOutlined(IOSPointerOutlines.CreateUpArrow()),
        CursorType.No => CreateOutlined(IOSPointerOutlines.CreateArrowWithNo()),
        CursorType.AppStarting => CreateOutlined(IOSPointerOutlines.CreateArrowWithHourglass()),
        CursorType.Help => CreateOutlined(IOSPointerOutlines.CreateArrowWithQuestion()),
        CursorType.DragCopy => CreateOutlined(IOSPointerOutlines.CreateArrowWithPlus()),
        CursorType.DragMove => CreateOutlined(IOSPointerOutlines.CreateArrowWithMove()),
        CursorType.DragLink => CreateOutlined(IOSPointerOutlines.CreateArrowWithLink()),
        _ => UIPointerStyle.CreateSystem()
    };

    private static IntPtr CreateOutlined(IntPtr outline) => UIPointerStyle.Create(UIPointerShape.Create(outline));
}
