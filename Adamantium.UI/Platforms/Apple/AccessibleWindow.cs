using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>The automation peers of one window, found by place, by the keyboard and by one another.</summary>
/// <param name="root">The window's own peer, whose children are the window's elements; null for none.</param>
internal sealed class AccessibleWindow(Func<AutomationPeer> root)
{
    /// <summary>The window's own peer; it stands for the view, not for an element.</summary>
    public AutomationPeer Root => root();

    /// <summary>The window; null for none.</summary>
    public IUIComponent Element => (root() as UIComponentAutomationPeer)?.Owner;

    /// <summary>Whether <paramref name="element"/> is in the window, or in a dialog shown inside it.</summary>
    public bool Holds(IUIComponent element) => Element is { } window && element?.RootVisual is { } root &&
        (ReferenceEquals(root, window) || ReferenceEquals(root.Window, window));

    /// <summary>What is dealt with before the rest: an open menu, drop-down or modal dialog, else the window; null for
    /// none.</summary>
    public IUIComponent FindFrontLayer() => (root() as IWindowLayersProvider)?.FindFrontLayer() ?? Element;

    /// <summary>The peers of a layer <see cref="FindFrontLayer"/> gave.</summary>
    public IReadOnlyList<AutomationPeer> GetChildren(IUIComponent layer) =>
        (root() as IWindowLayersProvider)?.GetLayerChildren(layer) ?? root()?.GetChildren() ?? [];

    /// <summary>The parent of <paramref name="peer"/>; null for one of the window's own.</summary>
    public AutomationPeer FindParent(AutomationPeer peer)
    {
        var parent = peer.GetParent();
        return parent == null || ReferenceEquals(parent, root()) ? null : parent;
    }

    /// <summary>The deepest peer under a point on screen; null outside the window's elements.</summary>
    public AutomationPeer FindAt(PixelPoint screen)
    {
        if (Element is not IRootVisualComponent window || window is not IInputComponent input)
        {
            return null;
        }

        return FindAround(
            PointerDevice.HitTestTopmost(input, window.PointToClient(screen), hover: true) as IUIComponent);
    }

    /// <summary>What has the keyboard in the window, or the nearest above it that automation knows; null for none.
    /// </summary>
    public AutomationPeer FindFocused() =>
        Element is { } window ? FindAround(FocusManager.GetFocusedElement(window) as IUIComponent) : null;

    // The peer of the element, or of the nearest above it that has one; the window's own is none.
    private AutomationPeer FindAround(IUIComponent element)
    {
        for (var node = element; node != null; node = node.VisualParent)
        {
            if (node.GetAutomationPeer() is { } peer && !ReferenceEquals(peer, root()))
            {
                return peer;
            }
        }

        return null;
    }
}
