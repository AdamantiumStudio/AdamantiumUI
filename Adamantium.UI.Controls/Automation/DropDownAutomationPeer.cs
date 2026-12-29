using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of a <see cref="DropDown"/>: a combo box whose items - in its list, open or not - are its children,
/// and whose value is what it shows picked.</summary>
public class DropDownAutomationPeer : ItemsControlAutomationPeer, ISelectionProvider, IExpandCollapseProvider, IValueProvider
{
    public DropDownAutomationPeer(DropDown owner) : base(owner)
    {
    }

    public override AutomationControlType ControlType => AutomationControlType.ComboBox;

    public bool CanSelectMultiple => false;

    public bool IsSelectionRequired => false;

    public ExpandCollapseState ExpandCollapseState =>
        ((DropDown)Owner).IsDropDownOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    /// <summary>What it shows picked: the text in its box, else the picked item's name; empty with nothing picked. An
    /// editable one's is the text typed into it.</summary>
    public string Value => Owner is DropDown { IsEditable: true } editable
        ? editable.TypedText ?? string.Empty
        : ((DropDown)Owner).SelectedItem == null
            ? string.Empty
            : TextOf(Owner) ?? GetSelection().FirstOrDefault()?.Name ?? string.Empty;

    public bool IsReadOnly => !((DropDown)Owner).IsEditable;

    public IReadOnlyList<AutomationPeer> GetSelection() =>
        [.. GetChildren().Where(child => child.GetPattern(PatternId.SelectionItem) is ISelectionItemProvider { IsSelected: true })];

    public void Expand() => Owner.SetCurrentValue(DropDown.IsDropDownOpenProperty, true);

    public void Collapse() => Owner.SetCurrentValue(DropDown.IsDropDownOpenProperty, false);

    /// <summary>An editable one takes it as typed and Enter pressed.</summary>
    public void SetValue(string value)
    {
        if (Owner is not DropDown { IsEditable: true } editable)
        {
            throw new InvalidOperationException($"'{AutomationId}' takes no typed value: select one of its items.");
        }

        editable.TakeText(value);
    }

    /// <summary>One that is typed into has the keyboard while its box does, which has no place of its own in the tree.
    /// </summary>
    public override bool HasKeyboardFocus =>
        base.HasKeyboardFocus || ((DropDown)Owner).TextPart is { IsKeyboardFocused: true };

    /// <summary>The text of one that is typed into is its box's.</summary>
    public override object GetPattern(PatternId pattern) => pattern == PatternId.Text
        ? ((DropDown)Owner).TextPart?.GetAutomationPeer()?.GetPattern(pattern)
        : base.GetPattern(pattern);

    /// <summary>Its placeholder, when it is text and nothing else names it.</summary>
    protected override string NameCore() => ((DropDown)Owner).Placeholder as string;

    /// <summary>An item of its closed list is called what its item template's first text would show of it - an enum's
    /// value in the application's words - else as an items control calls it.</summary>
    protected internal override string NameOfItem(object item) =>
        ((DropDown)Owner).ReadTemplateText(item) is { Length: > 0 } text ? text : base.NameOfItem(item);
}
