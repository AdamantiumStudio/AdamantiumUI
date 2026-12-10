namespace Adamantium.UI3D;

/// <summary>Where a shown root's entity's point fell on the screen, in the viewport's pixels, at what depth - no pixel
/// when the camera does not see it - and, for a root turned in the world, how the depth changes there for a pixel's step
/// away from the camera (0 for one facing the camera).</summary>
internal readonly record struct RootPoint(UIRoot3D Root, Vector2F? Pixel, float Depth, float DepthPerPixel);
