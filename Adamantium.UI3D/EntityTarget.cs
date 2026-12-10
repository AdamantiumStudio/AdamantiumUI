using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>The entity of <see cref="Id"/> (<see cref="Entity.Uid"/>), or every entity named <see cref="Name"/> when no id is
/// given.</summary>
public class EntityTarget : UIRoot3DTarget
{
    /// <summary>The name of the entities; followed as they are renamed.</summary>
    public string Name { get; set; }

    /// <summary>The <see cref="Entity.Uid"/> of the one entity; zero for none.</summary>
    public UInt128 Id { get; set; }

    public override bool TakesIn(Entity entity, EntityManager entities) =>
        Id != UInt128.Zero ? entity.Uid == Id : !string.IsNullOrEmpty(Name) && entity.Name == Name;
}
