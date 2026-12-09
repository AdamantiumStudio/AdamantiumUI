using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.UI.Controls.Text;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Plates written in markup - GoblinPlate.auml by its target's name, ChiefPlate.auml by its id - put on the
/// entities they name as the world's code is given and as the entities come, and taken off when the code goes; their
/// controls bound to the entity they stand on.</summary>
[TestFixture]
public class PlatePlacementTests
{
    private static readonly UInt128 ChiefId = 4242;

    private EntityWorld _world;
    private PlatePlacement _plates;

    [SetUp]
    public void MakeWorld()
    {
        _world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        _plates = new PlatePlacement(_world.EntityManager);
    }

    [Test]
    public void AnEntityComing_TakesThePlateThatNamesIt()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);

        var goblin = Add(new Entity(null, "Goblin"));
        var orc = Add(new Entity(null, "Orc"));

        Assert.Multiple(() =>
        {
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Not.Null);
            Assert.That(orc.GetComponent<GoblinPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityAlreadyInTheWorld_TakesItsPlateAsTheCodeComes()
    {
        var goblin = Add(new Entity(null, "Goblin"));

        _plates.Use([typeof(GoblinPlate).Assembly]);

        Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Not.Null);
    }

    [Test]
    public void APlateNamingAnId_GoesOnThatEntity_WhateverItIsCalled()
    {
        _plates.Use([typeof(ChiefPlate).Assembly]);

        var chief = Add(new Entity(null, "Grumsh", ChiefId));
        var other = Add(new Entity(null, "Grumsh"));

        Assert.Multiple(() =>
        {
            Assert.That(chief.GetComponent<ChiefPlate>(), Is.Not.Null);
            Assert.That(other.GetComponent<ChiefPlate>(), Is.Null);
        });
    }

    [Test]
    public void TheCodeGone_ItsPlatesGoWithIt()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));

        _plates.Use([]);

        Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
    }

    [Test]
    public void APlatesControls_AreBoundToTheEntityItStandsOn()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = new Entity(null, "Goblin");
        goblin.AddComponent(new Health { Current = 30 });
        Add(goblin);
        var ui = new UniverseUI();
        ui.BeginFrame();
        var overlay = new SceneOverlay { Dispatcher = ui.Dispatcher };
        ui.Show(overlay);

        var plate = goblin.GetComponent<GoblinPlate>();
        overlay.Children.Add(plate);
        ui.BeginFrame();
        overlay.UpdateLayout(800, 600);

        Assert.Multiple(() =>
        {
            Assert.That(Shown(plate, "PlateName"), Is.EqualTo("Goblin"));
            Assert.That(Shown(plate, "PlateHealth"), Is.EqualTo("30"));
            Assert.That(plate.Offset.Y, Is.EqualTo(-2f), "the markup's offset");
        });
    }

    private Entity Add(Entity entity)
    {
        _world.EntityManager.AddEntity(entity);
        _world.ForceUpdate();
        return entity;
    }

    private static string Shown(UIRoot3D plate, string name) =>
        plate.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.Name == name)?.Text;
}
