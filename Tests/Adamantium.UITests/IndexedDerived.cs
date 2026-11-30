namespace Adamantium.UITests;

/// <summary>Hides its base's typed indexer with one that gives an object: still the one C# calls, and so the one a path
/// reaches.</summary>
internal sealed class IndexedDerived : IndexedBase
{
    public new object this[int position] => 2;
}
