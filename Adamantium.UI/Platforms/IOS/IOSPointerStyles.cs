using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The looks of the pointer for the cursors. iPadOS has a line for text and arrows to go along with a shape,
/// <see cref="IOSPointerOutlines"/> draws the rest; the arrow is the system's own pointer.</summary>
internal static class IOSPointerStyles
{
    private const double BeamLength = 22;
    private const double EdgeLength = 26;
    private const double DotRadius = 4;
    private const double ArrowGap = 4;
    private const double BadgeGap = 3;
    private const double WaitHeight = 24;
    private const double BadgeHeight = 13;

    private const double Up = 0;
    private const double Right = Math.PI / 2;
    private const double Down = Math.PI;
    private const double Left = -Math.PI / 2;
    private const double Diagonal = Math.PI / 4;

    /// <summary>A look (<see cref="UIPointerStyle"/>) for <paramref name="cursor"/>, autoreleased.</summary>
    internal static IntPtr Create(CursorType cursor) => cursor switch
    {
        CursorType.None => UIPointerStyle.CreateHidden(),
        CursorType.IBeam => UIPointerStyle.Create(UIPointerShape.CreateBeam(BeamLength, true)),
        CursorType.Hand => CreateOutlined(IOSPointerOutlines.CreatePointingHand()),
        CursorType.Grab => CreateOutlined(IOSPointerOutlines.CreateOpenHand()),
        CursorType.Grabbing => CreateOutlined(IOSPointerOutlines.CreateClosedHand()),
        CursorType.Wait => CreateOutlined(IOSPointerOutlines.CreateHourglass(WaitHeight)),
        CursorType.Crosshair => CreateCrosshair(),
        CursorType.SizeWE => CreateWithArrows(UIPointerShape.CreateBeam(EdgeLength, true), Left, Right),
        CursorType.SizeNS => CreateWithArrows(UIPointerShape.CreateBeam(EdgeLength, false), Up, Down),
        CursorType.SizeNWSE => CreateWithArrows(CreateDot(DotRadius), Left + Diagonal, Right + Diagonal),
        CursorType.SizeNESW => CreateWithArrows(CreateDot(DotRadius), Up + Diagonal, Down + Diagonal),
        CursorType.SizeAll => CreateWithArrows(CreateDot(DotRadius), Up, Right, Down, Left),
        CursorType.UpArrow => CreateWithArrows(UIPointerShape.CreateBeam(BeamLength, true), Up),
        CursorType.No => CreateWithBadge(IOSPointerOutlines.CreateNo()),
        CursorType.AppStarting => CreateWithBadge(IOSPointerOutlines.CreateHourglass(BadgeHeight)),
        CursorType.Help => CreateWithBadge(IOSPointerOutlines.CreateQuestion()),
        CursorType.DragCopy => CreateWithBadge(IOSPointerOutlines.CreatePlus()),
        CursorType.DragMove => CreateWithBadge(IOSPointerOutlines.CreateMove()),
        CursorType.DragLink => CreateLink(),
        _ => UIPointerStyle.CreateSystem()
    };

    private static IntPtr CreateDot(double radius) =>
        UIPointerShape.CreateRounded(new CGRect(0, 0, 2 * radius, 2 * radius), radius);

    private static IntPtr CreateOutlined(IntPtr outline) => UIPointerStyle.Create(UIPointerShape.Create(outline));

    private static IntPtr CreateWithArrows(IntPtr shape, params ReadOnlySpan<double> angles)
    {
        var style = UIPointerStyle.Create(shape);
        AddArrows(style, ArrowGap, angles);
        return style;
    }

    private static IntPtr CreateLink()
    {
        var style = UIPointerStyle.CreateSystem();
        AddArrows(style, BadgeGap, [Right + Diagonal]);
        return style;
    }

    private static void AddArrows(IntPtr style, double gap, ReadOnlySpan<double> angles)
    {
        Span<IntPtr> arrows = stackalloc IntPtr[angles.Length];
        for (var index = 0; index < angles.Length; index++)
        {
            arrows[index] = UIPointerAccessory.CreateArrow(new UIPointerAccessoryPosition(gap, angles[index]));
        }

        UIPointerStyle.SetAccessories(style, arrows);
    }

    // Beside the system's pointer, below it to the right.
    private static IntPtr CreateWithBadge(IntPtr outline)
    {
        var style = UIPointerStyle.CreateSystem();
        UIPointerStyle.SetAccessories(style, UIPointerAccessory.Create(UIPointerShape.Create(outline),
            new UIPointerAccessoryPosition(BadgeGap, Right + Diagonal)));
        return style;
    }

    private static IntPtr CreateCrosshair()
    {
        const double length = 8;
        const double width = 2;
        const double gap = 3;
        var upright = UIPointerShape.CreateRounded(new CGRect(0, 0, width, length), width / 2);
        var level = UIPointerShape.CreateRounded(new CGRect(0, 0, length, width), width / 2);
        var style = UIPointerStyle.Create(CreateDot(width / 2));
        UIPointerStyle.SetAccessories(style,
            UIPointerAccessory.Create(upright, new UIPointerAccessoryPosition(gap, Up)),
            UIPointerAccessory.Create(level, new UIPointerAccessoryPosition(gap, Right)),
            UIPointerAccessory.Create(upright, new UIPointerAccessoryPosition(gap, Down)),
            UIPointerAccessory.Create(level, new UIPointerAccessoryPosition(gap, Left)));
        return style;
    }
}
