using Adamantium.Multiverse;


namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>The view model of <see cref="CornerHud"/>: given the universe it is shown in, to read its world by.</summary>
    public sealed class CornerModel(IUniverse universe)
    {
        public IUniverse Universe { get; } = universe;
    }
}
