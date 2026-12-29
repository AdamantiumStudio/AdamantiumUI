using System;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Where a window that floats over the others lies.</summary>
internal static class FloatingWindowPlace
{
    // How much of the window stays in sight, to be taken by again: of its width, and of its height from the top.
    private const double SeenAcross = 60;
    private const double SeenDown = 30;

    /// <summary>Whether something of <paramref name="room"/> is still seen around a window of that size.</summary>
    internal static bool LeavesRoom(double width, double height, Rect room) =>
        width <= room.Width && height <= room.Height && (width < room.Width || height < room.Height);

    /// <summary>A window as large as <paramref name="wanted"/> in the middle of <paramref name="room"/>.</summary>
    internal static Rect Center(Rect wanted, Rect room) => new(
        room.X + Math.Max(0, Math.Round((room.Width - wanted.Width) / 2)),
        room.Y + Math.Max(0, Math.Round((room.Height - wanted.Height) / 2)), wanted.Width, wanted.Height);

    /// <summary>The place nearest to <paramref name="wanted"/> where the window is no larger than
    /// <paramref name="room"/> and can still be carried back.</summary>
    internal static Rect Fit(Rect wanted, Rect room)
    {
        var width = Math.Min(wanted.Width, room.Width);
        var height = Math.Min(wanted.Height, room.Height);
        return new Rect(
            Math.Clamp(wanted.X, room.X + Math.Min(SeenAcross - width, 0), room.Right - Math.Min(SeenAcross, width)),
            Math.Clamp(wanted.Y, room.Y, room.Bottom - Math.Min(SeenDown, height)), width, height);
    }
}
