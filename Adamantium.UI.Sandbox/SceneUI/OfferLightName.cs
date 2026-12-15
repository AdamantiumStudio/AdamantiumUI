using System;
using Adamantium.Core.Commands;
using Adamantium.ECS;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Sandbox.SceneUI;

/// <summary>A light lifted off its plate carries its name as text too, read here on the scene's thread: a list of the
/// window takes the name without touching the entity.</summary>
public class OfferLightName : ICommand
{
    public event EventHandler CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object parameter = null) => true;

    public void Execute(object parameter = null)
    {
        if (parameter is DragDropEventArgs drop && drop.Data.Get<Entity>() is { } light)
        {
            drop.Data.Set(light.Name);
        }
    }

    public void RaiseCanExecuteChanged()
    {
    }
}
