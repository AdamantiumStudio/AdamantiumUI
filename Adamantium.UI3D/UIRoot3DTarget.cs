using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>Which entities a root of a <see cref="UIRoot3DMapEntry"/> goes on.</summary>
public abstract class UIRoot3DTarget
{
    /// <summary>Whether it takes in <paramref name="entity"/> of the world <paramref name="entities"/> keeps.</summary>
    public abstract bool TakesIn(Entity entity, EntityManager entities);
}
