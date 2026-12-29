using System;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>Where an element is seen in its window, in the window's units. What is scrolled out of sight is told to be
/// at the edge it went over: VoiceOver goes on to it from there, which brings it back.</summary>
internal static class IOSAccessiblePlace
{
    private const double Edge = 1;

    /// <summary>The part of <paramref name="peer"/> that is seen; empty for one that is not.</summary>
    public static Rect Find(AutomationPeer peer, IRootVisualComponent window) =>
        peer is UIComponentAutomationPeer { Owner: IUIComponent element }
            ? Find(element, (IUIComponent)window)
            : FindPart(peer.BoundingRectangle, window);

    /// <summary>Whether less than half of <paramref name="element"/> is seen.</summary>
    public static bool IsCut(IUIComponent element, IUIComponent window)
    {
        var whole = element.TransformBoundsToVisual(window);
        var seen = Find(element, window);
        return seen.Width * seen.Height < whole.Width * whole.Height / 2;
    }

    /// <summary>The edge of <paramref name="place"/> beyond which the item after it, or before it, is.</summary>
    public static Rect FindBeside(Rect place, bool isAfter) =>
        new(place.X, isAfter ? Math.Max(place.Y, place.Bottom - Edge) : place.Y, place.Width, Edge);

    private static Rect Find(IUIComponent element, IUIComponent window)
    {
        if (!element.IsAttachedToVisualTree || !IsVisible(element) || element.RenderSize.Width <= 0 ||
            element.RenderSize.Height <= 0)
        {
            return Rect.Empty;
        }

        var place = element.TransformBoundsToVisual(window);
        for (var node = element.VisualParent; node != null; node = node.VisualParent)
        {
            if (!node.ClipToBounds && node.VisualParent != null)
            {
                continue;
            }

            var clip = node.TransformBoundsToVisual(window);
            if (place.Intersects(clip))
            {
                place = place.Intersect(clip);
            }
            else if (node.ClipsAdorners)
            {
                // A viewport: it scrolls to what it does not show.
                place = FindEdge(place, clip);
            }
            else
            {
                return Rect.Empty;
            }
        }

        return place;
    }

    /// <summary>The place of a part of an element, as a link in a text, which tells it on screen in pixels.</summary>
    public static Rect FindPart(Rect pixels, IRootVisualComponent window)
    {
        if (pixels.IsEmpty)
        {
            return Rect.Empty;
        }

        var topLeft = window.PointToClient(new PixelPoint((int)pixels.X, (int)pixels.Y));
        var bottomRight = window.PointToClient(new PixelPoint((int)pixels.Right, (int)pixels.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    private static bool IsVisible(IUIComponent element)
    {
        for (var node = element; node != null; node = node.VisualParent)
        {
            if (node.Visibility != Visibility.Visible)
            {
                return false;
            }
        }

        return true;
    }

    private static Rect FindEdge(Rect place, Rect clip)
    {
        var left = Math.Clamp(place.X, clip.X, Math.Max(clip.X, clip.Right - Edge));
        var top = Math.Clamp(place.Y, clip.Y, Math.Max(clip.Y, clip.Bottom - Edge));
        return new Rect(left, top, Math.Max(Edge, Math.Min(place.Right, clip.Right) - left),
            Math.Max(Edge, Math.Min(place.Bottom, clip.Bottom) - top));
    }
}
