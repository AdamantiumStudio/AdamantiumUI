using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The outlines (<see cref="UIBezierPath"/>) of the pointers iPadOS has no shape for, in points around where
/// the pointer is and autoreleased.</summary>
internal static class IOSPointerOutlines
{
    private const double Right = 0;
    private const double Down = Math.PI / 2;
    private const double Left = Math.PI;
    private const double Up = -Math.PI / 2;
    private const double Diagonal = Math.PI / 4;

    private const double SizeReach = 12;
    private const double SizeHalfLine = 1.3;

    // For each point of its height.
    private const double HourglassWidth = 0.72;

    private static readonly CGPoint Pointer = new(0, 0);

    // Where what an arrow is marked with begins: below its head, to the right.
    private static readonly CGPoint BadgeCorner = new(14, 13);

    internal static IntPtr CreateCrosshair()
    {
        const double gap = 4;
        const double length = 12;
        const double halfLine = 0.9;
        var path = UIBezierPath.Create();
        AddCircle(path, Pointer, halfLine);
        foreach (var angle in (ReadOnlySpan<double>)[Right, Down, Left, Up])
        {
            AddCapsule(path, PointAt(Pointer, gap, angle), PointAt(Pointer, length, angle), halfLine);
        }

        return path;
    }

    internal static IntPtr CreateSizeAcross() => CreateSizing(Left, Right);

    internal static IntPtr CreateSizeUpright() => CreateSizing(Up, Down);

    /// <summary>For the top left corner and the bottom right one.</summary>
    internal static IntPtr CreateSizeFalling() => CreateSizing(Left + Diagonal, Right + Diagonal);

    /// <summary>For the bottom left corner and the top right one.</summary>
    internal static IntPtr CreateSizeRising() => CreateSizing(Up + Diagonal, Down + Diagonal);

    internal static IntPtr CreateSizeAll() => CreateSizing(Right, Down, Left, Up);

    internal static IntPtr CreateArrowWithPlus()
    {
        const double arm = 4.2;
        const double width = 2.4;
        const double length = 2 * arm + width;
        var (left, top) = (BadgeCorner.X, BadgeCorner.Y);
        var path = CreateArrow();
        AddPolygon(path,
            new CGPoint(left + arm, top), new CGPoint(left + arm + width, top),
            new CGPoint(left + arm + width, top + arm), new CGPoint(left + length, top + arm),
            new CGPoint(left + length, top + arm + width), new CGPoint(left + arm + width, top + arm + width),
            new CGPoint(left + arm + width, top + length), new CGPoint(left + arm, top + length),
            new CGPoint(left + arm, top + arm + width), new CGPoint(left, top + arm + width),
            new CGPoint(left, top + arm), new CGPoint(left + arm, top + arm));
        return path;
    }

    /// <summary>Marked with a ring with a bar across: two holes that wind against the disc they are in.</summary>
    internal static IntPtr CreateArrowWithNo()
    {
        const double outer = 7;
        const double inner = 5;
        const double halfBar = 1;
        var center = new CGPoint(BadgeCorner.X + outer, BadgeCorner.Y + outer);
        var bar = Math.Asin(halfBar / inner);
        var path = CreateArrow();
        AddCircle(path, center, outer);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.PI - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.PI - bar, Diagonal + bar, false);
        UIBezierPath.Close(path);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.Tau - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.Tau - bar, Diagonal + Math.PI + bar, false);
        UIBezierPath.Close(path);
        return path;
    }

    /// <summary>Marked with four arrows out of one place.</summary>
    internal static IntPtr CreateArrowWithMove()
    {
        const double reach = 7.5;
        const double halfLine = 0.9;
        var center = new CGPoint(BadgeCorner.X + reach, BadgeCorner.Y + reach);
        var path = CreateArrow();
        AddStraightArrows(path, center, reach, halfLine, Right, Down, Left, Up);
        return path;
    }

    /// <summary>Marked with a short arrow up to the right, as a shortcut is.</summary>
    internal static IntPtr CreateArrowWithLink()
    {
        const double length = 13;
        const double halfLine = 1.1;
        var from = new CGPoint(BadgeCorner.X + halfLine, BadgeCorner.Y + 11);
        var path = CreateArrow();
        AddStraightArrows(path, from, length, halfLine, Up + Diagonal);
        return path;
    }

    internal static IntPtr CreateArrowWithQuestion()
    {
        const double outer = 4.4;
        const double inner = 2.4;
        const double halfLine = (outer - inner) / 2;
        const double stemBottom = 10;
        const double dot = 1.3;
        var (left, top) = (BadgeCorner.X, BadgeCorner.Y);
        var center = new CGPoint(left + outer, top + outer);
        var path = CreateArrow();
        UIBezierPath.MoveTo(path, new CGPoint(left, top + outer));
        UIBezierPath.AddArc(path, center, outer, Math.PI, Math.Tau + Math.PI / 2, true);
        UIBezierPath.AddArc(path, center, inner, Math.Tau + Math.PI / 2, Math.PI, false);
        UIBezierPath.Close(path);
        AddCapsule(path, new CGPoint(center.X, center.Y + inner + halfLine),
            new CGPoint(center.X, top + stemBottom - halfLine), halfLine);
        AddCircle(path, new CGPoint(center.X, top + stemBottom + 2 * dot), dot);
        return path;
    }

    internal static IntPtr CreateArrowWithHourglass()
    {
        const double height = 14;
        var path = CreateArrow();
        AddHourglass(path, BadgeCorner, height);
        return path;
    }

    internal static IntPtr CreateHourglass()
    {
        const double height = 24;
        var path = UIBezierPath.Create();
        AddHourglass(path, new CGPoint(-height * HourglassWidth / 2, -height / 2), height);
        return path;
    }

    internal static IntPtr CreateUpArrow()
    {
        const double halfHead = 6;
        const double head = 8;
        const double halfLine = 1.5;
        const double length = 23;
        var path = UIBezierPath.Create();
        AddPolygon(path,
            Pointer, new CGPoint(halfHead, head), new CGPoint(halfLine, head), new CGPoint(halfLine, length),
            new CGPoint(-halfLine, length), new CGPoint(-halfLine, head), new CGPoint(-halfHead, head));
        return path;
    }

    /// <summary>A fist with its first finger up, the pointer at its tip.</summary>
    internal static IntPtr CreatePointingHand()
    {
        const double finger = 2.5;
        const double knuckle = 2;
        const double wrist = 4;
        const double knuckles = 10;
        const double bottom = 24;
        var path = UIBezierPath.Create();
        UIBezierPath.MoveTo(path, new CGPoint(-finger, bottom - wrist));
        UIBezierPath.AddArc(path, new CGPoint(0, finger), finger, Math.PI, Math.Tau, true);
        var left = finger;
        for (var number = 0; number < 3; number++)
        {
            UIBezierPath.AddArc(path, new CGPoint(left + knuckle, knuckles + knuckle), knuckle, Math.PI, Math.Tau,
                true);
            left += 2 * knuckle;
        }

        UIBezierPath.AddArc(path, new CGPoint(left - wrist, bottom - wrist), wrist, 0, Math.PI / 2, true);
        UIBezierPath.AddArc(path, new CGPoint(wrist - finger, bottom - wrist), wrist, Math.PI / 2, Math.PI, true);
        UIBezierPath.Close(path);
        return path;
    }

    /// <summary>The pointer is in its palm, as it is in that of the closed one.</summary>
    internal static IntPtr CreateOpenHand()
    {
        const double finger = 1.8;
        const double bottom = -2;
        var path = UIBezierPath.Create();
        AddRounded(path, new CGRect(-8.1, -5, 16.2, 13), 5.5);
        AddCapsule(path, new CGPoint(-6.3, bottom), new CGPoint(-6.3, -11), finger);
        AddCapsule(path, new CGPoint(-2.1, bottom), new CGPoint(-2.1, -14.2), finger);
        AddCapsule(path, new CGPoint(2.1, bottom), new CGPoint(2.1, -13.2), finger);
        AddCapsule(path, new CGPoint(6.3, bottom), new CGPoint(6.3, -10), finger);
        AddCapsule(path, new CGPoint(-5.3, 4), new CGPoint(-11.5, -2.6), finger);
        return path;
    }

    internal static IntPtr CreateClosedHand()
    {
        const double finger = 2;
        const double bottom = -2;
        var path = UIBezierPath.Create();
        AddRounded(path, new CGRect(-8.5, -4.4, 17, 12.4), 5);
        AddCapsule(path, new CGPoint(-6.5, bottom), new CGPoint(-6.5, -4.8), finger);
        AddCapsule(path, new CGPoint(-2.1, bottom), new CGPoint(-2.1, -6), finger);
        AddCapsule(path, new CGPoint(2.3, bottom), new CGPoint(2.3, -5.6), finger);
        AddCapsule(path, new CGPoint(6.5, bottom), new CGPoint(6.5, -4.2), finger);
        AddCapsule(path, new CGPoint(-5.5, 4.6), new CGPoint(-8.5, 0.6), finger);
        return path;
    }

    private static IntPtr CreateSizing(params ReadOnlySpan<double> angles)
    {
        var path = UIBezierPath.Create();
        AddStraightArrows(path, Pointer, SizeReach, SizeHalfLine, angles);
        return path;
    }

    // The usual arrow, the pointer at its tip.
    private static IntPtr CreateArrow()
    {
        var path = UIBezierPath.Create();
        AddPolygon(path,
            Pointer, new CGPoint(12, 12), new CGPoint(7, 12), new CGPoint(9.8, 18.4),
            new CGPoint(7, 19.6), new CGPoint(4.2, 13.2), new CGPoint(0, 17));
        return path;
    }

    // All that is added winds the same way: where two overlap they are one.
    private static void AddPolygon(IntPtr path, params ReadOnlySpan<CGPoint> corners)
    {
        UIBezierPath.MoveTo(path, corners[0]);
        foreach (var corner in corners[1..])
        {
            UIBezierPath.AddLine(path, corner);
        }

        UIBezierPath.Close(path);
    }

    private static void AddStraightArrows(IntPtr path, CGPoint from, double length, double halfLine,
        params ReadOnlySpan<double> angles)
    {
        var halfHead = halfLine * 3;
        var neck = length - halfLine * 3.6;
        foreach (var angle in angles)
        {
            AddPolygon(path,
                Turn(from, 0, -halfLine, angle), Turn(from, neck, -halfLine, angle),
                Turn(from, neck, -halfHead, angle), Turn(from, length, 0, angle), Turn(from, neck, halfHead, angle),
                Turn(from, neck, halfLine, angle), Turn(from, 0, halfLine, angle));
        }

        AddCircle(path, from, halfLine);
    }

    private static void AddHourglass(IntPtr path, CGPoint corner, double height)
    {
        var width = height * HourglassWidth;
        var rim = height * 0.07;
        var inset = width * 0.12;
        var neck = width * 0.07;
        var (left, top) = (corner.X, corner.Y);
        var center = left + width / 2;
        AddCapsule(path, new CGPoint(left + rim, top + rim), new CGPoint(left + width - rim, top + rim), rim);
        AddCapsule(path, new CGPoint(left + rim, top + height - rim),
            new CGPoint(left + width - rim, top + height - rim), rim);
        AddPolygon(path,
            new CGPoint(left + inset, top + rim), new CGPoint(left + width - inset, top + rim),
            new CGPoint(center + neck, top + height / 2), new CGPoint(left + width - inset, top + height - rim),
            new CGPoint(left + inset, top + height - rim), new CGPoint(center - neck, top + height / 2));
    }

    private static void AddCircle(IntPtr path, CGPoint center, double radius)
    {
        UIBezierPath.MoveTo(path, PointAt(center, radius, 0));
        UIBezierPath.AddArc(path, center, radius, 0, Math.Tau, true);
        UIBezierPath.Close(path);
    }

    private static void AddCapsule(IntPtr path, CGPoint from, CGPoint to, double radius)
    {
        var angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
        UIBezierPath.MoveTo(path, PointAt(to, radius, angle - Math.PI / 2));
        UIBezierPath.AddArc(path, to, radius, angle - Math.PI / 2, angle + Math.PI / 2, true);
        UIBezierPath.AddArc(path, from, radius, angle + Math.PI / 2, angle + 3 * Math.PI / 2, true);
        UIBezierPath.Close(path);
    }

    private static void AddRounded(IntPtr path, CGRect rectangle, double radius)
    {
        var (left, top) = (rectangle.Origin.X + radius, rectangle.Origin.Y + radius);
        var right = rectangle.Origin.X + rectangle.Size.Width - radius;
        var bottom = rectangle.Origin.Y + rectangle.Size.Height - radius;
        UIBezierPath.MoveTo(path, new CGPoint(rectangle.Origin.X, top));
        UIBezierPath.AddArc(path, new CGPoint(left, top), radius, Math.PI, 3 * Math.PI / 2, true);
        UIBezierPath.AddArc(path, new CGPoint(right, top), radius, 3 * Math.PI / 2, Math.Tau, true);
        UIBezierPath.AddArc(path, new CGPoint(right, bottom), radius, 0, Math.PI / 2, true);
        UIBezierPath.AddArc(path, new CGPoint(left, bottom), radius, Math.PI / 2, Math.PI, true);
        UIBezierPath.Close(path);
    }

    private static CGPoint PointAt(CGPoint center, double radius, double angle) => Turn(center, radius, 0, angle);

    // What is so far ahead and to the side of the center, turned around it.
    private static CGPoint Turn(CGPoint center, double ahead, double aside, double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        return new CGPoint(center.X + ahead * cosine - aside * sine, center.Y + ahead * sine + aside * cosine);
    }
}
