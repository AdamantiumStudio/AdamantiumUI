using System;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>How far a window slides up for the user to see what they type while the keyboard on the display covers its
/// bottom.</summary>
internal static class EntryAboveKeyboard
{
    // An entry no taller is shown whole, else the line typed into.
    private const double TallestShownWhole = 120;

    // Left free around what is shown.
    private const double Margin = 8;

    /// <summary>What of <paramref name="entry"/> is to be seen: all of it, or in a tall one its
    /// <paramref name="caret"/>. Empty for a caret that is not in it: it was scrolled away.</summary>
    internal static Rect FindShown(Rect entry, Rect caret)
    {
        if (entry.IsEmpty || entry.Height <= TallestShownWhole)
        {
            return entry;
        }

        return caret.Y >= entry.Y && caret.Bottom <= entry.Bottom ? caret : Rect.Empty;
    }

    /// <summary>How far up a window slid up by <paramref name="raised"/> is to be, moving no more than it must for
    /// <paramref name="shown"/> to be above the keyboard, which covers <paramref name="covered"/> of its
    /// <paramref name="height"/>.</summary>
    internal static double FindRaise(double raised, Rect shown, double height, double covered)
    {
        if (covered <= 0)
        {
            return 0;
        }

        if (shown.IsEmpty)
        {
            return Math.Min(raised, covered);
        }

        var lowest = shown.Bottom + Margin - (height - covered);
        var highest = shown.Y - Margin;
        return Math.Clamp(Math.Min(Math.Max(raised, lowest), highest), 0, covered);
    }
}
