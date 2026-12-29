using System;
using System.Linq;
using Adamantium.Core.Commands;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Sandbox.SceneUI;

/// <summary>A light dropped on a model's plate hangs under that model where it stands, and goes with it from then on.
/// </summary>
public class AttachLightOnDrop : ICommand
{
    public event EventHandler CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object parameter = null) => true;

    public void Execute(object parameter = null)
    {
        // What the pointer was over: the drop's Source is moved along as its events route.
        if (parameter is not DragDropEventArgs { OriginalSource: IUIComponent target } drop
            || drop.Data.Get<Entity>() is not { } light || light.GetComponent<Light>() == null)
        {
            return;
        }

        var plates = target.GetSelfAndVisualAncestors().OfType<IEntityOwner>();
        if (!plates.Any() || plates.First().Owner is not { World: { } world } model || model == light || light.Owner == model)
        {
            return;
        }

        if (light.Transform.StayInWorldUnder(model))
        {
            world.EntityManager.SetOwner(light, model);
        }
    }

    public void RaiseCanExecuteChanged()
    {
    }
}
