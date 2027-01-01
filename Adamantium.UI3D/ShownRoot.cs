using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A root drawn this frame, where it is on the screen, in points, and what its order goes by: those seen
/// through walls first, then the farthest - by depth, and at one depth by distance.</summary>
internal readonly record struct ShownRoot(UIRoot3D Root, bool ThroughWalls, float Depth, Rect Bounds, int Index)
{
    /// <summary>Which of two is drawn first, a nearer one over a farther when <paramref name="byDistance"/>.</summary>
    public static int Compare(ShownRoot one, ShownRoot other, bool byDistance)
    {
        if (one.ThroughWalls != other.ThroughWalls)
        {
            return other.ThroughWalls.CompareTo(one.ThroughWalls);
        }

        // Seen through walls, all stand at the nearest depth: only the distance tells them apart.
        var order = one.ThroughWalls ? 0 : one.Depth.CompareTo(other.Depth);
        if (order == 0 && (byDistance || !one.ThroughWalls))
        {
            order = other.Root.CameraDistance.CompareTo(one.Root.CameraDistance);
        }

        return order != 0 ? order : one.Index.CompareTo(other.Index);
    }
}
