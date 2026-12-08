namespace Adamantium.UITests;

/// <summary>A record of a table whose rows are dragged: compared by reference, shown by its name.</summary>
internal sealed class DraggedRecord
{
    public string Name { get; init; }

    public override string ToString() => Name;
}
