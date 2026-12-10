using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>Every entity with a component of <see cref="Type"/>, as it is given one and until it is taken off.</summary>
public class ComponentTarget : UIRoot3DTarget
{
    /// <summary>The component's type.</summary>
    public Type Type { get; set; }

    public override bool TakesIn(Entity entity, EntityManager entities) =>
        Type != null && entity.ContainsComponent(Type);
}
