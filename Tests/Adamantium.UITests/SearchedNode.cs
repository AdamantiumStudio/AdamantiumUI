namespace Adamantium.UITests;

/// <summary>A node of a tree searched through a filter: its name, and children that tell how many follow them.</summary>
internal sealed class SearchedNode
{
    public SearchedNode(string name, SearchedNode parent = null)
    {
        Name = name;
        parent?.Children.Add(this);
    }

    public string Name { get; }

    public CountedChildren Children { get; } = new();

    public override string ToString() => Name;
}
