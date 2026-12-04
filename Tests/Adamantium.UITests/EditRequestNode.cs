using Adamantium.Core.Collections;

namespace Adamantium.UITests;

/// <summary>A tree's item for the edit request tests: a name and the items under it.</summary>
internal sealed class EditRequestNode
{
    public EditRequestNode(string name) => Name = name;

    public string Name { get; }

    public TrackingCollection<EditRequestNode> Children { get; } = [];

    public override string ToString() => Name;
}
