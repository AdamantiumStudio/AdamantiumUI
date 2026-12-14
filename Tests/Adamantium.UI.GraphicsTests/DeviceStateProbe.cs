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

    public override void Draw(AppTime appTime) => ColorWrite = GraphicsDevice.ColorComponentFlags;

    public override void EndDraw()
    {
    }
}
