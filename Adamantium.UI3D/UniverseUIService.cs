using System.Reflection;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI3D;

/// <summary>Runs the universe's instance of the UI by the universe's frames, once each however many outputs it has: begins
/// the instance's frame after the universe's update, before any output is drawn, and ends it once every output has been.
/// The roots the world's code (<see cref="IWorldCode"/>) and the libraries given (<see cref="UIRoot3DLibraries"/>) map to
/// entities (<see cref="UIRoot3DMap"/>) it puts on them,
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
    // How many libraries' maps were handed with it: libraries are only ever added.
    private int _handedLibraries;

    public UniverseUIService(EntityWorld world, IUniverseUI ui) : base(world)
    {
        _ui = ui;
        _roots = new UIRoot3DPlacement(world.EntityManager,
            world.Satellites.TryGet(out UIRoot3DKinds kinds) ? kinds : new UIRoot3DKinds());
    }

    // The maps read from the world's code and the libraries: for tests.
    internal IReadOnlyList<UIRoot3DMap> Maps => _roots.Maps;

    public override bool IsUpdateService => false;

    public override bool IsRenderingService => false;

    public override bool IsComputeService => true;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public override void Compute(AppTime appTime)
    {
        base.Compute(appTime);
        _ui.BeginFrame();
        // The roots are made as the instance's: one not shown yet answers on its loop already - an edit of its markup.
        _ui.UIContext.RunAsTheLoop(() =>
        {
            HandOverCode();
            _roots.FollowChanges();
        });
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

    // The roots of the world's code and of the libraries given, placed once given; before the scene's controls are laid
    // out.
    private void HandOverCode()
    {
        var code = EntityWorld.Satellites.TryGet(out IWorldCode worldCode) ? worldCode.Assemblies : [];
        var libraries = EntityWorld.Satellites.TryGet(out UIRoot3DLibraries given) ? given.Assemblies : [];
        if (ReferenceEquals(code, _handedCode) && libraries.Count == _handedLibraries)
        {
            return;
        }

        // The game's maps first: a root of its own type an entity has already is the one it keeps. An assembly both
        // gives - a library the game takes as its mod - is read once.
        _roots.Use([.. code.Concat(libraries).Distinct()]);
        // Before any root is made: what a root asks of them as it is built finds them.
        TakeMapResources();
        _roots.PutOnAll();
        _handedCode = code;
        _handedLibraries = libraries.Count;
    }
}
