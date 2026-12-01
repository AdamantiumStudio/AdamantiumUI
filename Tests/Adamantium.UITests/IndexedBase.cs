namespace Adamantium.UITests;

/// <summary>An indexer a derived type hides with one of its own.</summary>
internal class IndexedBase
{
    public double this[int position] => 1;
}
