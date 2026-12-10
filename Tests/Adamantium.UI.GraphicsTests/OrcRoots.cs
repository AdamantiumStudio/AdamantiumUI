using Adamantium.UI.Core.Markup;
using Adamantium.UI.GraphicsTests;
using Adamantium.UI3D;

// As the markup generator names a map to its assembly.
[assembly: MarkupSingleton(typeof(UIRoot3DMap), typeof(OrcRoots))]

namespace Adamantium.UI.GraphicsTests;

/// <summary>The game's map of roots, as compiled from its markup: an <see cref="OrcPlate"/> over every entity named Orc.
/// </summary>
public sealed class OrcRoots : UIRoot3DMap
{
    public OrcRoots()
    {
        var orcs = new UIRoot3DMapEntry { Root = typeof(OrcPlate) };
        orcs.Targets.Add(new EntityTarget { Name = "Orc" });
        Entries.Add(orcs);
    }
}
