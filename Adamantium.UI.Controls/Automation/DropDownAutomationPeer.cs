using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Data;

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

    /// <summary>Its placeholder, when it is text and nothing else names it.</summary>
    protected override string NameCore() => ((DropDown)Owner).Placeholder as string;

    /// <summary>An item of its closed list is called what its item template's first text would show of it - an enum's
    /// value in the application's words - else as an items control calls it.</summary>
    protected internal override string NameOfItem(object item)
    {
        if (item == null || ((DropDown)Owner).ItemTemplate?.Build(Owner)?.RootComponent is not IUIComponent shown ||
            FirstTextBlock(shown) is not { } block ||
            BindingEngine.GetBindingExpression(block, TextBlock.TextProperty)?.BindingBase is not { } binding)
        {
            return base.NameOfItem(item);
        }

        return TextOfBinding(item, binding) is { Length: > 0 } text ? text : base.NameOfItem(item);
    }

    private static TextBlock FirstTextBlock(IUIComponent element)
    {
        if (element is TextBlock block)
        {
            return block;
        }

        foreach (var child in element.VisualChildren)
        {
            if (FirstTextBlock(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
