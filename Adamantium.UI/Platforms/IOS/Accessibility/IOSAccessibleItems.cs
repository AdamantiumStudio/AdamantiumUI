using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>The items of one list as a tree is built of them: a list of many has elements for those in sight alone, and
/// VoiceOver gets the next one either way, so it can go on there.</summary>
internal sealed class IOSAccessibleItems
{
    // The item right before the next made one, and the made one right before the next item; null for none.
    private AutomationPeer _ahead;
    private IOSAccessibilityNode _last;

    /// <summary>Takes an item with no element of its own; true when it comes right after a made one.</summary>
    public bool TakeUnmade(AutomationPeer item, out IOSAccessibilityNode made)
    {
        made = _last;
        _last = null;
        _ahead = made == null ? item : null;
        return made != null;
    }

    /// <summary>Takes a made one; true with the item right before it when that has no element.</summary>
    public bool TakeMade(IOSAccessibilityNode node, out AutomationPeer ahead)
    {
        ahead = _ahead;
        _ahead = null;
        _last = node;
        return ahead != null;
    }
}
