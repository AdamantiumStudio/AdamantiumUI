using System;
using Adamantium.Core.Commands;
using Adamantium.ECS;

namespace Adamantium.UI.Sandbox.SceneUI;

/// <summary>A light hung under a model comes off it where it stands, a root of its scene again.</summary>
public class DetachLight : ICommand
{
    public event EventHandler CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object parameter = null) => true;

    public void Execute(object parameter = null)
    {
        if (parameter is not Entity { Owner: { }, Scene: { World: { } world } scene } light
            || !light.Transform.StayInWorldUnder(null))
        {
            return;
        }

        world.EntityManager.RemoveOwner(light);
        world.EntityManager.AddEntity(light, scene);
    }

    public void RaiseCanExecuteChanged()
    {
    }
}
