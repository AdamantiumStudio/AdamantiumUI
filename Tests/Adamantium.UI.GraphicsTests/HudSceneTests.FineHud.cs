using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>A HUD of lines a pixel wide, on every odd pixel from 21 to 39 across its top.</summary>
    public sealed class FineHud : Hud
    {
        public FineHud()
        {
            var lines = new Grid();
            for (var x = 21; x < 41; x += 2)
            {
                lines.Children.Add(new Border
                {
                    Width = 1, Height = 40, Margin = new Thickness(x, 0, 0, 0), Background = new SolidColorBrush(Red),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
                });
            }

            Content = lines;
        }
    }
}
