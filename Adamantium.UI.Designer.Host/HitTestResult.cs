namespace Adamantium.UI.Designer.Host;

/// <summary>An authored element found for the client: its markup position (1-based line and column), its rectangle in the
/// frame's design space, its type, and the markup file of one a nested view built - null for the previewed file's.
/// </summary>
public sealed record HitTestResult(int Line, int Position, double X, double Y, double Width, double Height, string Type, string File)
{
    /// <summary>Nothing authored was found.</summary>
    public static HitTestResult None { get; } = new(0, 0, 0, 0, 0, 0, string.Empty, null);

    /// <summary>Whether an element was found.</summary>
    public bool IsFound => Line > 0;
}
