using System.Collections.Concurrent;
using System.Reflection;
using Adamantium.Core.Reflection;
using Adamantium.ECS;
using Serilog;

namespace Adamantium.UI3D;

/// <summary>Puts the plates the world's code writes in markup on the entities they name - by id, by name, theirs or their
/// group's, or by a component they have - as the entities come and as their names, groups and components change, and
/// takes them off when the code that wrote them is replaced. On the universe's thread, where the world adds its entities.
/// </summary>
internal sealed class PlatePlacement
{
    private readonly EntityManager _entities;
    private readonly List<PlateKind> _kinds = [];
    // The plates put on each entity, to take off those of code that goes.
    private readonly Dictionary<Entity, List<UIRoot3D>> _placed = [];
    private readonly Action<Entity> _putOn;
    private readonly Action<Entity> _forget;
    // Renamed, regrouped or given other components on whatever thread, an editor's say: their plates matched again on the
    // universe's.
    private readonly ConcurrentQueue<Entity> _changed = new();
    // The entities matched in this frame's following, each once.
    private readonly HashSet<Entity> _followed = [];
    // Heard only while a plate is chosen by a component: heard, every component change of the world makes its arguments.
    private bool _hearsComponents;

    public PlatePlacement(EntityManager entities)
    {
        _putOn = PutOn;
        _forget = Forget;
        _entities = entities;
        _entities.EntityAdded += OnEntityAdded;
        _entities.EntityRemoved += OnEntityRemoved;
        _entities.EntityRenamed += OnEntityRenamed;
        _entities.GroupCreated += OnGroupCreatedOrRemoved;
        _entities.GroupRemoved += OnGroupCreatedOrRemoved;
        _entities.GroupChanged += OnGroupChanged;
    }

    /// <summary>The entities renamed, regrouped or given other components since last asked given the plates they call for
    /// now, and rid of those they no longer do. On the universe's thread, once a frame.</summary>
    public void FollowChanges()
    {
        _followed.Clear();
        while (_changed.TryDequeue(out var entity))
        {
            // Matched once however many changes it had; left the world since, its plates went with it.
            if (!_followed.Add(entity) || entity.Scene == null)
            {
                continue;
            }

            TakeOffStale(entity);
            PutOn(entity);
        }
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

        HearComponents(_kinds.Exists(static kind => kind.ChoosesByComponent));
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

    /// <summary>Whether it hears the world's component changes: only while a plate is chosen by a component.</summary>
    internal bool HearsComponents => _hearsComponents;

    private void HearComponents(bool hears)
    {
        if (hears == _hearsComponents)
        {
            return;
        }

        _hearsComponents = hears;
        if (hears)
        {
            _entities.ComponentsChanged += OnComponentsChanged;
        }
        else
        {
            _entities.ComponentsChanged -= OnComponentsChanged;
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

            // Read from the class: a plate is made only for an entity it goes on. A type a mod's missing dependency names
            // fails here, logged; the others are read.
            PlateKind kind;
            string problem;
            try
            {
                kind = PlateKind.Of(type, out problem);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The plate {Plate} of the world's code could not be read", type.FullName);
                continue;
            }

            if (problem != null)
            {
                Log.Logger.Error("The plate {Plate} is not placed: {Problem}", type.FullName, problem);
                continue;
            }

            if (kind.NamesAny)
            {
                _kinds.Add(kind);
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

    private void OnEntityRenamed(object sender, EntityEventArgs renamed)
    {
        _changed.Enqueue(renamed.Entity);
    }

    // A plate coming or going changes nothing a plate is chosen by.
    private void OnComponentsChanged(object sender, EntityComponentEventArgs change)
    {
        if (change.NewComponent is not UIRoot3D && change.OldComponent is not UIRoot3D)
        {
            _changed.Enqueue(change.ComponentOwner);
        }
    }

    private void OnGroupCreatedOrRemoved(object sender, EntityGroupEventArgs group)
    {
        foreach (var entity in group.Group)
        {
            _changed.Enqueue(entity);
        }
    }

    private void OnGroupChanged(object sender, GroupChangedEventArgs change)
    {
        Enqueue(change.Entities);
        Enqueue(change.PreviousEntities);
    }

    private void Enqueue(Entity[] entities)
    {
        if (entities == null)
        {
            return;
        }

        foreach (var entity in entities)
        {
            _changed.Enqueue(entity);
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

    // The plates put on the entity whose kind no longer goes on it, taken off.
    private void TakeOffStale(Entity entity)
    {
        if (!_placed.TryGetValue(entity, out var plates))
        {
            return;
        }

        for (var index = plates.Count - 1; index >= 0; index--)
        {
            var plate = plates[index];
            if (!GoesOn(plate.GetType(), entity))
            {
                entity.RemoveComponent(plate);
                plates.RemoveAt(index);
            }
        }

        if (plates.Count == 0)
        {
            _placed.Remove(entity);
        }
    }

    private bool GoesOn(Type plateType, Entity entity)
    {
        foreach (var kind in _kinds)
        {
            if (kind.Type == plateType && kind.GoesOn(entity, _entities))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasPlaced(Entity entity, Type plateType)
    {
        if (!_placed.TryGetValue(entity, out var plates))
        {
            return false;
        }

        foreach (var plate in plates)
        {
            if (plate.GetType() == plateType)
            {
                return true;
            }
        }

        return false;
    }

    private void PutOn(Entity entity)
    {
        foreach (var kind in _kinds)
        {
            // Renamed to a name it had plates for already, it keeps them.
            if (!kind.GoesOn(entity, _entities) || HasPlaced(entity, kind.Type))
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
