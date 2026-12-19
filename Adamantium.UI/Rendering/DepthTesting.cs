using Adamantium.Graphics.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.Rendering;

/// <summary>The depth state a 2D draw sets for itself, by the renderer's <see cref="UIDepthTest"/>.</summary>
internal static class DepthTesting
{
    /// <summary>Sets the device to test depth as <paramref name="test"/> says.</summary>
    public static void Apply(IGraphicsDevice device, UIDepthTest test)
    {
        device.DepthTestEnabled = true;
        device.DepthCompareFunction = CompareOf(test);
        device.DepthWriteEnable = Writes(test);
    }

    /// <summary>How a draw compares its depth with what is drawn: always passing in a window; in a scene, where nothing
    /// nearer stands - its depth is reversed.</summary>
    public static CompareFunction CompareOf(UIDepthTest test) =>
        test == UIDepthTest.Scene ? CompareFunction.GreaterOrEqual : CompareFunction.Always;

    /// <summary>Whether a draw writes its depth: in a window; not in a scene, whose depth stays its own.</summary>
    public static bool Writes(UIDepthTest test) => test == UIDepthTest.PaintOrder;

    /// <summary>Whether overlapping pieces may be settled through the depth (<see cref="DepthUnion"/>): not in a scene,
    /// whose depth it would clear.</summary>
    public static bool AllowsUnion(UIDepthTest test) => test == UIDepthTest.PaintOrder;
}
