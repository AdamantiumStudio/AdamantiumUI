using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;


namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>A red bar in the output's top left corner: a scene's own HUD.</summary>
    public sealed class TopHud : Hud
    {
        public TopHud()
        {
            Content = new Border
            {
                Width = 80, Height = 24, Background = new SolidColorBrush(Red),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
        }
    }
}
