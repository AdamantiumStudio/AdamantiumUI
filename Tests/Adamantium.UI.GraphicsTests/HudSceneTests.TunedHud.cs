using System;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>A red bar in the output's top left corner; its view model a <see cref="TunedModel"/>.</summary>
    public sealed class TunedHud : Hud
    {
        public TunedHud()
        {
            Content = new Border
            {
                Width = 80, Height = 24, Background = new SolidColorBrush(Red),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
        }

        public override Type ViewModelType => typeof(TunedModel);
    }
}
