namespace Adamantium.UI3D;

/// <summary>How a universe's roots share the screen (<see cref="UIRoot3D"/>): which covers which, whether one hides
/// with what it marks, whether they gather into stacks. One a universe, among its satellites, given with its instance
/// of the UI (<see cref="UniverseUIBuilder"/>), all on. Read every frame, on the universe's thread.</summary>
public sealed class UIRoot3DOptions
{
    /// <summary>Whether a nearer root covers a farther one among those seen through walls
    /// (<see cref="UIRoot3D.ShowsThroughWalls"/>); off, the one put on the world later covers the one before it.
    /// The rest always go by their depth.</summary>
    public bool SortsByDistance { get; set; } = true;

    /// <summary>Whether a root hides while what it marks is covered (<see cref="UIRoot3D.IsCovered"/>).</summary>
    public bool HidesCovered { get; set; } = true;

    /// <summary>Whether roots that stack (<see cref="UIRoot3D.CanStack"/>) gather into one where they overlap.</summary>
    public bool Stacks { get; set; } = true;
}
