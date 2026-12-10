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
    public void AnEntityRemovedAndBack_HasOnePlate_TakenOffWithTheCode()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        _world.EntityManager.RemoveEntity(goblin);
        _world.ForceUpdate();

        Add(goblin);
        var back = goblin.GetComponents<GoblinPlate>().Length;
        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(back, Is.EqualTo(1));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null, "the plate it has is the one taken off");
        });
    }

    [Test]
    public void APlateTheGamePutOnItself_IsLeftAsItIs()
    {
        var goblin = new Entity(null, "Goblin");
        var own = new GoblinPlate();
        goblin.AddComponent(own);
        Add(goblin);

        _plates.Use([typeof(GoblinPlate).Assembly]);
        var put = goblin.GetComponents<GoblinPlate>().Length;
        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.EqualTo(1), "not a second one");
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.SameAs(own), "not taken off: not put on by the code");
        });
    }

    [Test]
    public void AnEntityToldOfTwice_HasOnePlate_TakenOffWithTheCode()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var camp = new Entity(null, "Camp");
        var goblin = new Entity(camp, "Goblin");
        _world.EntityManager.AddEntity(camp);
        _world.EntityManager.AddEntity(goblin);
        _world.ForceUpdate();
        var put = goblin.GetComponents<GoblinPlate>().Length;

        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.EqualTo(1));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityBackAfterTheWorldWasReset_HasOnePlate_TakenOffWithTheCode()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        _world.EntityManager.Reset();

        Add(goblin);
        var back = goblin.GetComponents<GoblinPlate>().Length;
        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(back, Is.EqualTo(1));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null, "the plate it has is the one taken off");
        });
    }

    [Test]
    public void APlateNamingNoEntity_GoesOnNone()
    {
        _plates.Use([typeof(NamelessPlate).Assembly]);

        var unnamed = Add(new Entity(null, ""));

        Assert.That(unnamed.GetComponent<NamelessPlate>(), Is.Null);
    }

    [Test]
    public void APlatesControls_AreBoundToTheEntityItStandsOn()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = new Entity(null, "Goblin");
        goblin.AddComponent(new Health { Current = 30 });
        goblin.AddComponent(new Mana { Left = 7 });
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
            Assert.That(Shown(plate, "PlateName"), Is.EqualTo("Goblin"), "the entity, through the component's owner");
            Assert.That(Shown(plate, "PlateHealth"), Is.EqualTo("30"), "the plate's component");
            Assert.That(Shown(plate, "PlateMana"), Is.EqualTo("7"), "the component its binding names instead");
            Assert.That(plate.Offset.Y, Is.EqualTo(-2f), "the markup's offset");
        });
    }

    [TestCase(true, "Watchman")]
    [TestCase(false, null)]
    public void APlatesControl_LoadedByAUniverseBinding_IsBuiltWhileItsEntityIsEnabled(bool enabled, string shown)
    {
        _plates.Use([typeof(WatchmanPlate).Assembly]);
        var watchman = Add(new Entity(null, "Watchman") { IsEnabled = enabled });
        var ui = new UniverseUI();
        ui.BeginFrame();
        var overlay = new SceneOverlay { Dispatcher = ui.Dispatcher };
        ui.Show(overlay);

        var plate = watchman.GetComponent<WatchmanPlate>();
        overlay.Children.Add(plate);
        ui.BeginFrame();
        overlay.UpdateLayout(800, 600);

        Assert.That(Shown(plate, "WatchmanName"), Is.EqualTo(shown));
    }

    [Test]
    public void APlateThatThrowsAsItIsPutOn_LeavesTheOtherEntitiesOfTheBatchTheirPlates()
    {
        _plates.Use([typeof(TrapPlate).Assembly]);
        TrapPlate.Breaks = true;
        try
        {
            var trap = new Entity(null, "Trap");
            var goblin = new Entity(null, "Goblin");
            _world.EntityManager.AddEntity(trap);
            _world.EntityManager.AddEntity(goblin);

            Assert.DoesNotThrow(() => _world.ForceUpdate());
            Assert.Multiple(() =>
            {
                Assert.That(trap.GetComponent<TrapPlate>(), Is.Null);
                Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Not.Null);
            });
        }
        finally
        {
            TrapPlate.Breaks = false;
        }
    }

    [Test]
    public void AnEntityRenamedToTheNameAPlateNames_TakesThatPlate()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var crate = Add(new Entity(null, "Crate"));

        crate.Name = "Goblin";
        _plates.FollowRenames();

        Assert.That(crate.GetComponent<GoblinPlate>(), Is.Not.Null);
    }

    [Test]
    public void AnEntityRenamedAwayFromItsPlatesName_LosesThatPlate_AndKeepsOneTheGamePutOn()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var own = new ChiefPlate();
        goblin.AddComponent(own);

        goblin.Name = "Crate";
        _plates.FollowRenames();

        Assert.Multiple(() =>
        {
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
            Assert.That(goblin.GetComponent<ChiefPlate>(), Is.SameAs(own));
        });
    }

    [Test]
    public void AnEntityRenamedThereAndBack_KeepsThePlateItHad_TakenOffWithTheCode()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var plate = goblin.GetComponent<GoblinPlate>();

        goblin.Name = "Gob";
        goblin.Name = "Goblin";
        _plates.FollowRenames();
        var kept = goblin.GetComponents<GoblinPlate>();
        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(kept, Is.EqualTo(new[] { plate }));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityRenamedThenTakenOutOfTheWorld_IsGivenNoPlate()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var crate = Add(new Entity(null, "Crate"));

        crate.Name = "Goblin";
        _world.EntityManager.RemoveEntity(crate);
        _world.ForceUpdate();
        _plates.FollowRenames();

        Assert.That(crate.GetComponent<GoblinPlate>(), Is.Null);
    }

    [Test]
    public void AnEntityRenamedOnAnotherThread_TakesItsPlateOnTheUniversesThread()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var crate = Add(new Entity(null, "Crate"));

        System.Threading.Tasks.Task.Run(() => crate.Name = "Goblin").Wait();
        var before = crate.GetComponent<GoblinPlate>();
        _plates.FollowRenames();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null, "not put on from the renaming thread");
            Assert.That(crate.GetComponent<GoblinPlate>(), Is.Not.Null);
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
