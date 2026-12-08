namespace Adamantium.UI.Rendering;

/// <summary>What the flow clocks of a cache's instance read for the frame it draws: taken once as the frame starts, read
/// by its batches and units, so everything in one frame flows at one phase.</summary>
internal sealed class FlowTimes
{
    /// <summary>The phase animated noise flows at - noise brushes, living auras.</summary>
    public double Noise { get; set; }

    /// <summary>The phase animated fractals morph at.</summary>
    public double Fractal { get; set; }
}
