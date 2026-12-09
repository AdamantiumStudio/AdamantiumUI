namespace Adamantium.UI3D;

/// <summary>Where a shown root's entity's point fell on the screen, in the viewport's pixels, at what depth - no pixel
/// when the camera does not see it.</summary>
internal readonly record struct RootPoint(UIRoot3D Root, Vector2F? Pixel, float Depth);
