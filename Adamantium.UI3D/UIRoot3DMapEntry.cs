using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A root of <see cref="Root"/>'s type and the entities it goes on: one on each entity any of its
/// <see cref="Targets"/> takes in.</summary>
public class UIRoot3DMapEntry
{
    /// <summary>The type of the root put on the entities: a class deriving from <see cref="UIRoot3D"/>, its markup's
    /// say.</summary>
    [TypeOf(typeof(UIRoot3D))]
    public Type Root { get; set; }

    /// <summary>The kind of the roots it puts (<see cref="UIRoot3D.Kind"/>), shown or hidden together
    /// (<see cref="UIRoot3DKinds"/>); its words are the map's <see cref="UIRoot3DMap.Phrases"/>. None, the root keeps
    /// its own.</summary>
    public string Kind { get; set; }

    /// <summary>The entities it goes on: those any target takes in.</summary>
    [Content]
    public List<UIRoot3DTarget> Targets { get; } = [];

    /// <summary>Whether it goes on <paramref name="entity"/> of the world <paramref name="entities"/> keeps.</summary>
    public bool GoesOn(Entity entity, EntityManager entities)
    {
        // A plate's place stands for its plate, not for an entity of the game.
        if (entity.ContainsComponent<ControlsPlace>())
        {
            return false;
        }

        foreach (var target in Targets)
        {
            if (target.TakesIn(entity, entities))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether any of its targets takes in entities by a component.</summary>
    public bool ChoosesByComponent
    {
        get
        {
            foreach (var target in Targets)
            {
                if (target is ComponentTarget)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
