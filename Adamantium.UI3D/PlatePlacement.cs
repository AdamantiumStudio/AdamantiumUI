using System.Reflection;
using Adamantium.Core.Reflection;
using Adamantium.ECS;
using Serilog;

namespace Adamantium.UI3D;

/// <summary>Puts the plates the world's code writes in markup on the entities they name, as the entities come, and takes
/// them off when the code that wrote them is replaced. On the universe's thread, where the world adds its entities.
/// </summary>
internal sealed class PlatePlacement
{
    private readonly EntityManager _entities;
    private readonly List<PlateKind> _kinds = [];
    // The plates put on each entity, to take off those of code that goes.
    private readonly Dictionary<Entity, List<UIRoot3D>> _placed = [];
    private readonly Action<Entity> _putOn;
    private readonly Action<Entity> _forget;

    public PlatePlacement(EntityManager entities)
    {
        _putOn = PutOn;
        _forget = Forget;
        _entities = entities;
        _entities.EntityAdded += OnEntityAdded;
        _entities.EntityRemoved += OnEntityRemoved;
    }

    /// <summary>The plates of <paramref name="code"/> from now on: those of code gone taken off their entities, the new
    /// put on every entity they name in the world.</summary>
    public void Use(IReadOnlyList<Assembly> code)
    {
        TakeOffAll();
        _kinds.Clear();
        foreach (var assembly in code)
        {
            ReadKinds(assembly);
        }

        if (_kinds.Count == 0)
        {
            return;
        }

        foreach (var scene in _entities.Scenes)
        {
            foreach (var root in scene.RootEntities)
            {
                root.TraverseByLayer(_putOn);
            }
        }
    }

    private void ReadKinds(Assembly assembly)
    {
        foreach (var type in LoadableTypes.Of(assembly))
        {
            if (type.IsAbstract || type.ContainsGenericParameters || !typeof(UIRoot3D).IsAssignableFrom(type)
                || type.GetConstructor(Type.EmptyTypes) == null)
            {
                continue;
            }

            try
            {
                var written = (UIRoot3D)Activator.CreateInstance(type)!;
                if (written.TargetId != UInt128.Zero && !string.IsNullOrEmpty(written.Target))
                {
                    Log.Logger.Error("The plate {Plate} names its entity both by Target and by TargetId", type.FullName);
                    continue;
                }

                if (written.TargetId != UInt128.Zero || !string.IsNullOrEmpty(written.Target))
                {
                    _kinds.Add(new PlateKind(type, written.Target, written.TargetId));
                }
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The plate {Plate} of the world's code could not be made", type.FullName);
            }
        }
    }

    private void OnEntityAdded(object sender, EntityEventArgs added)
    {
        if (_kinds.Count > 0)
        {
            added.Entity.TraverseByLayer(_putOn);
        }
    }

    private void OnEntityRemoved(object sender, EntityEventArgs removed)
    {
        if (_placed.Count > 0)
        {
            removed.Entity.TraverseByLayer(_forget);
        }
    }

    // An entity leaving the world takes its plates off: come back, it is given them anew.
    private void Forget(Entity entity)
    {
        if (!_placed.Remove(entity, out var plates))
        {
            return;
        }

        foreach (var plate in plates)
        {
            entity.RemoveComponent(plate);
        }
    }

    private void PutOn(Entity entity)
    {
        foreach (var kind in _kinds)
        {
            if (!kind.GoesOn(entity))
            {
                continue;
            }

            // The game's code throwing is logged: the world goes on adding its entities.
            UIRoot3D plate;
            try
            {
                plate = (UIRoot3D)Activator.CreateInstance(kind.Type)!;
                entity.AddComponent(plate);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The plate {Plate} could not be put on {Entity}", kind.Type.FullName,
                    entity.Name);
                continue;
            }

            if (!_placed.TryGetValue(entity, out var plates))
            {
                plates = [];
                _placed.Add(entity, plates);
            }

            plates.Add(plate);
        }
    }

    private void TakeOffAll()
    {
        foreach (var placed in _placed)
        {
            foreach (var plate in placed.Value)
            {
                placed.Key.RemoveComponent(plate);
            }
        }

        _placed.Clear();
    }
}
