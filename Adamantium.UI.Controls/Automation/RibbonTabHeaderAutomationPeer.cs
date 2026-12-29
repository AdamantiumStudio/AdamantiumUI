using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="RibbonTabHeader"/>: a tab of the ribbon, selected the way a click selects it - on a
/// minimized band that also drops the tab's groups down. Its id is its own, else its tab's.</summary>
public class RibbonTabHeaderAutomationPeer : ContentControlAutomationPeer, ISelectionItemProvider
{
    private readonly RibbonTabHeader _header;

    public RibbonTabHeaderAutomationPeer(RibbonTabHeader owner) : base(owner)
    {
        _header = owner;
    }

    public override AutomationControlType ControlType => AutomationControlType.TabItem;

    public override string AutomationId
    {
        get
        {
            if (base.AutomationId is { Length: > 0 } own)
            {
                return own;
            }

            return _header.DataContext is RibbonTab tab
                ? AutomationProperties.GetAutomationId(tab) ?? tab.Name ?? string.Empty
                : string.Empty;
        }
    }

    public bool IsSelected => _header.IsSelected;

    public AutomationPeer SelectionContainer => OwningRibbon()?.GetAutomationPeer();

    public void Select()
    {
        if (!IsSelected)
        {
            OwningRibbon()?.ClickTab(_header);
        }
    }

    protected override string NameCore() => base.NameCore() ?? TextOf(Owner);

    protected override IReadOnlyList<AutomationPeer> ChildrenCore() => [];

    private Ribbon OwningRibbon() => _header.GetVisualAncestors().OfType<Ribbon>().FirstOrDefault();
}
