using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.UI.Core;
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
        _plates.FollowChanges();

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
        _plates.FollowChanges();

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
        _plates.FollowChanges();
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
        _plates.FollowChanges();

        Assert.That(crate.GetComponent<GoblinPlate>(), Is.Null);
    }

    [Test]
    public void AnEntityRenamedOnAnotherThread_TakesItsPlateOnTheUniversesThread()
    {
        _plates.Use([typeof(GoblinPlate).Assembly]);
        var crate = Add(new Entity(null, "Crate"));

        System.Threading.Tasks.Task.Run(() => crate.Name = "Goblin").Wait();
        var before = crate.GetComponent<GoblinPlate>();
        _plates.FollowChanges();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null, "not put on from the renaming thread");
            Assert.That(crate.GetComponent<GoblinPlate>(), Is.Not.Null);
        });
    }

    [Test]
    public void AnEntityWithTheComponentAPlateNames_TakesThatPlate_AndOneWithoutItDoesNot()
    {
        _plates.Use([typeof(BeaconPlate).Assembly]);
        var tower = new Entity(null, "Tower");
        tower.AddComponent(new Beacon());
        Add(tower);
        var crate = Add(new Entity(null, "Crate"));

        Assert.Multiple(() =>
        {
            Assert.That(tower.GetComponent<BeaconPlate>(), Is.Not.Null);
            Assert.That(crate.GetComponent<BeaconPlate>(), Is.Null);
        });
    }

    [Test]
    public void TheComponentGivenLater_BringsItsPlate_AndTakenOff_TakesItOff()
    {
        _plates.Use([typeof(BeaconPlate).Assembly]);
        var tower = Add(new Entity(null, "Tower"));
        var beacon = new Beacon();

        tower.AddComponent(beacon);
        _plates.FollowChanges();
        var given = tower.GetComponent<BeaconPlate>();
        tower.RemoveComponent(beacon);
        _plates.FollowChanges();

        Assert.Multiple(() =>
        {
            Assert.That(given, Is.Not.Null, "given the beacon");
            Assert.That(tower.GetComponent<BeaconPlate>(), Is.Null, "the beacon taken off");
        });
    }

    [Test]
    public void AnEntityOfTheGroupAPlateNames_TakesThatPlate_WhateverItIsCalled()
    {
        _plates.Use([typeof(PatrolPlate).Assembly]);
        var guard = new Entity(null, "Guard");
        _world.EntityManager.AddToGroup(guard, "Patrol");
        Add(guard);
        var idler = Add(new Entity(null, "Idler"));

        Assert.Multiple(() =>
        {
            Assert.That(guard.GetComponent<PatrolPlate>(), Is.Not.Null);
            Assert.That(idler.GetComponent<PatrolPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityJoiningTheGroup_TakesItsPlate_AndLeavingIt_LosesIt()
    {
        _plates.Use([typeof(PatrolPlate).Assembly]);
        var guard = Add(new Entity(null, "Guard"));

        _world.EntityManager.AddToGroup(guard, "Patrol");
        _plates.FollowChanges();
        var joined = guard.GetComponent<PatrolPlate>();
        _world.EntityManager.RemoveFromGroup(guard, "Patrol");
        _plates.FollowChanges();

        Assert.Multiple(() =>
        {
            Assert.That(joined, Is.Not.Null, "joined");
            Assert.That(guard.GetComponent<PatrolPlate>(), Is.Null, "left");
        });
    }

    [Test]
    public void TheGroupRemoved_TakesItsPlateOffEveryEntityOfIt()
    {
        _plates.Use([typeof(PatrolPlate).Assembly]);
        var guard = new Entity(null, "Guard");
        var scout = new Entity(null, "Scout");
        _world.EntityManager.AddToGroup(guard, "Patrol");
        _world.EntityManager.AddToGroup(scout, "Patrol");
        Add(guard);
        Add(scout);
        _plates.FollowChanges();
        var put = guard.GetComponent<PatrolPlate>();

        _world.EntityManager.RemoveGroup("Patrol");
        _plates.FollowChanges();

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.Not.Null, "put on while the group was");
            Assert.That(guard.GetComponent<PatrolPlate>(), Is.Null);
            Assert.That(scout.GetComponent<PatrolPlate>(), Is.Null);
        });
    }

    [Test]
    public void TheCodeGiven_MakesNoPlate_UntilAnEntityItGoesOnComes()
    {
        // Its constructor throws while the code is given: read from the class, the plate is not made.
        TrapPlate.Breaks = true;
        try
        {
            _plates.Use([typeof(TrapPlate).Assembly]);
        }
        finally
        {
            TrapPlate.Breaks = false;
        }

        var trap = Add(new Entity(null, "Trap"));

        Assert.That(trap.GetComponent<TrapPlate>(), Is.Not.Null);
    }

    [Test]
    public void APlatesMarkup_WritesWhatItGoesOn_OnItsClass()
    {
        var goblin = typeof(GoblinPlate).GetCustomAttributes(typeof(MarkupValueAttribute), true)
            .Cast<MarkupValueAttribute>().ToDictionary(written => written.Property, written => written.Value);
        var chief = typeof(ChiefPlate).GetCustomAttributes(typeof(MarkupValueAttribute), true)
            .Cast<MarkupValueAttribute>().ToDictionary(written => written.Property, written => written.Value);

        Assert.Multiple(() =>
        {
            Assert.That(goblin[nameof(UIRoot3D.Target)], Is.EqualTo("Goblin"));
            Assert.That(goblin[nameof(UIRoot3D.Component)], Is.EqualTo(typeof(Health)));
            Assert.That(goblin.ContainsKey(nameof(UIRoot3D.Offset)), Is.False, "only what is marked to be");
            Assert.That(chief[nameof(UIRoot3D.TargetId)], Is.EqualTo("4242"));
        });
    }

    [Test]
    public void NoPlateChosenByAComponent_LeavesTheWorldsComponentChangesUnheard()
    {
        _plates.Use([typeof(PatrolPlate).Assembly]);
        var heardWithOne = _plates.HearsComponents;
        _plates.Use([]);

        Assert.Multiple(() =>
        {
            Assert.That(heardWithOne, Is.True, "the test assembly has a plate chosen by a component");
            Assert.That(_plates.HearsComponents, Is.False, "none left");
        });
    }

    [Test]
    public void APlatesViewModel_IsDrawnByTheTemplateItsMarkupLinks_AndStyledByItsStyles()
    {
        _plates.Use([typeof(EnemyPlate).Assembly]);
        var enemy = Add(new Entity(null, "Enemy"));
        var ui = new UniverseUI();
        ui.BeginFrame();
        var overlay = new SceneOverlay { Dispatcher = ui.Dispatcher };
        ui.Show(overlay);

        var plate = enemy.GetComponent<EnemyPlate>();
        plate.Content = new PlateModel { Name = "Grunt" };
        overlay.Children.Add(plate);
        ui.BeginFrame();
        overlay.UpdateLayout(800, 600);
        ui.BeginFrame();
        overlay.UpdateLayout(800, 600);
        var shown = plate.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(shown?.Text, Is.EqualTo("Grunt"), "drawn by the linked template");
            Assert.That(shown?.FontSize, Is.EqualTo(21), "styled by the linked dictionary's style");
        });
    }

    [Test]
    public void APlateDerivingFromAnother_GoesOnTheEntitiesItNamesItself()
    {
        _plates.Use([typeof(BigTrapPlate).Assembly]);

        var bigTrap = Add(new Entity(null, "BigTrap"));
        var trap = Add(new Entity(null, "Trap"));

        Assert.Multiple(() =>
        {
            Assert.That(bigTrap.GetComponent<BigTrapPlate>(), Is.Not.Null);
            Assert.That(trap.GetComponents<TrapPlate>().OfType<BigTrapPlate>(), Is.Empty, "not the base's");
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
