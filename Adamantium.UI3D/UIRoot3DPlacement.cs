using System.Collections.Concurrent;
using System.Reflection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Serilog;

namespace Adamantium.UI3D;

/// <summary>Puts the roots the world's code maps to entities (its <see cref="UIRoot3DMap"/>) on those entities - by id, by
/// name, by group or by a component they have - as the entities come and as their names, groups and components change,
/// and takes them off when the code that mapped them is replaced. A root is made only for an entity it goes on. On the
/// universe's thread, where the world adds its entities.</summary>
internal sealed class UIRoot3DPlacement
{
    private readonly EntityManager _entities;
    private readonly List<UIRoot3DMapEntry> _entries = [];
    private readonly List<UIRoot3DMap> _maps = [];
    // The map each entry is of, for the words of its kind.
    private readonly Dictionary<UIRoot3DMapEntry, UIRoot3DMap> _mapOf = [];
    private readonly UIRoot3DKinds _kinds;
    // What gave each resource key - a linked dictionary's type, or a map's own entries - for telling of a key two give.
    private readonly Dictionary<string, KeySource> _keysGiven = [];
    // The roots put on each entity, to take off those of code that goes.
    private readonly Dictionary<Entity, List<UIRoot3D>> _placed = [];
    // The kind each plate was counted in as it was put on: its Kind set otherwise since, it comes out of that one.
    private readonly Dictionary<UIRoot3D, string> _countedIn = new(ReferenceEqualityComparer.Instance);
    // Places of plates taken off, removed once plates are put back unless one takes its place again: the world removes
    // only in its next update, so a place removed at once is still found, and a plate put back stands at nothing.
    private readonly HashSet<Entity> _left = [];
    private readonly Action<Entity> _putOn;
    private readonly Action<Entity> _forget;
    // Renamed, regrouped or given other components on whatever thread, an editor's say: their plates matched again on the
    // universe's.
    private readonly ConcurrentQueue<Entity> _changed = new();
    // The entities matched in this frame's following, each once.
    private readonly HashSet<Entity> _followed = [];
    // Heard only while a plate is chosen by a component: heard, every component change of the world makes its arguments.
    private bool _hearsComponents;

    public UIRoot3DPlacement(EntityManager entities, UIRoot3DKinds kinds = null)
    {
        _kinds = kinds ?? new UIRoot3DKinds();
        // A world before this one may have left without taking its roots off.
        _kinds.ForgetPresent();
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

    /// <summary>The maps of the world's code given last, each assembly's one.</summary>
    public IReadOnlyList<UIRoot3DMap> Maps => _maps;

    /// <summary>Puts no root any more: those it put taken off, the world's events let go of - its service leaves the
    /// world.</summary>
    public void Detach()
    {
        TakeOffAll();
        RemoveLeftPlaces();
        _entries.Clear();
        _maps.Clear();
        _mapOf.Clear();
        HearComponents(false);
        _entities.EntityAdded -= OnEntityAdded;
        _entities.EntityRemoved -= OnEntityRemoved;
        _entities.EntityRenamed -= OnEntityRenamed;
        _entities.GroupCreated -= OnGroupCreatedOrRemoved;
        _entities.GroupRemoved -= OnGroupCreatedOrRemoved;
        _entities.GroupChanged -= OnGroupChanged;
        _changed.Clear();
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

        RemoveLeftPlaces();
    }

    /// <summary>The maps of <paramref name="code"/> from now on: the roots of code gone taken off their entities, the new
    /// maps read (<see cref="Maps"/>); none put on yet (<see cref="PutOnAll"/>), so their resources can be given first.
    /// </summary>
    public void Use(IReadOnlyList<Assembly> code)
    {
        TakeOffAll();
        _entries.Clear();
        _maps.Clear();
        _mapOf.Clear();
        _keysGiven.Clear();
        foreach (var assembly in code)
        {
            ReadMap(assembly);
        }

        HearComponents(_entries.Exists(static entry => entry.ChoosesByComponent));
    }

    /// <summary>The maps' roots put on every entity they go on in the world; a plate put back stands at the place its
    /// code's plate left, and the places no plate took back are removed.</summary>
    public void PutOnAll()
    {
        if (_entries.Count > 0)
        {
            foreach (var scene in _entities.Scenes)
            {
                foreach (var root in scene.RootEntities)
                {
                    root.TraverseByLayer(_putOn);
                }
            }
        }

        RemoveLeftPlaces();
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

    // The assembly's one map, if it writes one: cheap to make - entries and targets, no root - so made as the code comes.
    private void ReadMap(Assembly assembly)
    {
        UIRoot3DMap map;
        try
        {
            var type = MarkupSingletonAttribute.Of(assembly, typeof(UIRoot3DMap));
            if (type == null)
            {
                return;
            }

            map = (UIRoot3DMap)Activator.CreateInstance(type);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "The map of roots of {Assembly} could not be read", assembly.GetName().Name);
            return;
        }

        _maps.Add(map);
        TellOfKeysGivenTwice(map, assembly.GetName().Name);
        foreach (var entry in map.Entries)
        {
            if (entry.Root == null || entry.Root.IsAbstract || !typeof(UIRoot3D).IsAssignableFrom(entry.Root)
                || entry.Root.GetConstructor(Type.EmptyTypes) == null)
            {
                Log.Logger.Error("A map entry of {Assembly} names no root that can be made: {Root}",
                    assembly.GetName().Name, entry.Root?.FullName);
                continue;
            }

            foreach (var target in entry.Targets)
            {
                if (target is EntityTarget { Id: var id, Name: var name } && id != UInt128.Zero && !string.IsNullOrEmpty(name))
                {
                    Log.Logger.Error("A map entry of {Assembly} names an entity both by name ({Name}) and by id ({Id}): the id is taken",
                        assembly.GetName().Name, name, id);
                }
            }

            _entries.Add(entry);
            _mapOf[entry] = map;
        }
    }

    // A key two maps give: the scene's resources hold one of them - a clash of names, told in the log.
    private void TellOfKeysGivenTwice(UIRoot3DMap map, string assemblyName)
    {
        if (map.Resources is not { } resources)
        {
            return;
        }

        foreach (var key in resources.Keys)
        {
            TellIfGivenTwice(key, new KeySource(null, assemblyName));
        }

        foreach (var link in resources.Includes)
        {
            if (link.Source == null)
            {
                continue;
            }

            // One dictionary two maps link is held once: its keys are given once.
            foreach (var declared in link.Source.GetCustomAttributes<ResourceKeyAttribute>())
            {
                TellIfGivenTwice(declared.Key, new KeySource(link.Source, assemblyName));
            }
        }
    }

    private void TellIfGivenTwice(string key, KeySource source)
    {
        if (_keysGiven.TryGetValue(key, out var first))
        {
            if (first.Dictionary == null || first.Dictionary != source.Dictionary)
            {
                Log.Logger.Warning("The resource {Key} is given by the maps of {First} and {Second}: the scene finds one of them",
                    key, first.Assembly, source.Assembly);
            }

            return;
        }

        _keysGiven[key] = source;
    }

    private void OnEntityAdded(object sender, EntityEventArgs added)
    {
        if (_entries.Count > 0)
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
            TakeOff(entity, plate);
        }
    }

    // The roots put on the entity whose entries no longer take it in, taken off.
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
                LeavePlaceOf(plate);
                TakeOff(entity, plate);
                plates.RemoveAt(index);
            }
        }

        if (plates.Count == 0)
        {
            _placed.Remove(entity);
        }
    }

    private bool GoesOn(Type rootType, Entity entity)
    {
        foreach (var entry in _entries)
        {
            if (entry.Root == rootType && entry.GoesOn(entity, _entities))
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
        foreach (var entry in _entries)
        {
            // Renamed to a name it had a root for already, or taken in by two entries of one root, it keeps the one.
            if (!entry.GoesOn(entity, _entities) || HasPlaced(entity, entry.Root))
            {
                continue;
            }

            // The game's code throwing is logged: the world goes on adding its entities.
            UIRoot3D plate;
            try
            {
                plate = (UIRoot3D)Activator.CreateInstance(entry.Root);
                if (entry.Kind != null)
                {
                    plate.Kind = entry.Kind;
                }

                entity.AddComponent(plate);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The root {Root} could not be put on {Entity}", entry.Root.FullName,
                    entity.Name);
                continue;
            }

            // One the entity refused - a root of that type on it already, the game's own - is not this placement's.
            if (!ReferenceEquals(plate.Owner, entity))
            {
                continue;
            }

            if (!_placed.TryGetValue(entity, out var plates))
            {
                plates = [];
                _placed.Add(entity, plates);
            }

            plates.Add(plate);
            plate.Anchor = PlaceOf(entity, plate);
            if (plate.Kind is { } kind)
            {
                _countedIn[plate] = kind;
                _kinds.Count(kind, _mapOf[entry].Phrases, 1);
            }
        }
    }

    // The plate's place under its entity: the one its model's edits keep or its code's plate left, or one made where the
    // plate's markup puts it. The place carries that now, so the plate's own Offset and Rotation are cleared.
    private Entity PlaceOf(Entity entity, UIRoot3D plate)
    {
        var key = plate.GetType().FullName;
        var place = ControlsPlace.Find(entity, key);
        // A place already given up is still under its entity, and leaves it with the next frame.
        if (place != null && !_entities.IsBeingRemoved(place))
        {
            _left.Remove(place);
        }
        else
        {
            place = ControlsPlace.MakeUnder(entity, key);
            var toOwn = Matrix4x4<double>.Invert(entity.Transform.GetWorldMatrix());
            place.Transform.Position = new WorldPosition(Vector3<double>.TransformNormal(plate.Offset.As<double>(), toOwn));
            var degrees = plate.Rotation;
            place.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(double.DegreesToRadians(degrees.Y),
                double.DegreesToRadians(degrees.X), double.DegreesToRadians(degrees.Z));
        }

        plate.Offset = Vector3F.Zero;
        plate.Rotation = Vector3F.Zero;
        return place;
    }

    // A plate this placement put taken off its entity, and out of its kind's count.
    private void TakeOff(Entity entity, UIRoot3D plate)
    {
        entity.RemoveComponent(plate);
        if (_countedIn.Remove(plate, out var kind))
        {
            _kinds.Count(kind, null, -1);
        }
    }

    // The code that put the plate gone, a place made only where that code put it goes with it; one its model keeps stays.
    private void LeavePlaceOf(UIRoot3D plate)
    {
        if (plate.Anchor.GetComponent<ControlsPlace>() is { IsKept: false })
        {
            _left.Add(plate.Anchor);
        }
    }

    // The places left that no plate put back took again, removed.
    private void RemoveLeftPlaces()
    {
        foreach (var place in _left)
        {
            _entities.RemoveEntity(place);
        }

        _left.Clear();
    }

    private void TakeOffAll()
    {
        foreach (var placed in _placed)
        {
            foreach (var plate in placed.Value)
            {
                LeavePlaceOf(plate);
                TakeOff(placed.Key, plate);
            }
        }

        _placed.Clear();
    }
}
