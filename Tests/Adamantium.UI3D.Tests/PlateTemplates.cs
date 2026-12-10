using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI3D.Tests;

/// <summary>A game's dictionary, as compiled from its markup: plates show a <see cref="PlateModel"/> as its name.</summary>
public sealed class PlateTemplates : ResourceDictionary
{
    public PlateTemplates()
    {
        var plates = new DataTemplateSet();
        plates.Templates.Add(new DataTemplate(ShownName) { DataType = typeof(PlateModel) });
        var style = new Style();
        style.Selector.Types.Add(typeof(UIRoot3D));
        style.Setters.Add(new Setter(nameof(UIRoot3D.ContentTemplateSelector), plates));
        Styles.Add(style);
    }

    private static TemplateResult ShownName()
    {
        var name = new TextBlock { Name = "PlateName" };
        name.SetBinding(nameof(TextBlock.Text), new Binding(nameof(PlateModel.Name)));
        return new TemplateResult { RootComponent = name };
    }
}
