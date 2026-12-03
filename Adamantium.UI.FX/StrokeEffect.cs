using Adamantium.Graphics.Core;

namespace Adamantium.UI.FX;

public partial class StrokeEffect
{
    /// <summary>No picture to sample, on purpose: a stroke of one color, a gradient or a pattern reads none of them. A
    /// picture brush puts its texture and sampler in after this.</summary>
    public void LeaveTexturesUnbound()
    {
        SourceTexture.SetResource(GraphicsResource.UnboundResource);
        SourceTextureArray.SetResource(GraphicsResource.UnboundResource);
        SourceSampler.SetResource(GraphicsResource.UnboundResource);
    }
}
