using System;
using System.Collections.Generic;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="DualSelector"/>: a button that expands into its two lists, which are its children
/// while open.</summary>
public class DualSelectorAutomationPeer : UIComponentAutomationPeer, IExpandCollapseProvider
{
    private readonly DualSelector _selector;

    public DualSelectorAutomationPeer(DualSelector owner) : base(owner)
    {
        _selector = owner;
    }

    public override AutomationControlType ControlType => AutomationControlType.Button;

    public ExpandCollapseState ExpandCollapseState =>
        _selector.IsDropDownOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    public void Expand()
    {
        if (!_selector.IsEnabled)
            throw new InvalidOperationException($"'{AutomationId}' is disabled.");

        _selector.SetCurrentValue(DualSelector.IsDropDownOpenProperty, true);
    }

    public void Collapse() => _selector.SetCurrentValue(DualSelector.IsDropDownOpenProperty, false);

    /// <summary>What the button shows: its content when it is text, else the text it draws.</summary>
    protected override string NameCore() => _selector.Content as string ?? TextOf(_selector);

    /// <summary>The headers, rows choosing nothing and lists, while open; a closed button has none to act on.</summary>
    protected override IReadOnlyList<AutomationPeer> ChildrenCore()
    {
        var children = new List<AutomationPeer>();
        if (_selector.OpenContent is UIComponent shown)
        {
            Collect(shown, children);
        }

        return children;
    }
}
