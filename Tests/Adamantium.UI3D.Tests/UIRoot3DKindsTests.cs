using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The kinds of root the maps put (TestRoots.auml: a beacon's plate is of the kind Beacons) - which the world has,
/// and which are shown - and the maps a library brings besides the world's code.</summary>
[TestFixture]
public class UIRoot3DKindsTests
{
    private EntityWorld _world;
    private UIRoot3DKinds _kinds;
    private UIRoot3DPlacement _plates;

    [SetUp]
    public void MakeWorld()
    {
        _world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        _kinds = new UIRoot3DKinds();
        _plates = new UIRoot3DPlacement(_world.EntityManager, _kinds);
        _plates.Use([typeof(BeaconPlate).Assembly]);
        _plates.PutOnAll();
    }

    [Test]
    public void AnEntryNamingAKind_GivesItsRootsTheKind_TheWorldHavingItWhileOneIsPut()
    {
        var first = Add(Beacon("North"));
        var second = Add(Beacon("South"));
        var whileTwo = _kinds.Present.Count;

        Remove(first);
        var whileOne = _kinds.Present.Count;
        Remove(second);

        Assert.Multiple(() =>
        {
            Assert.That(first.GetComponent<BeaconPlate>(), Is.Null, "taken off with its entity");
            Assert.That(second.GetComponent<BeaconPlate>(), Is.Null);
            Assert.That(whileTwo, Is.EqualTo(1), "one kind, however many roots");
            Assert.That(whileOne, Is.EqualTo(1), "had while a root of it is put");
            Assert.That(_kinds.Present, Is.Empty, "gone with its last root");
        });
    }

    [Test]
    public void ARootGivenAnotherKind_LeavesTheOneItWasCountedIn_AsItGoes()
    {
        var beacon = Add(Beacon("North"));
        beacon.GetComponent<BeaconPlate>().Kind = "Traps";

        Remove(beacon);

        Assert.That(_kinds.Present, Is.Empty, "the kind it was put on as gone with it");
    }

    [Test]
    public void ANewWorldsPlacement_BeginsWithNoKind_WhatIsSwitchedOffStayingSo()
    {
        Add(Beacon("North"));
        _kinds.Show("Beacons", false);

        _ = new UIRoot3DPlacement(new EntityWorld(new AdamantiumDependencyContainer(), new Satellites()).EntityManager,
            _kinds);

        Assert.Multiple(() =>
        {
            Assert.That(_kinds.Present, Is.Empty, "the last world's kinds forgotten");
            Assert.That(_kinds.IsShown("Beacons"), Is.False);
        });
    }

    [Test]
    public void AKind_HasItsMapsWords()
    {
        var beacon = Add(Beacon("North"));

        Assert.Multiple(() =>
        {
            Assert.That(beacon.GetComponent<BeaconPlate>()?.Kind, Is.EqualTo("Beacons"));
            Assert.That(_kinds.Present[0].Name, Is.EqualTo("Beacons"));
            Assert.That(_kinds.Present[0].Phrases, Is.SameAs(PlateStrings.Current));
        });
    }

    [Test]
    public void AKindSwitchedOff_IsHidden_AKindlessRootAlwaysShown()
    {
        var changes = 0;
        _kinds.Changed += (_, _) => changes++;

        _kinds.Show("Beacons", false);
        var beaconsOff = (_kinds.IsShown("Beacons"), _kinds.IsShown("Traps"), _kinds.IsShown(null));
        _kinds.Show("Beacons", false);
        _kinds.AreShown = false;
        var allOff = (_kinds.IsShown("Traps"), _kinds.IsShown(null));
        _kinds.AreShown = true;
        _kinds.Show("Beacons", true);

        Assert.Multiple(() =>
        {
            Assert.That(beaconsOff, Is.EqualTo((false, true, true)));
            Assert.That(allOff, Is.EqualTo((false, true)), "all off hides every kind, never a root of none");
            Assert.That(_kinds.IsShown("Beacons"), Is.True);
            Assert.That(changes, Is.EqualTo(4), "a switch already where it is tells nothing");
        });
    }

    [Test]
    public void ALibrarysMap_PutsItsRoots_BesidesTheWorldsCode()
    {
        var satellites = new Satellites();
        satellites.Add<IWorldCode>(new WorldCode());
        var libraries = new UIRoot3DLibraries();
        libraries.Add(typeof(GoblinPlate).Assembly);
        satellites.Add(libraries);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var service = new UniverseUIService(world, new UniverseUI());
        var goblin = new Entity(null, "Goblin");
        world.EntityManager.AddEntity(goblin);
        world.ForceUpdate();

        service.Compute(default);

        Assert.That(goblin.GetComponent<GoblinPlate>(), Is.Not.Null);
    }

    // A library the game takes as its mod too: its map read once, not twice.
    [Test]
    public void ALibraryTheWorldsCodeHasToo_IsReadOnce()
    {
        var satellites = new Satellites();
        var code = new WorldCode();
        code.Replace([], [typeof(GoblinPlate).Assembly]);
        satellites.Add<IWorldCode>(code);
        var libraries = new UIRoot3DLibraries();
        libraries.Add(typeof(GoblinPlate).Assembly);
        satellites.Add(libraries);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        var service = new UniverseUIService(world, new UniverseUI());

        service.Compute(default);

        Assert.That(service.Maps, Has.Count.EqualTo(1));
    }

    private static Entity Beacon(string name)
    {
        var entity = new Entity(null, name);
        entity.AddComponent(new Beacon());
        return entity;
    }

    private Entity Add(Entity entity)
    {
        _world.EntityManager.AddEntity(entity);
        _world.ForceUpdate();
        return entity;
    }

    private void Remove(Entity entity)
    {
        _world.EntityManager.RemoveEntity(entity);
        _world.ForceUpdate();
    }
}
