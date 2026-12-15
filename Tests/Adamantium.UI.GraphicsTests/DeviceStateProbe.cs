using System.Linq;
using Adamantium.Core;
using Adamantium.Engine.EntityServices;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A stage drawn after the scene's controls that notes the device state they leave: what a stage after them, as
/// the tools drawn on top, inherits.</summary>
internal sealed class DeviceStateProbe : RenderingProcessor
{
    public override int Order => 300;

    /// <summary>The color write mask the device had when this stage drew last.</summary>
    public ColorComponentFlagBits ColorWrite { get; private set; }

    /// <summary>The device's dynamic state when this stage drew last, one line a setting.</summary>
    public string State { get; private set; }

    public override void Draw(AppTime appTime)
    {
        var device = GraphicsDevice;
        ColorWrite = device.ColorComponentFlags;
        State = string.Join("\n",
            $"DepthTest {device.DepthTestEnabled}", $"DepthWrite {device.DepthWriteEnable}",
            $"DepthCompare {device.DepthCompareFunction}", $"DepthClamp {device.DepthClampEnable}",
            $"DepthBias {device.DepthBiasEnabled}", $"DepthBounds {device.DepthBoundsTestEnabled}",
            $"Blend {device.ColorBlendEnabled}", $"BlendEquation {Describe(device.ColorBlendEquation)}",
            $"ColorWrite {device.ColorComponentFlags}", $"Stencil {device.StencilTestEnabled}",
            $"StencilCompare {device.StencilCompareOp}", $"StencilPass {device.StencilPassOp}",
            $"StencilReference {device.StencilReference}", $"StencilWrite {device.StencilWriteMask}",
            $"Topology {device.PrimitiveTopology}", $"Restart {device.PrimitiveRestartEnable}",
            $"Polygon {device.PolygonMode}", $"Cull {device.CullMode}", $"FrontFace {device.FrontFace}",
            $"Wire {device.IsWireFrame}", $"LineWidth {device.LineWidth}", $"Msaa {device.MSAALevel}",
            $"AlphaToCoverage {device.AlphaToCoverageEnable}", $"Discard {device.RasterizerDiscardEnabled}",
            $"Logic {device.LogicOperationsEnabled}", $"Vertex {device.VertexType?.Name}",
            $"Target {device.CurrentRenderTarget?.GetHashCode()}", $"Depth {device.CurrentDepthStencilBuffer?.GetHashCode()}",
            $"Viewports {string.Join(";", device.CurrentViewports.ToArray().Select(v => $"{v.X},{v.Y},{v.Width},{v.Height},{v.MinDepth},{v.MaxDepth}"))}",
            $"Scissors {string.Join(";", device.CurrentScissors.ToArray().Select(s => $"{s.Offset.X},{s.Offset.Y},{s.Extent.Width},{s.Extent.Height}"))}");
    }

    public override void EndDraw()
    {
    }

    private static string Describe(ColorBlendEquationEXT e) =>
        $"{e.SrcColorBlendFactor},{e.DstColorBlendFactor},{e.ColorBlendOp},{e.SrcAlphaBlendFactor},{e.DstAlphaBlendFactor},{e.AlphaBlendOp}";
}
