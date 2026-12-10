using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;

namespace Adamantium.UI3D;

/// <summary>Which <see cref="UIRoot3D"/> goes on which entities: what the world's code writes once, in markup
/// (a file with this at its root, one to an assembly). Each root is made only for an entity it goes on.</summary>
public class UIRoot3DMap : IMarkupSingleton
{
    /// <summary>The roots and the entities each goes on, in the order written.</summary>
    [Content]
    public List<UIRoot3DMapEntry> Entries { get; } = [];
}
