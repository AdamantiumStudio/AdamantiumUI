using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The looks of the pointer for the cursors. iPadOS has a line for text and arrows to go along with a shape,
/// the rest is drawn here; what has no look of its own is the system's pointer.</summary>
internal static class IOSPointerStyles
{
    private const double BeamLength = 22;
    private const double EdgeLength = 26;
    private const double DotRadius = 4;
    private const double ArrowGap = 4;
    private const double BadgeGap = 3;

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
        CursorType.Hand => UIPointerStyle.Create(CreateHand()),
        CursorType.Crosshair => CreateCrosshair(),
        CursorType.SizeWE => CreateWithArrows(UIPointerShape.CreateBeam(EdgeLength, true), Left, Right),
        CursorType.SizeNS => CreateWithArrows(UIPointerShape.CreateBeam(EdgeLength, false), Up, Down),
        CursorType.SizeNWSE => CreateWithArrows(CreateDot(DotRadius), Left + Diagonal, Right + Diagonal),
        CursorType.SizeNESW => CreateWithArrows(CreateDot(DotRadius), Up + Diagonal, Down + Diagonal),
        CursorType.SizeAll or CursorType.Grab or CursorType.Grabbing =>
            CreateWithArrows(CreateDot(DotRadius), Up, Right, Down, Left),
        CursorType.UpArrow => CreateWithArrows(CreateDot(DotRadius), Up),
        CursorType.No => CreateWithBadge(CreateNo()),
        CursorType.DragCopy => CreateWithBadge(CreatePlus()),
        CursorType.DragLink => CreateLink(),
        _ => UIPointerStyle.CreateSystem()
    };

    private static IntPtr CreateDot(double radius) =>
        UIPointerShape.CreateRounded(new CGRect(0, 0, 2 * radius, 2 * radius), radius);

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
    private static IntPtr CreateWithBadge(IntPtr shape)
    {
        var style = UIPointerStyle.CreateSystem();
        UIPointerStyle.SetAccessories(style,
            UIPointerAccessory.Create(shape, new UIPointerAccessoryPosition(BadgeGap, Right + Diagonal)));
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

    private static IntPtr CreatePlus()
    {
        const double arm = 4;
        const double width = 2;
        var path = UIBezierPath.Create();
        UIBezierPath.MoveTo(path, new CGPoint(arm, 0));
        UIBezierPath.AddLine(path, new CGPoint(arm + width, 0));
        UIBezierPath.AddLine(path, new CGPoint(arm + width, arm));
        UIBezierPath.AddLine(path, new CGPoint(2 * arm + width, arm));
        UIBezierPath.AddLine(path, new CGPoint(2 * arm + width, arm + width));
        UIBezierPath.AddLine(path, new CGPoint(arm + width, arm + width));
        UIBezierPath.AddLine(path, new CGPoint(arm + width, 2 * arm + width));
        UIBezierPath.AddLine(path, new CGPoint(arm, 2 * arm + width));
        UIBezierPath.AddLine(path, new CGPoint(arm, arm + width));
        UIBezierPath.AddLine(path, new CGPoint(0, arm + width));
        UIBezierPath.AddLine(path, new CGPoint(0, arm));
        UIBezierPath.AddLine(path, new CGPoint(arm, arm));
        UIBezierPath.Close(path);
        return UIPointerShape.Create(path);
    }

    // A ring with a bar across: two holes that wind against the disc they are in.
    private static IntPtr CreateNo()
    {
        const double outer = 6;
        const double inner = 4.4;
        const double halfBar = 0.8;
        var center = new CGPoint(outer, outer);
        var bar = Math.Asin(halfBar / inner);
        var path = UIBezierPath.Create();
        UIBezierPath.AddArc(path, center, outer, 0, Math.Tau, true);
        UIBezierPath.Close(path);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.PI - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.PI - bar, Diagonal + bar, false);
        UIBezierPath.Close(path);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.Tau - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.Tau - bar, Diagonal + Math.PI + bar, false);
        UIBezierPath.Close(path);
        return UIPointerShape.Create(path);
    }

    // A fist with its first finger up. The finger is the leftmost: the pointer is where the outline's corner is.
    private static IntPtr CreateHand()
    {
        const double finger = 2.5;
        const double knuckle = 2;
        const double wrist = 4;
        const double knuckles = 10;
        const double bottom = 24;
        var path = UIBezierPath.Create();
        UIBezierPath.MoveTo(path, new CGPoint(0, bottom - wrist));
        UIBezierPath.AddArc(path, new CGPoint(finger, finger), finger, Math.PI, Math.Tau, true);
        var left = 2 * finger;
        for (var number = 0; number < 3; number++)
        {
            UIBezierPath.AddArc(path, new CGPoint(left + knuckle, knuckles + knuckle), knuckle, Math.PI, Math.Tau,
                true);
            left += 2 * knuckle;
        }

        UIBezierPath.AddArc(path, new CGPoint(left - wrist, bottom - wrist), wrist, 0, Math.PI / 2, true);
        UIBezierPath.AddArc(path, new CGPoint(wrist, bottom - wrist), wrist, Math.PI / 2, Math.PI, true);
        UIBezierPath.Close(path);
        return UIPointerShape.Create(path);
    }

    private static CGPoint PointAt(CGPoint center, double radius, double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        return new CGPoint(center.X + radius * cosine, center.Y + radius * sine);
    }
}
