using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>Where a root stands on the screen: its bounds, and the point it stands against as it falls in it - what it is
/// turned around when it does not face the camera.</summary>
internal readonly record struct RootPlace(RectangleF Bounds, Vector2F Anchor)
{
    /// <summary>The same place in points of <paramref name="scale"/> pixels each.</summary>
    public RootPlace InPoints(float scale) => new(
        new RectangleF(Bounds.X / scale, Bounds.Y / scale, Bounds.Width / scale, Bounds.Height / scale),
        new Vector2F(Anchor.X / scale, Anchor.Y / scale));
}
