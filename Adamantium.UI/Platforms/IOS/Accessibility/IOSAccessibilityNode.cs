using System;
using System.Collections.Generic;
using System.Globalization;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>An element of a window as VoiceOver meets it: one it stops at, or a container of others. What it answers is
/// read from its automation peer as it is asked. On the loop.</summary>
internal sealed class IOSAccessibilityNode(AutomationPeer peer)
{
    private IOSAccessibilityNode _beside;
    private bool _isAfter;

    public AutomationPeer Peer => peer;

    /// <summary>The container it stands in, which UIKit asks for; null for one right in the window.</summary>
    public IOSAccessibilityNode Parent { get; private set; }

    /// <summary>Whether VoiceOver stops at it; else it is a container.</summary>
    public bool IsElement { get; private set; }

    /// <summary>What a container holds, in the order it is read.</summary>
    public List<IOSAccessibilityNode> Children { get; } = [];

    /// <summary>Whether it stands for an item that a list has made no element for yet.</summary>
    public bool IsUnmade => _beside != null;

    public UIAccessibilityContainerType ContainerType => IsElement
        ? UIAccessibilityContainerType.None
        : IOSAccessibilityRoles.FindContainerType(peer);

    public UIAccessibilityTraits Traits => IsElement
        ? IOSAccessibilityRoles.FindTraits(peer)
        : UIAccessibilityTraits.None;

    /// <summary>Whether text is typed into it: a field, or a drop-down that takes other values than its own.</summary>
    public bool TakesText => IsElement && peer.ControlType switch
    {
        AutomationControlType.Edit or AutomationControlType.Document => true,
        AutomationControlType.ComboBox => peer.GetPattern(PatternId.Text) != null,
        _ => false
    };

    /// <summary>What it is called; an item of a list, by all the text it shows.</summary>
    public string Label => IsElement && peer.ControlType == AutomationControlType.ListItem && !IsNamedByAuthor
        ? ReadItem()
        : peer.Name;

    public string Hint => peer.HelpText;

    /// <summary>What it holds: whether it is on ("1", "0", or "2" for neither), its number or its text; empty for
    /// nothing, and for a password.</summary>
    public string Value
    {
        get
        {
            if (peer.IsPassword)
            {
                return string.Empty;
            }

            if (peer.GetPattern(PatternId.Toggle) is IToggleProvider toggle)
            {
                return toggle.ToggleState switch
                {
                    ToggleState.On => "1",
                    ToggleState.Indeterminate => "2",
                    _ => "0"
                };
            }

            if (peer.GetPattern(PatternId.RangeValue) is IRangeValueProvider range)
            {
                return ReadNumber(range);
            }

            // A cell is called by its value.
            return AccessiblePeers.IsCell(peer)
                ? string.Empty
                : (peer.GetPattern(PatternId.Value) as IValueProvider)?.Value ??
                  AccessiblePeers.TextOf(peer)?.Text ?? string.Empty;
        }
    }

    public UIAccessibilityExpandedStatus ExpandedStatus =>
        FindExpander()?.ExpandCollapseState switch
        {
            ExpandCollapseState.Expanded => UIAccessibilityExpandedStatus.Expanded,
            ExpandCollapseState.Collapsed => UIAccessibilityExpandedStatus.Collapsed,
            _ => UIAccessibilityExpandedStatus.Unsupported
        };

    /// <summary>What opens and shuts it; of the first cell of a row, the row, which VoiceOver does not stop at. Null
    /// for nothing.</summary>
    public IExpandCollapseProvider FindExpander()
    {
        var isFirstCell = AccessiblePeers.IsCell(peer) &&
                          peer.GetPattern(PatternId.GridItem) is IGridItemProvider { Column: 0 };
        var opened = isFirstCell && peer.GetParent() is { } row && AccessiblePeers.IsTableRow(row) ? row : peer;
        return opened.GetPattern(PatternId.ExpandCollapse) as IExpandCollapseProvider;
    }

    /// <summary>Whether activating it presses it; a field of text is touched instead, which brings the keyboard and
    /// puts the caret.</summary>
    public bool CanPress => IsElement && peer.IsEnabled && !TakesText && AccessiblePeers.CanPress(peer);

    /// <summary>Whether it opens by another action than the one that activates it.</summary>
    public bool OpensApart => IsElement && peer.IsEnabled &&
        ExpandedStatus != UIAccessibilityExpandedStatus.Unsupported &&
        (TakesText || peer.GetPattern(PatternId.Invoke) != null || peer.GetPattern(PatternId.Toggle) != null ||
         peer.GetPattern(PatternId.SelectionItem) != null);

    public bool HasMenu => IsElement && AccessiblePeers.HasMenu(peer);

    /// <summary>Where it is seen, in the window's units; empty while it is not.</summary>
    public Rect FindPlace(IRootVisualComponent window) => IsUnmade
        ? IOSAccessiblePlace.FindBeside(_beside.FindPlace(window), _isAfter)
        : IOSAccessiblePlace.Find(peer, window);

    /// <summary>Puts it into a tree anew, in <paramref name="parent"/> or right in the window.</summary>
    public void Settle(IOSAccessibilityNode parent, bool isElement)
    {
        Parent = parent;
        IsElement = isElement;
        _beside = null;
        Children.Clear();
    }

    /// <summary>The same for an item not made yet, which is on from <paramref name="made"/> or back from it.</summary>
    public void SettleBeside(IOSAccessibilityNode made, bool isAfter)
    {
        Settle(made.Parent, isElement: true);
        _beside = made;
        _isAfter = isAfter;
    }

    private bool IsNamedByAuthor =>
        peer is UIComponentAutomationPeer { Owner: var owner } && AutomationProperties.GetName(owner) != null;

    private string ReadItem()
    {
        var texts = new List<string>();
        if (peer.Name is { Length: > 0 } name)
        {
            texts.Add(name);
        }

        CollectTexts(peer.GetChildren(), texts);
        return string.Join(", ", texts);
    }

    // The texts and named pictures that are no elements of their own.
    private static void CollectTexts(IReadOnlyList<AutomationPeer> peers, List<string> into)
    {
        foreach (var part in peers)
        {
            var isText = part.ControlType is AutomationControlType.Text or AutomationControlType.Image;
            if (isText && part.Name is { Length: > 0 } name && !part.IsOffscreen && !into.Contains(name))
            {
                into.Add(name);
            }

            if (isText || IOSAccessibilityRoles.FindKind(part) == IOSAccessibleKind.LookedThrough)
            {
                CollectTexts(part.GetChildren(), into);
            }
        }
    }

    private string ReadNumber(IRangeValueProvider range)
    {
        if (double.IsNaN(range.Value))
        {
            return string.Empty;
        }

        var length = range.Maximum - range.Minimum;
        return peer.ControlType == AutomationControlType.ProgressBar && length > 0
            ? ((range.Value - range.Minimum) / length).ToString("P0", CultureInfo.CurrentCulture)
            : range.Value.ToString("0.###", CultureInfo.CurrentCulture);
    }
}
