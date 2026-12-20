using System;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;


namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>A red bar in the output's bottom left corner, 80 by 24 points; its view model a <see cref="CornerModel"/>.
    /// </summary>
    public sealed class CornerHud : Hud
    {
        public CornerHud()
        {
            Content = new Border
            {
                Width = 80, Height = 24, Background = new SolidColorBrush(Red),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            };
        }

        public override Type ViewModelType => typeof(CornerModel);
    }
}
