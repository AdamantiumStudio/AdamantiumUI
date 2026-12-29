using Adamantium.Localization;

namespace Adamantium.UI3D;

/// <summary>A kind of root the world has (<see cref="UIRoot3DKinds.Present"/>): its name, and the words of the map that
/// named it - its name a key there - to list it by.</summary>
public sealed class UIRoot3DKind
{
    public UIRoot3DKind(string name, LocalizedStrings phrases)
    {
        Name = name;
        Phrases = phrases;
    }

    /// <summary>The kind's name, as the map entries give it (<see cref="UIRoot3DMapEntry.Kind"/>).</summary>
    public string Name { get; }

    /// <summary>The words of the map that named it (<see cref="UIRoot3DMap.Phrases"/>); null when it gives none.</summary>
    public LocalizedStrings Phrases { get; }
}
