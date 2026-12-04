using System;
using System.Collections.Generic;
using Adamantium.Core.Commands;

namespace Adamantium.UITests;

/// <summary>A tree's edit request, recorded: each item it was run with, from whichever thread the timer runs on.</summary>
internal sealed class RecordedEditCommand : ICommand
{
    public readonly List<object> Edited = [];
    public bool Allowed = true;

    public event EventHandler CanExecuteChanged { add { } remove { } }

    public int Count
    {
        get
        {
            lock (Edited)
            {
                return Edited.Count;
            }
        }
    }

    public bool CanExecute(object parameter = null) => Allowed;

    public void RaiseCanExecuteChanged()
    {
    }

    public void Execute(object parameter = null)
    {
        lock (Edited)
        {
            Edited.Add(parameter);
        }
    }
}
