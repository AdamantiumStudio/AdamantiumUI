using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's plate for every entity named Orc - as its markup would make it, the name written on the class too:
/// a green bar, 112 by 8 points.</summary>
[MarkupValue(nameof(Target), "Orc")]
public sealed class OrcPlate : UIRoot3D
{
    public OrcPlate()
    {
        Target = "Orc";
        Content = new Border { Width = 112, Height = 8, Background = new SolidColorBrush(Color.FromRgba(40, 200, 60)) };
    }
}
