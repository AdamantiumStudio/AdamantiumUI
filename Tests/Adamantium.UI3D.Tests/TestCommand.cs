using System;
using Adamantium.Core.Commands;

namespace Adamantium.UI3D.Tests;

/// <summary>A command that runs what it is given, always able to.</summary>
internal sealed class TestCommand(Action<object> run) : ICommand
{
    public bool CanExecute(object parameter = null) => true;

    public void Execute(object parameter = null) => run(parameter);

    public event EventHandler CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
