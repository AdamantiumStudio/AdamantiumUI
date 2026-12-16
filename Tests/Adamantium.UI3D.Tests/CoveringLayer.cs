using Adamantium.ECS;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.UI3D.Tests;

/// <summary>A service of the world drawing on top of the controls: it covers one rectangle of every output's pixels, as
/// an orientation cube covers its corner.</summary>
internal sealed class CoveringLayer : EntityService, ITopLayer
{
    private readonly Rectangle<float> _covered;

    public CoveringLayer(EntityWorld world, Rectangle<float> covered) : base(world)
    {
        _covered = covered;
    }

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    /// <summary>Whether it is shown: an orientation cube comes and goes with the camera it turns.</summary>
    public bool IsShown { get; set; } = true;

    /// <summary>The keys that, held with the pointer, uncover the controls: as an editor's plates are pressed with Alt.
    /// </summary>
    public ModifierKeys GivesWayTo { get; set; }

    public bool Covers(UniverseOutput output, Vector2F pixel, ModifierKeys held) =>
        IsShown && (GivesWayTo == ModifierKeys.None || (held & GivesWayTo) != GivesWayTo) && pixel.X >= _covered.X && pixel.X <= _covered.Right && pixel.Y >= _covered.Y && pixel.Y <= _covered.Bottom;
}
