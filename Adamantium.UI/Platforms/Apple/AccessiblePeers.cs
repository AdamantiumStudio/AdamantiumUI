using System;
using Adamantium.Apple.Foundation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>What the accessibility of Apple's systems reads in automation peers and does with them, the same on a Mac
/// and on an iPad.</summary>
internal static class AccessiblePeers
{
    /// <summary>Whether <paramref name="peer"/> is a row of a table: an item right in a grid - a cell, editable one
    /// too, is an item of a row.</summary>
    public static bool IsTableRow(AutomationPeer peer) =>
        peer.ControlType == AutomationControlType.DataItem && peer.GetParent()?.GetPattern(PatternId.Grid) != null;

    /// <summary>Whether <paramref name="peer"/> is a cell of a table: a grid's item that is not a row.</summary>
    public static bool IsCell(AutomationPeer peer) => peer.GetPattern(PatternId.GridItem) != null && !IsTableRow(peer);

    /// <summary>The text of a peer that tells it - not a password's; null for none.</summary>
    public static ITextProvider TextOf(AutomationPeer peer) =>
        peer.IsPassword ? null : peer.GetPattern(PatternId.Text) as ITextProvider;

    /// <summary>What is selected of a text, from its first character on.</summary>
    public static NSRange SelectionOf(ITextProvider text)
    {
        var start = Math.Clamp(Math.Min(text.SelectionStart, text.SelectionStart + text.SelectionLength), 0,
            text.Text.Length);
        return new NSRange(start, Math.Min(Math.Abs(text.SelectionLength), text.Text.Length - start));
    }

    /// <summary>What an item is selected among: the container its selection says, else its parent.</summary>
    public static AutomationPeer ContainerOf(AutomationPeer peer) =>
        (peer.GetPattern(PatternId.SelectionItem) as ISelectionItemProvider)?.SelectionContainer ?? peer.GetParent();

    /// <summary>Whether the element has a context menu.</summary>
    public static bool HasMenu(AutomationPeer peer) =>
        peer is UIComponentAutomationPeer { Owner: InputUIComponent { ContextMenu: not null } };

    /// <summary>Whether <see cref="Press"/> does anything.</summary>
    public static bool CanPress(AutomationPeer peer) =>
        peer.GetPattern(PatternId.Invoke) != null || peer.GetPattern(PatternId.Toggle) != null ||
        peer.GetPattern(PatternId.SelectionItem) != null || peer.GetPattern(PatternId.ExpandCollapse) != null;

    /// <summary>Invokes, toggles, selects or opens and shuts, by what the peer does.</summary>
    public static void Press(AutomationPeer peer)
    {
        if (peer.GetPattern(PatternId.Invoke) is IInvokeProvider invoke)
        {
            invoke.Invoke();
        }
        else if (peer.GetPattern(PatternId.Toggle) is IToggleProvider toggle)
        {
            toggle.Toggle();
        }
        else if (peer.GetPattern(PatternId.SelectionItem) is ISelectionItemProvider item)
        {
            item.Select();
        }
        else if (peer.GetPattern(PatternId.ExpandCollapse) is IExpandCollapseProvider expander)
        {
            SetExpanded(expander, expander.ExpandCollapseState == ExpandCollapseState.Collapsed);
        }
    }

    public static void SetExpanded(IExpandCollapseProvider expander, bool isExpanded)
    {
        if (isExpanded)
        {
            expander.Expand();
        }
        else
        {
            expander.Collapse();
        }
    }

    /// <summary>Moves a range a step up or down; one with no number yet starts from zero, or nearest to it.</summary>
    public static void Step(AutomationPeer peer, int direction)
    {
        if (peer.GetPattern(PatternId.RangeValue) is not IRangeValueProvider { IsReadOnly: false } range)
        {
            return;
        }

        var step = range.SmallChange > 0 ? range.SmallChange : (range.Maximum - range.Minimum) / 10;
        var value = double.IsNaN(range.Value)
            ? Math.Clamp(0, range.Minimum, range.Maximum)
            : Math.Clamp(range.Value + direction * step, range.Minimum, range.Maximum);
        range.SetValue(value);
    }
}
