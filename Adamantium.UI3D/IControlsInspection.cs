using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>The scene's controls looked into as a visual tree explorer looks into a window; a satellite of the universe
/// given its UI (<see cref="UniverseUIBuilder"/>).</summary>
public interface IControlsInspection
{
    /// <summary>Whether the pointer over a plate frames the control under it and a press chooses it, the control left
    /// untouched; beside the plates the pointer stays the game's.</summary>
    bool IsPicking { get; set; }

    /// <summary>The control framed as hovered while picking - by the pointer, or by <see cref="Hover"/>; null for none.
    /// </summary>
    IUIComponent Hovered { get; }

    /// <summary>The control chosen, framed in its plate as it is chosen until picking stops, and remembered after; null
    /// for none.</summary>
    IUIComponent Chosen { get; }

    /// <summary><see cref="Chosen"/> changed, by a press while picking or by <see cref="Choose"/>; raised on the thread
    /// of the scene's controls.</summary>
    event EventHandler ChosenChanged;

    /// <summary>Chooses <paramref name="control"/>, one of a plate's, or none for null: on the thread of the scene's
    /// controls, from any.</summary>
    void Choose(IUIComponent control);

    /// <summary>Frames <paramref name="control"/> as hovered, or none for null - a row of a tree of the controls pointed
    /// at: on the thread of the scene's controls, from any.</summary>
    void Hover(IUIComponent control);
}
