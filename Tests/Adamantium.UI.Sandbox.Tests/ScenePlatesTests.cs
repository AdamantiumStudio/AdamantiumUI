using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;
using Adamantium.UI.Sandbox.Plates;
using Adamantium.UI3D;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The sandbox is its own game: the plates it writes in markup (Plates/) go on the entities of its scene they
/// name once the universe's UI is handed the sandbox's code, as the demo universe hands it.</summary>
[TestFixture]
public class ScenePlatesTests
{
    [Test]
    public void TheSandboxsPlates_GoOnTheEntitiesTheyName_AndOnNoOther()
    {
        var satellites = new Satellites();
        var code = new WorldCode();
        code.Replace([], [typeof(DemoUniverse).Assembly]);
        satellites.Add<IWorldCode>(code);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var service = new UniverseUIService(world, new UniverseUI());
        var point = Add(world, "Point light");
        var spot = Add(world, "Spot light");
        var directional = Add(world, "Directional light");
        var eagle = Add(world, "F-15C Eagle");
        var monkey = Add(world, "Monkey");
        var crate = Add(world, "Crate");

        service.Compute(default);

        Assert.Multiple(() =>
        {
            Assert.That(point.GetComponent<PointLightPlate>()?.Content, Is.InstanceOf<ScenePlateCard>());
            Assert.That(spot.GetComponent<SpotLightPlate>(), Is.Not.Null);
            Assert.That(directional.GetComponent<DirectionalLightPlate>(), Is.Not.Null);
            Assert.That(eagle.GetComponent<EaglePlate>(), Is.Not.Null);
            Assert.That(monkey.GetComponent<MonkeyPlate>(), Is.Not.Null);
            Assert.That(crate.GetComponent<UIRoot3D>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityRenamedAsTheEditorRenamesIt_TakesThePlateOfItsNewName_AndLosesTheOld()
    {
        var satellites = new Satellites();
        var code = new WorldCode();
        code.Replace([], [typeof(DemoUniverse).Assembly]);
        satellites.Add<IWorldCode>(code);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var service = new UniverseUIService(world, new UniverseUI());
        var light = Add(world, "Point light");
        service.Compute(default);

        light.Name = "Monkey";
        service.Compute(default);

        Assert.Multiple(() =>
        {
            Assert.That(light.GetComponent<MonkeyPlate>(), Is.Not.Null);
            Assert.That(light.GetComponent<PointLightPlate>(), Is.Null);
        });
    }

    private static Entity Add(EntityWorld world, string name)
    {
        var entity = new Entity(null, name);
        world.EntityManager.AddEntity(entity);
        world.ForceUpdate();
        return entity;
    }
}
