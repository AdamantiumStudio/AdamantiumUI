namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>What the Trees page can show: a drive, or a folder where an application is not let read a whole one.</summary>
public sealed class TreeFolder(string name, string path)
{
    /// <summary>What the list of drives calls it.</summary>
    public string Name { get; } = name;

    /// <summary>Where it is.</summary>
    public string Path { get; } = path;

    public override string ToString() => Name;
}
