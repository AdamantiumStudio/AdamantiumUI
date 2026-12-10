using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>Every entity of the group named <see cref="Name"/>, as entities join and leave it.</summary>
public class EntityGroupTarget : UIRoot3DTarget
{
    /// <summary>The group's name.</summary>
    public string Name { get; set; }

    public override bool TakesIn(Entity entity, EntityManager entities) =>
        !string.IsNullOrEmpty(Name) && entities.IsInGroup(entity, Name);
}
