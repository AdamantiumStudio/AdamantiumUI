using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's dictionary, as compiled from its markup: a plate shows a <see cref="GreenPlate"/> as a green bar,
/// 112 by 8 points.</summary>
public sealed class GreenPlates : ResourceDictionary
{
    public GreenPlates()
    {
        var plates = new DataTemplateSet();
        plates.Templates.Add(new DataTemplate(Bar) { DataType = typeof(GreenPlate) });
        var style = new Style();
        style.Selector.Types.Add(typeof(UIRoot3D));
        style.Setters.Add(new Setter(nameof(UIRoot3D.ContentTemplateSelector), plates));
        Styles.Add(style);
    }

    private static TemplateResult Bar() => new()
    {
        RootComponent = new Border { Width = 112, Height = 8, Background = new SolidColorBrush(Color.FromRgba(40, 200, 60)) },
    };
}
