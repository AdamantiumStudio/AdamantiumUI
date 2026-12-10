using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.UI.Sandbox.SceneUI;
using Adamantium.UI3D;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The sandbox is its own game: its map of scene roots (SceneUI/SceneRoots) puts them on the entities of its
/// scene - one over every light, one over every model of its group - once the universe's UI is handed the sandbox's
/// code, as the demo universe hands it.</summary>
[TestFixture]
public class ScenePlatesTests
{
    private EntityWorld _world;
    private UniverseUIService _service;

    [SetUp]
    public void MakeWorld()
    {
        var satellites = new Satellites();
        var code = new WorldCode();
        code.Replace([], [typeof(DemoUniverse).Assembly]);
        satellites.Add<IWorldCode>(code);
        _world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        _service = new UniverseUIService(_world, new UniverseUI());
    }

    [Test]
    public void EveryLight_AndEveryModelOfTheGroup_TakeTheirPlate_AndNothingElseDoes()
    {
        var point = Add(Light("Point light"));
        var spot = Add(Light("Spot light"));
        var model = new Entity(null, "F-15C Eagle");
        _world.EntityManager.AddToGroup(model, DemoUniverse.ModelsGroup);
        Add(model);
        var crate = Add(new Entity(null, "Crate"));

        _service.Compute(default);

        Assert.Multiple(() =>
        {
            Assert.That(point.GetComponent<LightPlate>(), Is.Not.Null);
            Assert.That(spot.GetComponent<LightPlate>(), Is.Not.Null);
            Assert.That(model.GetComponent<ModelPlate>(), Is.Not.Null);
            Assert.That(crate.GetComponent<UIRoot3D>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityGivenALightAsTheEditorGivesIt_TakesTheLightsPlate()
    {
        var lamp = Add(new Entity(null, "Lamp"));
        _service.Compute(default);

        lamp.AddComponent(new Light());
        _service.Compute(default);

        Assert.That(lamp.GetComponent<LightPlate>(), Is.Not.Null);
    }

    private static Entity Light(string name)
    {
        var entity = new Entity(null, name);
        entity.AddComponent(new Light());
        return entity;
    }

    private Entity Add(Entity entity)
    {
        _world.EntityManager.AddEntity(entity);
        _world.ForceUpdate();
        return entity;
    }
}
