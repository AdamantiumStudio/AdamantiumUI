using System.Collections.Generic;

namespace Adamantium.UI.Core.Automation;

/// <summary>A window that opens menus, drop-downs and dialogs inside itself, over its own content.</summary>
public interface IWindowLayersProvider
{
    /// <summary>What is dealt with before the rest: the content of the menu, the drop-down or the modal dialog open in
    /// front, or the window itself while there is none.</summary>
    IUIComponent FindFrontLayer();

    /// <summary>The peers of a layer <see cref="FindFrontLayer"/> gave.</summary>
    IReadOnlyList<AutomationPeer> GetLayerChildren(IUIComponent layer);
}
