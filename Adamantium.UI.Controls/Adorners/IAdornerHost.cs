using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Adorners;

/// <summary>A window that owns an <see cref="AdornerLayer"/>, so tooling drives the overlay without casting to a concrete window.
/// It is not on <c>IWindow</c> because Core does not reference Controls.</summary>
public interface IAdornerHost
{
    AdornerLayer AdornerLayer { get; }

    /// <summary>Finds the host that draws the decorations of <paramref name="element"/>: the nearest above it - a window,
    /// a plate of the scene - or, inside an open popup, the one the popup is shown by. False outside every host.</summary>
    static bool TryFind(IUIComponent element, out IAdornerHost host)
    {
        host = Popup.FindPopupHost(element) as IAdornerHost;
        return host != null;
    }
}
