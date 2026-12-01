using System.Collections.ObjectModel;

namespace Adamantium.UITests;

/// <summary>Ships by their number: an int that is a key, not a position, so the collection's Count says nothing of it.</summary>
internal sealed class KeyedShips : KeyedCollection<int, IndexedPart>
{
    protected override int GetKeyForItem(IndexedPart item) => (int)item.Mass;
}
