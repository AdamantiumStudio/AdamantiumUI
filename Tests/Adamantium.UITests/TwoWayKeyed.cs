namespace Adamantium.UITests;

/// <summary>Indexed by a number and by text alike, each answering differently: which one a path reaches shows which was
/// chosen.</summary>
internal sealed class TwoWayKeyed
{
    public double this[int position] => position * 10;

    public double this[string name] => name.Length;
}
