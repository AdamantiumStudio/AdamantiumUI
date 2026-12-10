using System.Reflection;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;

namespace Adamantium.UI3D;

/// <summary>Runs the universe's instance of the UI by the universe's frames, once each however many outputs it has: begins
/// the instance's frame after the universe's update, before any output is drawn, and ends it once every output has been.
/// The plates the world's code (<see cref="IWorldCode"/>) writes in markup it puts on the entities they name
/// (<see cref="UIRoot3D.Target"/>), following their renames, groups and components, and takes back when the code is
/// replaced; each plate brings its own resources, linked in its markup. Added as the universe is given its instance
/// (<see cref="UniverseUIBuilder"/>).</summary>
public sealed class UniverseUIService : EntityService
{
    private readonly IUniverseUI _ui;
    private readonly PlatePlacement _plates;
    // The world's code as last handed to the instance: replaced, the code gives a new list.
    private IReadOnlyList<Assembly> _handedCode = [];

    public UniverseUIService(EntityWorld world, IUniverseUI ui) : base(world)
    {
        _ui = ui;
        _plates = new PlatePlacement(world.EntityManager);
    }

    public override bool IsUpdateService => false;

    public override bool IsRenderingService => false;

    public override bool IsComputeService => true;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public override void Compute(AppTime appTime)
    {
        base.Compute(appTime);
        _ui.BeginFrame();
        HandOverCode();
        _plates.FollowChanges();
    }

    public override void FrameEnded()
    {
        base.FrameEnded();
        _ui.EndFrame();
    }

    // The plates of the world's code, placed once it is given; before the scene's controls are laid out.
    private void HandOverCode()
    {
        if (!EntityWorld.Satellites.TryGet(out IWorldCode code) || ReferenceEquals(code.Assemblies, _handedCode))
        {
            return;
        }

        var given = code.Assemblies;
        _plates.Use(given);
        _handedCode = given;
    }
}
