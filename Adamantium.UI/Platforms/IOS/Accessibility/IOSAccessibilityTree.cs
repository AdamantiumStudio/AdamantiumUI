using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>What VoiceOver finds in a window, in the order it reads: the elements of the menu, the drop-down or the
/// modal dialog in front, or of the whole window. Built anew when the window changes; on the loop.</summary>
internal sealed class IOSAccessibilityTree(AccessibleWindow window)
{
    private readonly Dictionary<int, IOSAccessibilityNode> _nodes = [];
    private readonly List<int> _order = [];

    /// <summary>What it is of; null before the first is built.</summary>
    public IUIComponent Layer { get; private set; }

    /// <summary>The elements and containers right in the window.</summary>
    public List<IOSAccessibilityNode> Children { get; } = [];

    /// <summary>Builds the tree of the window as it is now; an element there still stays the same node.</summary>
    public IOSAccessibilityTree Renew()
    {
        var renewed = new IOSAccessibilityTree(window) { Layer = window.FindFrontLayer() };
        if (renewed.Layer != null && window.Element is IRootVisualComponent root)
        {
            renewed.Add(window.GetChildren(renewed.Layer), null, new IOSAccessibleItems(), null, root, this);
        }

        return renewed;
    }

    /// <summary>The node of <paramref name="peer"/>; null for one that has none.</summary>
    public IOSAccessibilityNode Find(AutomationPeer peer) =>
        peer != null && _nodes.TryGetValue(peer.RuntimeId, out var node) && ReferenceEquals(node.Peer, peer)
            ? node
            : null;

    /// <summary>The nearest element from <paramref name="peer"/> up that VoiceOver stops at; null for none.</summary>
    public IOSAccessibilityNode FindElementAround(AutomationPeer peer)
    {
        for (var at = peer; at != null; at = window.FindParent(at))
        {
            if (Find(at) is { IsElement: true } node)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>The element of <paramref name="peer"/>, or the first in it, as in a row of a table; null for none.
    /// </summary>
    public IOSAccessibilityNode FindElementIn(AutomationPeer peer)
    {
        if (Find(peer) is { IsElement: true } node)
        {
            return node;
        }

        foreach (var child in peer.GetChildren())
        {
            if (FindElementIn(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The first element VoiceOver stops at; null for none.</summary>
    public IOSAccessibilityNode FindFirstElement() => FindFirstElement(Children);

    /// <summary>Whether <paramref name="other"/> has the same elements in the same order.</summary>
    public bool HasSameElements(IOSAccessibilityTree other) =>
        _order.SequenceEqual(other._order);

    private static IOSAccessibilityNode FindFirstElement(List<IOSAccessibilityNode> nodes)
    {
        foreach (var node in nodes)
        {
            if ((node.IsElement ? node : FindFirstElement(node.Children)) is { } first)
            {
                return first;
            }
        }

        return null;
    }

    // Around is the element the peers belong to, whose texts and pictures are told as its own; null for none.
    private void Add(IReadOnlyList<AutomationPeer> peers, IOSAccessibilityNode parent, IOSAccessibleItems items,
        AutomationPeer around, IRootVisualComponent root, IOSAccessibilityTree previous)
    {
        foreach (var peer in peers)
        {
            if (IsUnmade(peer))
            {
                AddUnmade(peer, items, previous);
                Add(peer.GetChildren(), parent, items, null, root, previous);
                continue;
            }

            var kind = IOSAccessibilityRoles.FindKind(peer);
            switch (kind)
            {
                case IOSAccessibleKind.LookedThrough:
                    Add(peer.GetChildren(), parent, FindItemsOf(peer, items), around, root, previous);
                    break;

                case IOSAccessibleKind.Container:
                    AddContainer(peer, parent, items, root, previous);
                    break;

                case IOSAccessibleKind.Stop or IOSAccessibleKind.LastStop
                    when !IsToldBy(around, peer) && !IOSAccessiblePlace.Find(peer, root).IsEmpty:
                    var node = previous.Find(peer) ?? new IOSAccessibilityNode(peer);
                    node.Settle(parent, isElement: true);
                    AddMade(node, items, previous);
                    if (kind == IOSAccessibleKind.Stop)
                    {
                        Add(peer.GetChildren(), parent, FindItemsOf(peer, items), peer, root, previous);
                    }

                    break;
            }
        }
    }

    private void AddContainer(AutomationPeer peer, IOSAccessibilityNode parent, IOSAccessibleItems items,
        IRootVisualComponent root, IOSAccessibilityTree previous)
    {
        var node = previous.Find(peer) ?? new IOSAccessibilityNode(peer);
        node.Settle(parent, isElement: false);
        Add(peer.GetChildren(), node, new IOSAccessibleItems(), null, root, previous);
        if (node.Children.Count > 0)
        {
            AddMade(node, items, previous);
        }
    }

    private void AddMade(IOSAccessibilityNode node, IOSAccessibleItems items, IOSAccessibilityTree previous)
    {
        if (items.TakeMade(node, out var ahead))
        {
            var unmade = previous.Find(ahead) ?? new IOSAccessibilityNode(ahead);
            unmade.SettleBeside(node, isAfter: false);
            Append(unmade);
        }

        Append(node);
    }

    private void AddUnmade(AutomationPeer peer, IOSAccessibleItems items, IOSAccessibilityTree previous)
    {
        if (items.TakeUnmade(peer, out var made))
        {
            var unmade = previous.Find(peer) ?? new IOSAccessibilityNode(peer);
            unmade.SettleBeside(made, isAfter: true);
            Append(unmade);
        }
    }

    private void Append(IOSAccessibilityNode node)
    {
        if (_nodes.TryAdd(node.Peer.RuntimeId, node))
        {
            _order.Add(node.Peer.RuntimeId);
            (node.Parent?.Children ?? Children).Add(node);
        }
    }

    // The rows under a row of a tree go on in its list, as the cells of a row do; anything else has items of its own.
    private static IOSAccessibleItems FindItemsOf(AutomationPeer peer, IOSAccessibleItems items) =>
        peer.ControlType == AutomationControlType.TreeItem || AccessiblePeers.IsTableRow(peer)
            ? items
            : new IOSAccessibleItems();

    /// <summary>Whether <paramref name="peer"/> stands for an item of a list that has no element yet.</summary>
    public static bool IsUnmade(AutomationPeer peer) => peer is not UIComponentAutomationPeer &&
        peer.GetPattern(PatternId.ScrollItem) != null && peer.BoundingRectangle.IsEmpty;

    private static bool IsToldBy(AutomationPeer around, AutomationPeer peer) => around != null &&
        peer.ControlType is AutomationControlType.Text or AutomationControlType.Image &&
        (around.ControlType != AutomationControlType.Group || peer.Name == around.Name);
}
