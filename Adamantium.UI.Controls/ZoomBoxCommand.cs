using System;
using Adamantium.Core.Commands;

namespace Adamantium.UI.Controls;

/// <summary>One of a <see cref="ZoomBox"/>'s actions - zooming in or out a step - as a command a button binds to; it
/// reports whether it can be done now, so a bound button disables itself at the zoom's limit.</summary>
public sealed class ZoomBoxCommand : ICommand
{
    private readonly Action _does;
    private readonly Func<bool> _can;

    internal ZoomBoxCommand(Action does, Func<bool> can)
    {
        _does = does;
        _can = can;
    }

    public event EventHandler CanExecuteChanged;

    public bool CanExecute(object parameter = null) => _can();

    public void Execute(object parameter = null)
    {
        if (CanExecute(parameter))
        {
            _does();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
