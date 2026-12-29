using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>What an automation peer is to VoiceOver on an iPad and an iPhone: whether it stops there, and what it says
/// that the element is.</summary>
internal static class IOSAccessibilityRoles
{
    /// <summary>What VoiceOver does as it comes to <paramref name="peer"/>.</summary>
    public static IOSAccessibleKind FindKind(AutomationPeer peer)
    {
        switch (peer.ControlType)
        {
            case AutomationControlType.Separator or AutomationControlType.ScrollBar or AutomationControlType.ToolTip:
            case AutomationControlType.Button or AutomationControlType.DataItem when IsBlank(peer):
                return IOSAccessibleKind.Skipped;

            case AutomationControlType.Thumb:
                return peer.GetPattern(PatternId.RangeValue) != null
                    ? IOSAccessibleKind.LastStop
                    : IOSAccessibleKind.Skipped;

            case AutomationControlType.Text when !AccessiblePeers.IsCell(peer):
            case AutomationControlType.Image:
                return HasName(peer) ? IOSAccessibleKind.Stop : IOSAccessibleKind.LookedThrough;

            case AutomationControlType.ComboBox or AutomationControlType.SplitButton:
                return IOSAccessibleKind.LastStop;

            // Its rows come next while they are shown.
            case AutomationControlType.Button or AutomationControlType.MenuItem
                when peer.GetPattern(PatternId.ExpandCollapse) is IExpandCollapseProvider rows:
                return peer.ControlType == AutomationControlType.MenuItem &&
                       rows.ExpandCollapseState == ExpandCollapseState.Expanded
                    ? IOSAccessibleKind.Stop
                    : IOSAccessibleKind.LastStop;

            case AutomationControlType.List or AutomationControlType.Tree or AutomationControlType.DataGrid
                or AutomationControlType.Table:
                return IOSAccessibleKind.Container;

            case AutomationControlType.DataItem when IsRowOfCells(peer):
                return IOSAccessibleKind.LookedThrough;

            // A field of parts, as a date is, or a range of two ends.
            case AutomationControlType.Edit or AutomationControlType.Slider when peer.GetChildren().Count > 0:
            case AutomationControlType.Calendar or AutomationControlType.Header or AutomationControlType.Menu
                or AutomationControlType.MenuBar or AutomationControlType.StatusBar or AutomationControlType.Tab
                or AutomationControlType.TitleBar or AutomationControlType.ToolBar or AutomationControlType.Window:
                return FindKindOfGroup(peer);

            case AutomationControlType.Group when peer.GetPattern(PatternId.ExpandCollapse) != null:
                return IOSAccessibleKind.Stop;

            case AutomationControlType.Group or AutomationControlType.Pane or AutomationControlType.Custom
                or AutomationControlType.Document:
                return IsActedOn(peer) && peer.GetChildren().Count == 0
                    ? IOSAccessibleKind.Stop
                    : FindKindOfGroup(peer);

            default:
                return IOSAccessibleKind.Stop;
        }
    }

    /// <summary>What a container says it is.</summary>
    public static UIAccessibilityContainerType FindContainerType(AutomationPeer peer) => peer.ControlType switch
    {
        AutomationControlType.List or AutomationControlType.Tree => UIAccessibilityContainerType.List,
        AutomationControlType.DataGrid or AutomationControlType.Table
            when peer.GetPattern(PatternId.Grid) != null => UIAccessibilityContainerType.DataTable,
        _ => UIAccessibilityContainerType.SemanticGroup
    };

    /// <summary>What an element says it is; a field of text says so by itself.</summary>
    public static UIAccessibilityTraits FindTraits(AutomationPeer peer)
    {
        var traits = FindTraitsOfType(peer);
        if (!peer.IsEnabled)
        {
            traits |= UIAccessibilityTraits.NotEnabled;
        }

        if (peer.GetPattern(PatternId.SelectionItem) is ISelectionItemProvider { IsSelected: true })
        {
            traits |= UIAccessibilityTraits.Selected;
        }

        if (peer.GetPattern(PatternId.RangeValue) is IRangeValueProvider { IsReadOnly: false })
        {
            traits |= UIAccessibilityTraits.Adjustable;
        }

        return traits;
    }

    private static UIAccessibilityTraits FindTraitsOfType(AutomationPeer peer) => peer.ControlType switch
    {
        AutomationControlType.CheckBox => UIAccessibilityTraits.Button | UIAccessibilityTraits.ToggleButton,
        AutomationControlType.Button or AutomationControlType.SplitButton or AutomationControlType.MenuItem
            when peer.GetPattern(PatternId.Toggle) != null =>
            UIAccessibilityTraits.Button | UIAccessibilityTraits.ToggleButton,
        // One that is typed into is a field of text, not a button.
        AutomationControlType.ComboBox when peer.GetPattern(PatternId.Text) != null => UIAccessibilityTraits.None,
        AutomationControlType.Button or AutomationControlType.SplitButton or AutomationControlType.MenuItem
            or AutomationControlType.ComboBox or AutomationControlType.RadioButton or AutomationControlType.TabItem =>
            UIAccessibilityTraits.Button,
        AutomationControlType.HeaderItem or AutomationControlType.Group when AccessiblePeers.CanPress(peer) =>
            UIAccessibilityTraits.Button,
        AutomationControlType.HeaderItem => UIAccessibilityTraits.Header,
        AutomationControlType.Hyperlink => UIAccessibilityTraits.Link,
        AutomationControlType.Image => UIAccessibilityTraits.Image,
        AutomationControlType.ProgressBar => UIAccessibilityTraits.UpdatesFrequently,
        AutomationControlType.Text => UIAccessibilityTraits.StaticText,
        _ => UIAccessibilityTraits.None
    };

    private static IOSAccessibleKind FindKindOfGroup(AutomationPeer peer) =>
        HasName(peer) ? IOSAccessibleKind.Container : IOSAccessibleKind.LookedThrough;

    private static bool IsRowOfCells(AutomationPeer peer) => AccessiblePeers.IsTableRow(peer) &&
        peer.GetParent().ControlType is AutomationControlType.DataGrid or AutomationControlType.Table;

    private static bool IsActedOn(AutomationPeer peer) => AccessiblePeers.CanPress(peer) ||
        peer.GetPattern(PatternId.RangeValue) != null || peer.GetPattern(PatternId.Value) != null ||
        peer.GetPattern(PatternId.Text) != null;

    // A place with nothing in it, as a day of another month in a calendar.
    private static bool IsBlank(AutomationPeer peer) => !HasName(peer) && peer.GetChildren().Count == 0 &&
        !(peer.IsEnabled && AccessiblePeers.CanPress(peer));

    private static bool HasName(AutomationPeer peer) => !string.IsNullOrWhiteSpace(peer.Name);
}
