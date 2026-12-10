using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>A plate written in markup - a class deriving from <see cref="UIRoot3D"/> - and the entities it goes on, read
/// from the markup once: by name, or by <see cref="Entity.Uid"/>.</summary>
internal sealed class PlateKind
{
    public PlateKind(Type type, string target, UInt128 targetId)
    {
        Type = type;
        Target = target;
        TargetId = targetId;
    }

    public Type Type { get; }

    public string Target { get; }

    public UInt128 TargetId { get; }

    /// <summary>Whether it goes on <paramref name="entity"/>.</summary>
    public bool GoesOn(Entity entity) =>
        TargetId != UInt128.Zero ? entity.Uid == TargetId : !string.IsNullOrEmpty(Target) && entity.Name == Target;
}
