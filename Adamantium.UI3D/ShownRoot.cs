namespace Adamantium.UI3D;

/// <summary>A root drawn this frame, and the order it is drawn in: those seen through walls first, then the farthest.
/// </summary>
internal readonly record struct ShownRoot(UIRoot3D Root, bool ThroughWalls, float Depth);
