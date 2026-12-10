namespace Adamantium.UI3D;

/// <summary>What gave a resource key of the scene's maps: the linked dictionary's type, or none for a map's own entries,
/// and the assembly whose map it is.</summary>
internal readonly record struct KeySource(Type Dictionary, string Assembly);
