using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's dictionary, as compiled from its markup: its templates (<see cref="Key"/>) show a
/// <see cref="GreenPlate"/> as a green bar, 112 by 8 points.</summary>
public sealed class GreenPlates : ResourceDictionary
{
    public const string Key = "GreenTemplates";

    public GreenPlates()
    {
        var plates = new DataTemplateSet();
        plates.Templates.Add(new DataTemplate(Bar) { DataType = typeof(GreenPlate) });
        Add(Key, plates);
    }

    private static TemplateResult Bar() => new()
    {
        RootComponent = new Border { Width = 112, Height = 8, Background = new SolidColorBrush(Color.FromRgba(40, 200, 60)) },
    };
}
