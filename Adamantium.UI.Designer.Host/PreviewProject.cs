namespace Adamantium.UI.Designer.Host;

/// <summary>The build of the project a previewed file is in, as a client that builds it says: its assembly, and the files
/// of those it loads. With an empty <paramref name="AssemblyPath"/> the host looks for the project's last build.</summary>
public sealed record PreviewProject(string AssemblyPath, IReadOnlyList<string> References)
{
    /// <summary>Whether the client said which assembly it is.</summary>
    public bool IsKnown => AssemblyPath.Length > 0;
}
