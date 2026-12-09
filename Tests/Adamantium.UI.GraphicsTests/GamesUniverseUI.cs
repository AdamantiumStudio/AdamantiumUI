using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's own instance of the UI for its universe, extending the default: counts the frames it is run by.
/// </summary>
internal sealed class GamesUniverseUI : UniverseUI
{
    public int FramesBegun { get; private set; }

    public int FramesEnded { get; private set; }

    public override void BeginFrame()
    {
        FramesBegun++;
        base.BeginFrame();
    }

    public override void EndFrame()
    {
        FramesEnded++;
        base.EndFrame();
    }
}
