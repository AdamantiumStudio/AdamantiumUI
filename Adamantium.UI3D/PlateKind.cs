using System.Globalization;
using System.Reflection;
using Adamantium.ECS;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A plate written in markup - a class deriving from <see cref="UIRoot3D"/> - and the entities it goes on, read
/// from the markup once: by <see cref="Entity.Uid"/>; by name, an entity's or a group's, whose every entity it goes on;
/// or, naming neither, every entity with its component.</summary>
internal sealed class PlateKind
{
    public PlateKind(Type type, string target, UInt128 targetId, Type component)
    {
        Type = type;
        Target = target;
        TargetId = targetId;
        Component = component;
    }

    /// <summary>The kind of plate <paramref name="type"/> is, read from what its markup wrote on the class
    /// (<see cref="MarkupValueAttribute"/>) - no instance made. <paramref name="problem"/> says why it names its
    /// entities wrongly, or is null.</summary>
    public static PlateKind Of(Type type, out string problem)
    {
        problem = null;
        string target = null;
        var targetId = UInt128.Zero;
        Type component = null;
        var hasTarget = false;
        var hasTargetId = false;
        var hasComponent = false;
        // The class's own values first, then its bases': a plate deriving from another names what it says itself.
        for (var current = type; current != null && current != typeof(UIRoot3D); current = current.BaseType)
        {
            foreach (var written in current.GetCustomAttributes<MarkupValueAttribute>(false))
            {
                switch (written.Property)
                {
                    case nameof(UIRoot3D.Target) when !hasTarget:
                        hasTarget = true;
                        target = written.Value as string;
                        break;
                    case nameof(UIRoot3D.TargetId) when !hasTargetId:
                        hasTargetId = true;
                        if (!UInt128.TryParse(written.Value as string, NumberStyles.Integer, CultureInfo.InvariantCulture,
                                out targetId))
                        {
                            problem = $"its TargetId '{written.Value}' is no id";
                        }

                        break;
                    case nameof(UIRoot3D.Component) when !hasComponent:
                        hasComponent = true;
                        component = written.Value as Type;
                        break;
                }
            }
        }

        if (targetId != UInt128.Zero && !string.IsNullOrEmpty(target))
        {
            problem = "it names its entity both by Target and by TargetId";
        }

        return new PlateKind(type, target, targetId, component);
    }

    public Type Type { get; }

    public string Target { get; }

    public UInt128 TargetId { get; }

    public Type Component { get; }

    /// <summary>Whether it chooses its entities by a component: it names no entity by id or name.</summary>
    public bool ChoosesByComponent =>
        TargetId == UInt128.Zero && string.IsNullOrEmpty(Target) && Component != null;

    /// <summary>Whether it names any entity: an id, a name, or a component.</summary>
    public bool NamesAny => TargetId != UInt128.Zero || !string.IsNullOrEmpty(Target) || Component != null;

    /// <summary>Whether it goes on <paramref name="entity"/> of the world <paramref name="entities"/> keeps.</summary>
    public bool GoesOn(Entity entity, EntityManager entities)
    {
        if (TargetId != UInt128.Zero)
        {
            return entity.Uid == TargetId;
        }

        if (!string.IsNullOrEmpty(Target))
        {
            return entity.Name == Target || entities.IsInGroup(entity, Target);
        }

        return Component != null && entity.ContainsComponent(Component);
    }
}
