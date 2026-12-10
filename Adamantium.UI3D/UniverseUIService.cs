using System.Reflection;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>Runs the universe's instance of the UI by the universe's frames, once each however many outputs it has: begins
/// the instance's frame after the universe's update, before any output is drawn, and ends it once every output has been.
/// The roots the world's code (<see cref="IWorldCode"/>) maps to entities (<see cref="UIRoot3DMap"/>) it puts on them,
/// following their renames, groups and components, and takes back when the code is replaced; the maps' resources
/// (<see cref="UIRoot3DMap.Resources"/>) global to the scene's UI. Added as the universe is given its instance
/// (<see cref="UniverseUIBuilder"/>).</summary>
public sealed class UniverseUIService : EntityService
{
    private readonly IUniverseUI _ui;
    private readonly UIRoot3DPlacement _roots;
    // The maps whose resources the instance holds, each under the map itself.
    private readonly List<UIRoot3DMap> _resourcedMaps = [];
    // The world's code as last handed to the instance: replaced, the code gives a new list.
    private IReadOnlyList<Assembly> _handedCode = [];

    public UniverseUIService(EntityWorld world, IUniverseUI ui) : base(world)
    {
        _ui = ui;
        _roots = new UIRoot3DPlacement(world.EntityManager);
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
        _roots.FollowChanges();
    }

    public override void UnloadContent()
    {
        base.UnloadContent();
        // Leaving the world: the roots it put go with it, and the world no longer holds it through its events.
        _roots.Detach();
        ForgetMapResources();
    }

    public override void FrameEnded()
    {
        base.FrameEnded();
        _ui.EndFrame();
    }

    // The resources of the maps given, global to the scene's UI as a blueprint's are to the application; those of code
    // replaced let go of first.
    private void TakeMapResources()
    {
        ForgetMapResources();
        foreach (var map in _roots.Maps)
        {
            if (map.Resources != null)
            {
                _ui.ResourceManager.AddSource(map, map.Resources, ResourceScope.Global);
                _resourcedMaps.Add(map);
            }
        }
    }

    private void ForgetMapResources()
    {
        foreach (var map in _resourcedMaps)
        {
            _ui.ResourceManager.RemoveSources(map);
        }

        _resourcedMaps.Clear();
    }

    // The roots of the world's code, placed once it is given; before the scene's controls are laid out.
    private void HandOverCode()
    {
        if (!EntityWorld.Satellites.TryGet(out IWorldCode code) || ReferenceEquals(code.Assemblies, _handedCode))
        {
            return;
        }

        var given = code.Assemblies;
        _roots.Use(given);
        // Before any root is made: what a root asks of them as it is built finds them.
        TakeMapResources();
        _roots.PutOnAll();
        _handedCode = given;
    }
}
