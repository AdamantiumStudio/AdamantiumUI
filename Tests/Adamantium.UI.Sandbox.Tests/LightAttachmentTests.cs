using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Sandbox.SceneUI;
using Adamantium.UI3D;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>A light's name dropped on a model's plate hangs the light under the model where it stands; the light's plate
/// then shows a button that takes it off again, where it stands.</summary>
[TestFixture]
public class LightAttachmentTests
{
    private EntityWorld _world;
    private UniverseUI _ui;
    private UniverseUIService _service;
    private SceneOverlay _overlay;
    private Entity _light;
    private Entity _model;

    [SetUp]
    public void MakeWorld()
    {
        var satellites = new Satellites();
        var code = new WorldCode();
        code.Replace([], [typeof(DemoUniverse).Assembly]);
        satellites.Add<IWorldCode>(code);
        _world = new EntityWorld(new AdamantiumDependencyContainer(), satellites);
        _ui = new UniverseUI();
        _service = new UniverseUIService(_world, _ui);

        _light = new Entity(null, "Point light");
        _light.AddComponent(new Light());
        _light.Transform.Position = new WorldPosition(4, 2, -1);
        _model = new Entity(null, "F-15C Eagle");
        _model.Transform.Position = new WorldPosition(-3, 0, 5);
        _model.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3<float>.UnitY, 0.7f).As<double>();
        _world.EntityManager.AddToGroup(_model, DemoUniverse.ModelsGroup);
        _world.EntityManager.AddEntity(_light);
        _world.EntityManager.AddEntity(_model);
        _world.ForceUpdate();
        _service.Compute(default);

        // Shown in the scene's UI, as the scene's controls processor shows them: live, finding the map's resources.
        _overlay = new SceneOverlay { UIContext = _ui.UIContext };
        _overlay.Children.Add(_light.GetComponent<LightPlate>());
        _overlay.Children.Add(_model.GetComponent<ModelPlate>());
        _overlay.UpdateLayout(800, 600);
    }

    [Test]
    public void ALightDroppedOnAModel_HangsUnderIt_AndItsButtonTakesItOff_WhereItStands()
    {
        var standing = _light.Transform.WorldPosition;
        var detach = DetachButton();
        Assert.That(detach.Visibility, Is.EqualTo(Visibility.Collapsed), "a light on its own has nothing to come off");

        DropOnModel(_light);
        var attached = _light.Owner;
        var whileAttached = _light.Transform.WorldPosition;
        var shown = detach.Visibility;

        detach.Command.Execute(detach.CommandParameter);
        NextFrame();

        Assert.Multiple(() =>
        {
            Assert.That(attached, Is.SameAs(_model), "the drop hangs the light under the model");
            Assert.That(Near(whileAttached, standing), Is.True, "attached where it stood");
            Assert.That(shown, Is.EqualTo(Visibility.Visible), "the button shows while it is attached");
            Assert.That(_light.Owner, Is.Null, "the button takes it off");
            Assert.That(_world.MainScene.RootEntities, Does.Contain(_light), "a root of its scene again");
            Assert.That(Near(_light.Transform.WorldPosition, standing), Is.True, "taken off where it stood");
            Assert.That(detach.Visibility, Is.EqualTo(Visibility.Collapsed), "and the button goes");
        });
    }

    [Test]
    public void AnythingButALight_DroppedOnAModel_StaysWhereItIs()
    {
        var crate = new Entity(null, "Crate");
        _world.EntityManager.AddEntity(crate);
        _world.ForceUpdate();

        DropOnModel(crate);

        Assert.That(crate.Owner, Is.Null);
    }

    private void DropOnModel(Entity carried)
    {
        // As the drag session hands it: the element under the pointer - the model's name - as the original source.
        var target = (Border)_model.GetComponent<ModelPlate>().Content;
        var data = new DataPackage();
        data.Set(carried);
        var drop = new DragDropEventArgs(data, carried, default) { OriginalSource = target.Child };

        DragDrop.GetDropCommand(target).Execute(drop);
        NextFrame();
    }

    // The world settles what was asked of it, and the scene's UI runs a frame over it: its plates laid out anew.
    private void NextFrame()
    {
        _world.ForceUpdate();
        _service.Compute(default);
        _overlay.UpdateLayout(800, 600);
        _service.FrameEnded();
    }

    private Button DetachButton()
    {
        var panel = (StackPanel)((Border)_light.GetComponent<LightPlate>().Content).Child;
        return panel.Children.OfType<Button>().First();
    }

    private static bool Near(WorldPosition a, WorldPosition b) => (a - b).Length() < 1e-4;
}
