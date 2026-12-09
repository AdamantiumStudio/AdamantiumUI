using Adamantium.Core;
using Adamantium.ECS;

namespace Adamantium.UI3D;

/// <summary>Runs the universe's instance of the UI by the universe's frames, once each however many outputs it has: begins
/// the instance's frame after the universe's update, before any output is drawn, and ends it once every output has been.
/// Added as the universe is given its instance (<see cref="UniverseUIBuilder"/>).</summary>
public sealed class UniverseUIService : EntityService
{
    private readonly IUniverseUI _ui;

    public UniverseUIService(EntityWorld world, IUniverseUI ui) : base(world)
    {
        _ui = ui;
    }

    public override bool IsUpdateService => false;

    public override bool IsRenderingService => false;

    public override bool IsComputeService => true;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public override void Compute(AppTime appTime)
    {
        base.Compute(appTime);
        _ui.BeginFrame();
    }

    public override void FrameEnded()
    {
        base.FrameEnded();
        _ui.EndFrame();
    }
}
