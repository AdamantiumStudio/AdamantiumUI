using Adamantium.Localization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>Which <see cref="UIRoot3D"/> goes on which entities: what the world's code writes once, in markup
/// (a file with this at its root, one to an assembly). Each root is made only for an entity it goes on. Its resources are
/// held in the scene's UI under the map itself, and let go of with it.</summary>
public class UIRoot3DMap : AdamantiumComponent, IMarkupSingleton
{
    /// <summary>Resources every root of the scene finds by key - its styles among them - and the dictionaries they link:
    /// global to the scene's UI, as an application blueprint's are to the application; those of every map of the world's
    /// code together.</summary>
    public ResourceDictionary Resources { get; set; }

    /// <summary>The words of its entries' kinds (<see cref="UIRoot3DMapEntry.Kind"/>), each kind's name a key: what an
    /// editor lists them by, in its language.</summary>
    public LocalizedStrings Phrases { get; set; }

    /// <summary>The roots and the entities each goes on, in the order written.</summary>
    [Content]
    public List<UIRoot3DMapEntry> Entries { get; } = [];
}
