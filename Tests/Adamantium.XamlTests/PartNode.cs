using System.Collections.Generic;

namespace Adamantium.XamlTests;

/// <summary>A row of a tree or a table in a test, with the rows under it.</summary>
public sealed class PartNode(string code, params PartNode[] children)
{
    public string Code => code;

    public int Size => code.Length;

    public IReadOnlyList<PartNode> Children => children;

    public override string ToString() => code;
}
