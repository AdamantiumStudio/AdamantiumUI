using System;
using Adamantium.Core.Commands;

namespace Adamantium.UI.Controls.Buttons;

/// <summary>The reset of a <see cref="SplitButton"/>'s list that selects: every row unticked, and applied. It can run
/// only where the rows select and the body can be pressed, as it applies as the body does.</summary>
internal sealed class ClearSplitButtonSelection(SplitButton button) : ICommand
{
    public event EventHandler CanExecuteChanged;

    public bool CanExecute(object parameter = null) => button.CanClearSelection;

    public void Execute(object parameter = null) => button.ClearSelection();

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
