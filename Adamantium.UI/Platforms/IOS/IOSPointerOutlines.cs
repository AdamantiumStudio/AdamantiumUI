using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The outlines (<see cref="UIBezierPath"/>) of the pointers iPadOS has no shape for, in points and
/// autoreleased. The pointer is where the top left corner of an outline is.</summary>
internal static class IOSPointerOutlines
{
    private const double Diagonal = Math.PI / 4;

    internal static IntPtr CreatePlus()
    {
        const double arm = 4;
        const double width = 2;
        var path = UIBezierPath.Create();
        AddPolygon(path,
            new CGPoint(arm, 0), new CGPoint(arm + width, 0), new CGPoint(arm + width, arm),
            new CGPoint(2 * arm + width, arm), new CGPoint(2 * arm + width, arm + width),
            new CGPoint(arm + width, arm + width), new CGPoint(arm + width, 2 * arm + width),
            new CGPoint(arm, 2 * arm + width), new CGPoint(arm, arm + width), new CGPoint(0, arm + width),
            new CGPoint(0, arm), new CGPoint(arm, arm));
        return path;
    }

    /// <summary>A ring with a bar across: two holes that wind against the disc they are in.</summary>
    internal static IntPtr CreateNo()
    {
        const double outer = 6;
        const double inner = 4.4;
        const double halfBar = 0.8;
        var center = new CGPoint(outer, outer);
        var bar = Math.Asin(halfBar / inner);
        var path = UIBezierPath.Create();
        AddCircle(path, center, outer);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.PI - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.PI - bar, Diagonal + bar, false);
        UIBezierPath.Close(path);
        UIBezierPath.MoveTo(path, PointAt(center, inner, Diagonal + Math.Tau - bar));
        UIBezierPath.AddArc(path, center, inner, Diagonal + Math.Tau - bar, Diagonal + Math.PI + bar, false);
        UIBezierPath.Close(path);
        return path;
    }

    /// <summary>Four arrows out of one place.</summary>
    internal static IntPtr CreateMove()
    {
        const double reach = 7;
        const double head = 2.6;
        const double halfHead = 2.4;
        const double halfLine = 0.8;
        var center = new CGPoint(reach, reach);
        var path = UIBezierPath.Create();
        for (var number = 0; number < 4; number++)
        {
            var angle = number * Math.PI / 2;
            AddPolygon(path,
                Turn(center, 0, -halfLine, angle), Turn(center, reach - head, -halfLine, angle),
                Turn(center, reach - head, -halfHead, angle), Turn(center, reach, 0, angle),
                Turn(center, reach - head, halfHead, angle), Turn(center, reach - head, halfLine, angle),
                Turn(center, 0, halfLine, angle));
        }

        AddCircle(path, center, halfLine);
        return path;
    }

    internal static IntPtr CreateQuestion()
    {
        const double outer = 4;
        const double inner = 2.2;
        const double halfLine = (outer - inner) / 2;
        const double stemBottom = 9.4;
        const double dot = 1.2;
        var center = new CGPoint(outer, outer);
        var path = UIBezierPath.Create();
        UIBezierPath.MoveTo(path, new CGPoint(0, outer));
        UIBezierPath.AddArc(path, center, outer, Math.PI, Math.Tau + Math.PI / 2, true);
        UIBezierPath.AddArc(path, center, inner, Math.Tau + Math.PI / 2, Math.PI, false);
        UIBezierPath.Close(path);
        AddCapsule(path, new CGPoint(outer, outer + inner + halfLine), new CGPoint(outer, stemBottom - halfLine),
            halfLine);
        AddCircle(path, new CGPoint(outer, stemBottom + 2 * dot), dot);
        return path;
    }

    /// <summary>An hourglass <paramref name="height"/> high.</summary>
    internal static IntPtr CreateHourglass(double height)
    {
        var width = height * 0.72;
        var rim = height * 0.07;
        var inset = width * 0.12;
        var neck = width * 0.07;
        var center = width / 2;
        var path = UIBezierPath.Create();
        AddCapsule(path, new CGPoint(rim, rim), new CGPoint(width - rim, rim), rim);
        AddCapsule(path, new CGPoint(rim, height - rim), new CGPoint(width - rim, height - rim), rim);
        AddPolygon(path,
            new CGPoint(inset, rim), new CGPoint(width - inset, rim), new CGPoint(center + neck, height / 2),
            new CGPoint(width - inset, height - rim), new CGPoint(inset, height - rim),
            new CGPoint(center - neck, height / 2));
        return path;
    }

    /// <summary>A fist with its first finger up. The finger is the leftmost, for the pointer to be at its tip.
    /// </summary>
    internal static IntPtr CreatePointingHand()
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
        return path;
    }

    internal static IntPtr CreateOpenHand()
    {
        const double finger = 1.8;
        var path = UIBezierPath.Create();
        AddRounded(path, new CGRect(5.2, 11, 16.2, 13), 5.5);
        AddCapsule(path, new CGPoint(7, 14), new CGPoint(7, 5), finger);
        AddCapsule(path, new CGPoint(11.2, 14), new CGPoint(11.2, finger), finger);
        AddCapsule(path, new CGPoint(15.4, 14), new CGPoint(15.4, 2.8), finger);
        AddCapsule(path, new CGPoint(19.6, 14), new CGPoint(19.6, 6), finger);
        AddCapsule(path, new CGPoint(8, 20), new CGPoint(finger, 13.4), finger);
        return path;
    }

    internal static IntPtr CreateClosedHand()
    {
        const double finger = 2;
        const double bottom = 6;
        var path = UIBezierPath.Create();
        AddRounded(path, new CGRect(2, 3.6, 17, 12.4), 5);
        AddCapsule(path, new CGPoint(4, bottom), new CGPoint(4, 3.2), finger);
        AddCapsule(path, new CGPoint(8.4, bottom), new CGPoint(8.4, finger), finger);
        AddCapsule(path, new CGPoint(12.8, bottom), new CGPoint(12.8, 2.4), finger);
        AddCapsule(path, new CGPoint(17, bottom), new CGPoint(17, 3.8), finger);
        AddCapsule(path, new CGPoint(5, 12.6), new CGPoint(finger, 8.6), finger);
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
