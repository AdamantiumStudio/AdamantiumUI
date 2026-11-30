using System.Collections.Generic;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="Marquee"/>: a group of what it shows, read once - of the content and the copy a
/// ribbon shows after it, the one in sight.</summary>
public class MarqueeAutomationPeer : UIComponentAutomationPeer
{
    public MarqueeAutomationPeer(Marquee owner) : base(owner)
    {
    }

    public override AutomationControlType ControlType => AutomationControlType.Group;

    protected override IReadOnlyList<AutomationPeer> ChildrenCore()
    {
        var children = new List<AutomationPeer>();
        Collect(((Marquee)Owner).Read, children);
        return children;
    }
}
