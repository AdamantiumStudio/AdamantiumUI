using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>Where a tree of controls stands on the screen: its entity's point projected by the camera, and the root
/// against it.</summary>
internal static class ScreenPlacement
{
    /// <summary>The pixel <paramref name="inRender"/> - a point less the camera's position - is drawn at, Y down, and its
    /// depth as the depth buffer holds it (reversed: 1 nearest); false when the point is behind the camera or farther
    /// than <paramref name="farthest"/> meters (0 for any distance).</summary>
    public static bool TryProject(Vector3F inRender, Vector3F forward, Matrix4x4F viewProjection, float width,
        float height, float farthest, out Vector3F pixel)
    {
        pixel = default;
        if (Vector3F.Dot(inRender, forward) <= 0 || (farthest > 0 && inRender.Length() > farthest))
        {
            return false;
        }

        pixel = Vector3F.Project(inRender, 0, 0, width, height, 0, 1, viewProjection);
        return true;
    }

    /// <summary>How much the depth the buffer holds changes for a pixel's step away from the camera at
    /// <paramref name="inRender"/>, a pixel being as long as a pixel across the screen is there: what a root turned in
    /// depth moves in depth for each pixel it reaches back. Negative: the depth is reversed.</summary>
    public static float DepthPerPixel(Vector3F inRender, Vector3F right, Vector3F forward, Matrix4x4F viewProjection,
        float width, float height)
    {
        var step = MathF.Max(inRender.Length() * 0.01f, 0.001f);
        var at = Vector3F.Project(inRender, 0, 0, width, height, 0, 1, viewProjection);
        var across = Vector3F.Project(inRender + right * step, 0, 0, width, height, 0, 1, viewProjection);
        var back = Vector3F.Project(inRender + forward * step, 0, 0, width, height, 0, 1, viewProjection);
        var pixels = new Vector2F(across.X - at.X, across.Y - at.Y).Length();
        return pixels > 0 ? (back.Z - at.Z) / pixels : 0;
    }

    /// <summary>How many pixels a meter across the screen covers at <paramref name="inRender"/>: how big a thing there
    /// looks.</summary>
    public static float PixelsPerMeter(Vector3F inRender, Vector3F right, Matrix4x4F viewProjection, float width,
        float height)
    {
        var step = MathF.Max(inRender.Length() * 0.01f, 0.001f);
        var at = Vector3F.Project(inRender, 0, 0, width, height, 0, 1, viewProjection);
        var across = Vector3F.Project(inRender + right * step, 0, 0, width, height, 0, 1, viewProjection);
        return new Vector2F(across.X - at.X, across.Y - at.Y).Length() / step;
    }

    /// <summary>Where a root of <paramref name="size"/> stands against <paramref name="anchor"/>, by its alignment: to
    /// the right of the point, centered on it or to the left of it; below it, centered on it or above it. Stretched stands
    /// centered across and above it. Its <paramref name="margin"/> keeps it off the point, or over it when negative. On
    /// whole pixels, so text and edges stay sharp; the point as it falls in the root.</summary>
    public static RootPlace Against(Vector2F anchor, SizeF size, HorizontalAlignment horizontal,
        VerticalAlignment vertical, Thickness margin = default)
    {
        var x = horizontal switch
        {
            HorizontalAlignment.Left => anchor.X + (float)margin.Left,
            HorizontalAlignment.Right => anchor.X - size.Width - (float)margin.Right,
            _ => anchor.X - size.Width / 2 + (float)(margin.Left - margin.Right) / 2,
        };
        var y = vertical switch
        {
            VerticalAlignment.Top => anchor.Y + (float)margin.Top,
            VerticalAlignment.Center => anchor.Y - size.Height / 2 + (float)(margin.Top - margin.Bottom) / 2,
            _ => anchor.Y - size.Height - (float)margin.Bottom,
        };
        var bounds = new RectangleF(MathF.Round(x), MathF.Round(y), size.Width, size.Height);
        return new RootPlace(bounds, new Vector2F(anchor.X - bounds.X, anchor.Y - bounds.Y));
    }
}
