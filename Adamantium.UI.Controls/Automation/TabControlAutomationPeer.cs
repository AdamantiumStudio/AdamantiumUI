using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="TabControl"/>: its tabs - every one, a virtualizing strip's unbuilt ones as
/// stand-ins - then the button that lists the tabs that do not fit, then the page of the tab selected, and the cover over it while that tab is busy.</summary>
public class TabControlAutomationPeer : ItemsControlAutomationPeer, ISelectionProvider
{
    public TabControlAutomationPeer(TabControl owner) : base(owner)
    {
    }

    public override AutomationControlType ControlType => AutomationControlType.Tab;

    protected override AutomationControlType ItemControlType => AutomationControlType.TabItem;

    public bool CanSelectMultiple => false;

    public bool IsSelectionRequired => true;

    public IReadOnlyList<AutomationPeer> GetSelection() =>
        [.. base.ChildrenCore().Where(child => child.GetPattern(PatternId.SelectionItem) is ISelectionItemProvider { IsSelected: true })];

    protected override UIComponent ContainerAt(int index) => ((TabControl)Owner).ContainerOfTab(index) as UIComponent;

    /// <summary>A tab a virtualizing strip has not made yet is found by the id its tab will have.</summary>
    protected internal override string AutomationIdOfItem(object item) => AutomationIdFromContainerStyle(item);

    /// <summary>...and called by the name its tab will have: the one the container style gives, else the item as text.
    /// </summary>
    protected internal override string NameOfItem(object item) =>
        NameFromContainerStyle(item) is { Length: > 0 } name ? name : base.NameOfItem(item);

    protected override IReadOnlyList<AutomationPeer> ChildrenCore()
    {
        var tabs = (TabControl)Owner;
        var children = new List<AutomationPeer>(base.ChildrenCore());
        if (tabs.GetTemplateChild("PART_TabOverflow") is UIComponent overflow && overflow.GetAutomationPeer() is { } more)
        {
            children.Add(more);
        }

        if (tabs.GetTemplateChild("PART_SelectedContentHost") is UIComponent page)
        {
            Collect(page, children);
        }

        // A busy tab's page is under the theme's cover: its indicator is what a user sees there.
        foreach (var part in BusyCovers)
        {
            if (tabs.GetTemplateChild(part) is UIComponent { Visibility: Visibility.Visible } cover)
            {
                Collect(cover, children);
            }
        }

        return children;
    }

    private static readonly string[] BusyCovers = ["BusyCover", "FlyoutBusyCover"];
}
