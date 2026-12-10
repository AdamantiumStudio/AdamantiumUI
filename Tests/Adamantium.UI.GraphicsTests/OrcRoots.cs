using Adamantium.UI.Core.MarkupExtensions;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.GraphicsTests;
using Adamantium.UI3D;

// As the markup generator names a map to its assembly.
[assembly: MarkupSingleton(typeof(UIRoot3DMap), typeof(OrcRoots))]

namespace Adamantium.UI.GraphicsTests;

/// <summary>The game's map of roots, as compiled from its markup: an <see cref="OrcPlate"/> over every entity named Orc,
/// a <see cref="GreenRoot"/> over every one named Green, and the scene's resources (<see cref="GreenPlates"/>) linked
/// once.</summary>
public sealed class OrcRoots : UIRoot3DMap
{
    public OrcRoots()
    {
        Resources = new ResourceDictionary();
        Resources.Includes.Add(new ResourceLink { Source = typeof(GreenPlates) });
        var orcs = new UIRoot3DMapEntry { Root = typeof(OrcPlate) };
        orcs.Targets.Add(new EntityTarget { Name = "Orc" });
        Entries.Add(orcs);
        var greens = new UIRoot3DMapEntry { Root = typeof(GreenRoot) };
        greens.Targets.Add(new EntityTarget { Name = "Green" });
        Entries.Add(greens);
    }
}
