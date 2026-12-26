using Adamantium.Mathematics;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Markup;
using Adamantium.UI.Controls.Text;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The roots the test assembly's map (TestRoots.auml) puts on entities - by name, by id, by group, by component -
/// as the world's code is given and as the entities come and change, taken off when the code goes; their controls bound
/// to the entity they stand on.</summary>
[TestFixture]
public class UIRoot3DPlacementTests
{
    private static readonly UInt128 ChiefId = 4242;

    private EntityWorld _world;
    private UIRoot3DPlacement _plates;

    [SetUp]
    public void MakeWorld()
    {
        _world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        _plates = new UIRoot3DPlacement(_world.EntityManager);
    }

    [Test]
    public void AnEntityComing_TakesThePlateThatNamesIt()
    {
        UseCode([typeof(GoblinPlate).Assembly]);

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

        UseCode([typeof(GoblinPlate).Assembly]);

        Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Not.Null);
    }

    [Test]
    public void APlateNamingAnId_GoesOnThatEntity_WhateverItIsCalled()
    {
        UseCode([typeof(ChiefPlate).Assembly]);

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
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));

        UseCode([]);

        Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
    }

    [Test]
    public void AnEntityRemovedAndBack_HasOnePlate_TakenOffWithTheCode()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        _world.EntityManager.RemoveEntity(goblin);
        _world.ForceUpdate();

        Add(goblin);
        var back = goblin.GetComponents<GoblinPlate>().Length;
        UseCode([]);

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

        UseCode([typeof(GoblinPlate).Assembly]);
        var put = goblin.GetComponents<GoblinPlate>().Length;
        UseCode([]);

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.EqualTo(1), "not a second one");
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.SameAs(own), "not taken off: not put on by the code");
        });
    }

    [Test]
    public void AnEntityToldOfTwice_HasOnePlate_TakenOffWithTheCode()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var camp = new Entity(null, "Camp");
        var goblin = new Entity(camp, "Goblin");
        _world.EntityManager.AddEntity(camp);
        _world.EntityManager.AddEntity(goblin);
        _world.ForceUpdate();
        var put = goblin.GetComponents<GoblinPlate>().Length;

        UseCode([]);

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.EqualTo(1));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityBackAfterTheWorldWasReset_HasOnePlate_TakenOffWithTheCode()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        _world.EntityManager.Reset();

        Add(goblin);
        var back = goblin.GetComponents<GoblinPlate>().Length;
        UseCode([]);

        Assert.Multiple(() =>
        {
            Assert.That(back, Is.EqualTo(1));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null, "the plate it has is the one taken off");
        });
    }

    [Test]
    public void AnEntryWithNoTarget_GoesOnNone()
    {
        UseCode([typeof(NamelessPlate).Assembly]);

        var unnamed = Add(new Entity(null, ""));
        var named = Add(new Entity(null, "Anyone"));

        Assert.Multiple(() =>
        {
            Assert.That(unnamed.GetComponent<NamelessPlate>(), Is.Null);
            Assert.That(named.GetComponent<NamelessPlate>(), Is.Null);
        });
    }

    [Test]
    public void OnePlateMappedToSeveralTargets_GoesOnEach_AndOnceOnAnEntityTwoTakeIn()
    {
        UseCode([typeof(LookoutPlate).Assembly]);
        var lookout = Add(new Entity(null, "Lookout"));
        var sentry = Add(new Entity(null, "Sentry"));
        var guard = new Entity(null, "Guard");
        var watchingLookout = new Entity(null, "Lookout");
        _world.EntityManager.AddToGroup(guard, "Watch");
        _world.EntityManager.AddToGroup(watchingLookout, "Watch");
        Add(guard);
        Add(watchingLookout);
        var idler = Add(new Entity(null, "Idler"));

        Assert.Multiple(() =>
        {
            Assert.That(lookout.GetComponent<LookoutPlate>(), Is.Not.Null, "by one name");
            Assert.That(sentry.GetComponent<LookoutPlate>(), Is.Not.Null, "by the other");
            Assert.That(guard.GetComponent<LookoutPlate>(), Is.Not.Null, "by the group");
            Assert.That(watchingLookout.GetComponents<LookoutPlate>(), Has.Length.EqualTo(1), "by name and group: one");
            Assert.That(idler.GetComponent<LookoutPlate>(), Is.Null);
        });
    }

    [Test]
    public void APlatesControls_AreBoundToTheEntityItStandsOn()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = new Entity(null, "Goblin");
        goblin.AddComponent(new Health { Current = 30 });
        goblin.AddComponent(new Mana { Left = 7 });
        Add(goblin);
        var ui = new UniverseUI();
        ui.BeginFrame();
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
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
            Assert.That(plate.Anchor.Transform.Position.ToVector().Y, Is.EqualTo(-2d), "the markup's offset, on its place");
        });
    }

    [TestCase(true, "Watchman")]
    [TestCase(false, null)]
    public void APlatesControl_LoadedByAUniverseBinding_IsBuiltWhileItsEntityIsEnabled(bool enabled, string shown)
    {
        UseCode([typeof(WatchmanPlate).Assembly]);
        var watchman = Add(new Entity(null, "Watchman") { IsEnabled = enabled });
        var ui = new UniverseUI();
        ui.BeginFrame();
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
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
        UseCode([typeof(TrapPlate).Assembly]);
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
        UseCode([typeof(GoblinPlate).Assembly]);
        var crate = Add(new Entity(null, "Crate"));

        crate.Name = "Goblin";
        _plates.FollowChanges();

        Assert.That(crate.GetComponent<GoblinPlate>(), Is.Not.Null);
    }

    [Test]
    public void AnEntityRenamedAwayFromItsPlatesName_LosesThatPlate_AndKeepsOneTheGamePutOn()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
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
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var plate = goblin.GetComponent<GoblinPlate>();

        goblin.Name = "Gob";
        goblin.Name = "Goblin";
        _plates.FollowChanges();
        var attached = goblin.GetComponents<GoblinPlate>();
        UseCode([]);

        Assert.Multiple(() =>
        {
            Assert.That(attached, Is.EqualTo(new[] { plate }));
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
        });
    }

    [Test]
    public void AnEntityRenamedThenTakenOutOfTheWorld_IsGivenNoPlate()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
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
        UseCode([typeof(GoblinPlate).Assembly]);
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
        UseCode([typeof(BeaconPlate).Assembly]);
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
        UseCode([typeof(BeaconPlate).Assembly]);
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
        UseCode([typeof(PatrolPlate).Assembly]);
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
        UseCode([typeof(PatrolPlate).Assembly]);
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
        UseCode([typeof(PatrolPlate).Assembly]);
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
            UseCode([typeof(TrapPlate).Assembly]);
        }
        finally
        {
            TrapPlate.Breaks = false;
        }

        var trap = Add(new Entity(null, "Trap"));

        Assert.That(trap.GetComponent<TrapPlate>(), Is.Not.Null);
    }

    [Test]
    public void TheAssemblysMap_IsNamedToIt_ByItsMarkup()
    {
        var map = MarkupSingletonAttribute.Of(typeof(TestRoots).Assembly, typeof(UIRoot3DMap));

        Assert.Multiple(() =>
        {
            Assert.That(map, Is.EqualTo(typeof(TestRoots)));
            Assert.That(((UIRoot3DMap)Activator.CreateInstance(map)).Entries, Has.Count.EqualTo(9), "as written");
        });
    }

    [Test]
    public void NoPlateChosenByAComponent_LeavesTheWorldsComponentChangesUnheard()
    {
        UseCode([typeof(PatrolPlate).Assembly]);
        var heardWithOne = _plates.HearsComponents;
        UseCode([]);

        Assert.Multiple(() =>
        {
            Assert.That(heardWithOne, Is.True, "the test assembly has a plate chosen by a component");
            Assert.That(_plates.HearsComponents, Is.False, "none left");
        });
    }

    [Test]
    public void ARootsViewModel_IsDrawnByTheMapsTemplate_AndStyledByTheMapsStyle_ThroughItsCanOverride()
    {
        var satellites = new Satellites();
        var code = new Adamantium.Engine.Scenes.WorldCode();
        code.Replace([], [typeof(EnemyPlate).Assembly]);
        satellites.Add<Adamantium.Engine.Scenes.IWorldCode>(code);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var ui = new UniverseUI();
        var service = new UniverseUIService(world, ui);
        var enemy = new Entity(null, "Enemy");
        world.EntityManager.AddEntity(enemy);
        world.ForceUpdate();
        service.Compute(default);
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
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
            Assert.That(shown?.Text, Is.EqualTo("Grunt"), "drawn by the template the map's resources give");
            Assert.That(shown?.FontSize, Is.EqualTo(21), "the map's style, through the template's CanOverride");
        });
    }

    [Test]
    public void ARootTheEntityRefused_IsNotThePlacements_SoOneIsPutOnOnceTheGamesOwnIsGone()
    {
        var goblin = new Entity(null, "Goblin");
        var own = new GoblinPlate();
        goblin.AddComponent(own);
        Add(goblin);
        UseCode([typeof(GoblinPlate).Assembly]);

        goblin.RemoveComponent(own);
        goblin.Name = "Gob";
        goblin.Name = "Goblin";
        _plates.FollowChanges();

        var put = goblin.GetComponent<GoblinPlate>();
        Assert.That(put, Is.Not.Null.And.Not.SameAs(own), "the placement's own, now the game's is gone");
    }

    [Test]
    public void TheUIServiceLeavingTheWorld_TakesItsRootsOff_AndPutsNoMore()
    {
        var satellites = new Satellites();
        var code = new Adamantium.Engine.Scenes.WorldCode();
        code.Replace([], [typeof(GoblinPlate).Assembly]);
        satellites.Add<Adamantium.Engine.Scenes.IWorldCode>(code);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var service = new UniverseUIService(world, new UniverseUI());
        var goblin = new Entity(null, "Goblin");
        world.EntityManager.AddEntity(goblin);
        world.ForceUpdate();
        service.Compute(default);
        var put = goblin.GetComponent<GoblinPlate>();

        service.UnloadContent();
        var orc = new Entity(null, "Goblin");
        world.EntityManager.AddEntity(orc);
        world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(put, Is.Not.Null, "put on while the service was");
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null, "taken off as it left");
            Assert.That(orc.GetComponent<GoblinPlate>(), Is.Null, "none put after");
        });
    }

    [Test]
    public void ARootTurnedWithItsDepthNotFollowed_HasAPlaceThatCanBeTurnedBack()
    {
        var sign = new SignPlate { ShowsThroughWalls = true };

        var turn = ControlProcessor.Turn(sign, Matrix4x4F.Identity, new Vector2F(10, 4), 0);

        Assert.That(turn.Value.Determinant(), Is.Not.EqualTo(0).Within(1e-9));
    }

    // A plate turned in the world turns with its entity: its own Rotation in its entity's axes first, then the entity's
    // turn - about different axes, so the order shows.
    [Test]
    public void APlateTurnedInTheWorld_TurnsWithItsEntity()
    {
        var entity = new Entity(null, "Signpost");
        var yaw = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(30), 0f, 0f);
        entity.Transform.Rotation = yaw.As<double>();
        var plate = new SignPlate { FacesCamera = false, Rotation = new Vector3F(20, 0, 0) };
        entity.AddComponent(plate);

        var turned = ControlProcessor.Turn(plate, Matrix4x4F.Identity, Vector2F.Zero, 1).Value;
        var pitch = Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromYawPitchRoll(0.0, double.DegreesToRadians(20), 0.0));
        var expected = pitch * Matrix4x4.CreateFromQuaternion(yaw.As<double>());

        Assert.Multiple(() =>
        {
            Assert.That(turned.Row1.X, Is.EqualTo(expected.Row1.X).Within(1e-5));
            Assert.That(turned.Row1.Z, Is.EqualTo(expected.Row1.Z).Within(1e-5));
            Assert.That(turned.Row2.X, Is.EqualTo(expected.Row2.X).Within(1e-5));
            Assert.That(turned.Row2.Z, Is.EqualTo(expected.Row2.Z).Within(1e-5));
            Assert.That(turned.Row3.Y, Is.EqualTo(expected.Row3.Y).Within(1e-5));
        });
    }

    // A mirrored entity turns its plate as the turn nearest it, not as its mirror: the plate still reads forwards.
    [Test]
    public void APlateOnAMirroredEntity_IsNotMirrored()
    {
        var entity = new Entity(null, "Reflection");
        entity.Transform.ScaleFactor = new Vector3F(-1, 1, 1);
        var plate = new SignPlate { FacesCamera = false };
        entity.AddComponent(plate);

        var turned = ControlProcessor.Turn(plate, Matrix4x4F.Identity, Vector2F.Zero, 1).Value;

        Assert.That(turned.Determinant(), Is.GreaterThan(0));
    }

    [Test]
    public void TheMapsResources_ReachEveryRootOfTheScene_AndGoWithTheCode()
    {
        var satellites = new Satellites();
        var code = new Adamantium.Engine.Scenes.WorldCode();
        code.Replace([], [typeof(PatrolPlate).Assembly]);
        satellites.Add<Adamantium.Engine.Scenes.IWorldCode>(code);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var ui = new UniverseUI();
        var service = new UniverseUIService(world, ui);
        var guard = new Entity(null, "Guard");
        world.EntityManager.AddToGroup(guard, "Patrol");
        world.EntityManager.AddEntity(guard);
        world.ForceUpdate();
        service.Compute(default);
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        ui.Show(overlay);
        overlay.Children.Add(guard.GetComponent<PatrolPlate>());
        ui.BeginFrame();
        overlay.UpdateLayout(800, 600);
        var shown = guard.GetComponent<PatrolPlate>().GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
        var accent = ui.ResourceManager.FindResource("SceneAccent");

        code.Replace(code.Assemblies, []);
        service.Compute(default);

        Assert.Multiple(() =>
        {
            Assert.That(accent, Is.Not.Null, "the map's key, found by the scene");
            Assert.That(shown?.FontSize, Is.EqualTo(17), "the map's style, on a root it put");
            Assert.That(ui.ResourceManager.FindResource("SceneAccent"), Is.Null, "gone with the code");
        });
    }

    // A plate put on stands at a place of its own under its entity, made where its markup puts it - the offset along the
    // world's axes, whichever way the entity is turned and scaled - which an editor moves as an entity.
    [Test]
    public void APlatePutOn_StandsAtAPlaceOfItsOwn_MadeWhereItsMarkupPutsIt()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = new Entity(null, "Goblin");
        goblin.Transform.Position = new WorldPosition(10, 0, 0);
        goblin.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(Math.PI / 2, 0d, 0d);
        goblin.Transform.ScaleFactor = new Vector3F(2);
        Add(goblin);

        var plate = goblin.GetComponent<GoblinPlate>();
        var place = ControlsPlace.Find(goblin, typeof(GoblinPlate).FullName);
        var stands = place.Transform.WorldPosition.OffsetFrom(goblin.Transform.WorldPosition);
        Assert.Multiple(() =>
        {
            Assert.That(plate.Anchor, Is.SameAs(place));
            Assert.That(place.GetComponent<ControlsPlace>().IsSaved, Is.False, "made where the code puts it");
            Assert.That(stands.X, Is.EqualTo(0).Within(1e-4));
            Assert.That(stands.Y, Is.EqualTo(-2).Within(1e-4));
            Assert.That(stands.Z, Is.EqualTo(0).Within(1e-4));
            Assert.That(plate.Offset, Is.EqualTo(Vector3F.Zero), "the place carries it");
        });
    }

    [Test]
    public void APlaceTheModelKeeps_IsStoodAt_AsItStands()
    {
        var goblin = new Entity(null, "Goblin");
        var place = ControlsPlace.Stand(goblin, typeof(GoblinPlate).FullName,
            new Adamantium.Graphics.Core.Models.ControlsPlaceEdits { Position = new Vector3F(1, 0, 0) });
        Add(goblin);

        UseCode([typeof(GoblinPlate).Assembly]);

        Assert.Multiple(() =>
        {
            Assert.That(goblin.GetComponent<GoblinPlate>().Anchor, Is.SameAs(place));
            Assert.That(goblin.Dependencies, Has.Count.EqualTo(1), "no second place");
            Assert.That(place.Transform.Position.ToVector().X, Is.EqualTo(1d));
        });
    }

    [Test]
    public void TheCodeGone_APlaceMadeForItGoesWithIt_AndOneTheModelKeepsStays()
    {
        var saved = new Entity(null, "Goblin");
        var savedPlace = ControlsPlace.Stand(saved, typeof(GoblinPlate).FullName,
            new Adamantium.Graphics.Core.Models.ControlsPlaceEdits());
        Add(saved);
        UseCode([typeof(GoblinPlate).Assembly]);
        var made = Add(new Entity(null, "Goblin"));
        var madePlace = made.GetComponent<GoblinPlate>().Anchor;

        UseCode([]);
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(madePlace, Is.Not.SameAs(made));
            Assert.That(made.Dependencies, Is.Empty, "made for the code, gone with it");
            Assert.That(saved.Dependencies, Is.EqualTo(new[] { savedPlace }), "saved in the model");
        });
    }

    [Test]
    public void TheCodeGivenAnew_StandsThePlateAtItsEntity_AsItDid()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = new Entity(null, "Goblin");
        goblin.Transform.Position = new WorldPosition(10, 0, 0);
        Add(goblin);
        var stood = goblin.GetComponent<GoblinPlate>().Anchor.Transform.WorldPosition;

        UseCode([typeof(GoblinPlate).Assembly]);
        _world.ForceUpdate();

        var place = goblin.GetComponent<GoblinPlate>().Anchor;
        Assert.Multiple(() =>
        {
            Assert.That(place.Transform.WorldPosition, Is.EqualTo(stood));
            Assert.That(goblin.Dependencies, Is.EqualTo(new[] { place }), "one place, of the plate it has now");
        });
    }

    [Test]
    public void APlace_TakesNoPlateOfItsOwn_WhatItIsCalled()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var orc = new Entity(null, "Orc");
        var place = ControlsPlace.MakeUnder(orc, "Goblin");

        Add(orc);

        Assert.That(place.GetComponent<GoblinPlate>(), Is.Null);
    }

    // The code given and its roots put on, as the UI service does in two steps around giving the maps' resources.
    // The world's code given again - the editor building the game's code: the plate put back stands at its place, still
    // under its entity once the world has removed what it was asked to, and the place keeps where it was moved.
    [Test]
    public void TheCodeGivenAgain_PutsThePlateBackAtItsPlace_StillUnderItsEntity()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var place = ControlsPlace.Find(goblin, typeof(GoblinPlate).FullName);
        place.Transform.Position = new WorldPosition(3, 0, 0);

        UseCode([typeof(GoblinPlate).Assembly]);
        _world.ForceUpdate();

        var plate = goblin.GetComponent<GoblinPlate>();
        Assert.Multiple(() =>
        {
            Assert.That(plate.Anchor, Is.SameAs(place), "the same place");
            Assert.That(place.Owner, Is.SameAs(goblin), "still under its entity");
            Assert.That(goblin.Dependencies, Does.Contain(place));
            Assert.That(place.Transform.Position, Is.EqualTo(new WorldPosition(3, 0, 0)), "where it was moved");
        });
    }

    // Code that puts the plate no more: its place goes with it, as the plate does.
    [Test]
    public void CodeWithoutThePlate_TakesItsPlaceAway()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var place = ControlsPlace.Find(goblin, typeof(GoblinPlate).FullName);

        UseCode([]);
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Null);
            Assert.That(goblin.Dependencies, Does.Not.Contain(place));
        });
    }

    // Its markup saved with another offset: the place carries the offset, so it is the place that moves, and only then.
    [Test]
    public async Task AnEditedOffset_MovesThePlatesPlace_NotThePlateAwayFromIt()
    {
        UseCode([typeof(GoblinPlate).Assembly]);
        var goblin = Add(new Entity(null, "Goblin"));
        var plate = goblin.GetComponent<GoblinPlate>();

        await SaveEdit(plate, PlateMarkup("Offset=\"0,-3,0\""));
        var movedTo = plate.Anchor.Transform.Position.ToVector();
        await SaveEdit(plate, PlateMarkup("Offset=\"0,-2,0\" FarthestDistance=\"40\""), PlateMarkup("Offset=\"0,-2,0\""));

        Assert.Multiple(() =>
        {
            Assert.That(movedTo.Y, Is.EqualTo(-3).Within(1e-4));
            Assert.That(plate.Offset, Is.EqualTo(Vector3F.Zero), "the place carries it");
            Assert.That(plate.FarthestDistance, Is.EqualTo(40));
        });
    }

    // Dragged in an editor and saved in the model: the markup no longer says where the plate stands.
    [Test]
    public async Task AnEditedOffset_LeavesAPlaceTheModelKeeps()
    {
        var goblin = new Entity(null, "Goblin");
        var place = ControlsPlace.Stand(goblin, typeof(GoblinPlate).FullName,
            new Adamantium.Graphics.Core.Models.ControlsPlaceEdits { Position = new Vector3F(1, 0, 0) });
        Add(goblin);
        UseCode([typeof(GoblinPlate).Assembly]);
        var plate = goblin.GetComponent<GoblinPlate>();

        await SaveEdit(plate, PlateMarkup("Offset=\"0,-3,0\""));

        Assert.Multiple(() =>
        {
            Assert.That(place.Transform.Position.ToVector().X, Is.EqualTo(1d));
            Assert.That(place.Transform.Position.ToVector().Y, Is.EqualTo(0d));
            Assert.That(plate.Offset, Is.EqualTo(Vector3F.Zero));
        });
    }

    private static string PlateMarkup(string attributes) =>
        $"<UIRoot3D xmlns=\"http://adamantium/ui\" {attributes}/>";

    // The plate reported as built from the markup, as a debug build's code reports it, and the edit saved over it.
    private static async Task SaveEdit(UIRoot3D plate, string edited, string built = null)
    {
        built ??= PlateMarkup("Offset=\"0,-2,0\"");
        var file = Path.Combine(Path.GetTempPath(), "plate-edit-" + Guid.NewGuid().ToString("N") + ".auml");
        await File.WriteAllTextAsync(file, built);
        try
        {
            MarkupHotReload.Track(plate, file, MarkupHash.Of(built));
            await File.WriteAllTextAsync(file, edited);
            // Files saved before, the edit's own deleted ones among them, may be reported by the watcher too.
            var report = (await MarkupHotReload.ApplyAsync([file]))
                .Single(each => string.Equals(each.File, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase));
            Assert.That(report.IsWhole, Is.True, string.Join(" | ", report.Messages));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private void UseCode(IReadOnlyList<System.Reflection.Assembly> code)
    {
        _plates.Use(code);
        _plates.PutOnAll();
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
