namespace Adamantium.UI.Controls.Buttons;

/// <summary>What picking a row of a <see cref="SplitButton"/>'s list does.</summary>
public enum SplitButtonSelectionMode
{
    /// <summary>The row acts: the list closes, and its command and the button's item command run.</summary>
    None,

    /// <summary>The row is ticked or unticked, the list staying open; pressing the body applies what is ticked as
    /// <see cref="SplitButton.SelectedItems"/>.</summary>
    Multiple,
}
