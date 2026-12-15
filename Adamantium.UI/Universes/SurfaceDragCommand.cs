using System;
using Adamantium.Core.Commands;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Universes
{
    // What the surface does as the drag's target - over, left or dropped on - passed on to the scene shown on it.
    internal sealed class SurfaceDragCommand(Action<DragDropEventArgs> passOn) : ICommand
    {
        public event EventHandler CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object parameter = null) => parameter is DragDropEventArgs;

        public void Execute(object parameter = null) => passOn((DragDropEventArgs)parameter);

        public void RaiseCanExecuteChanged()
        {
        }
    }
}
