namespace Adamantium.UI.Designer.Host;

/// <summary>An element found, as it is sent to the client.</summary>
internal sealed class DesignerHit
{
    public int Line { get; set; }
    public int Column { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public string Type { get; set; }
    // The markup file of an element a nested view built; absent for one of the previewed file.
    public string File { get; set; }

    /// <summary>Writes <paramref name="hit"/> for the client; null, left out of the answer, when nothing was found.</summary>
    public static DesignerHit From(HitTestResult hit)
    {
        if (!hit.IsFound)
        {
            return null;
        }

        return new DesignerHit
        {
            Line = hit.Line,
            Column = hit.Position,
            X = hit.X,
            Y = hit.Y,
            Width = hit.Width,
            Height = hit.Height,
            Type = hit.Type,
            File = hit.File
        };
    }
}
