using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;
using ModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;

namespace Adamantium.UI3D.Tests;

/// <summary>Where what the universe draws over the controls covers the pointer - an orientation cube in its corner - the
/// pointer is its: a control under it is neither hovered nor pressed, and the press goes on to the tools.</summary>
[TestFixture]
public class TopLayerInputTests
{
    private TestOutput _output;
    private SceneControlsInput _input;
    private Button _left;
    private Button _right;
    private string _clicked;
    private CoveringLayer _layer;

    // Two buttons side by side, 100 to 200 and 200 to 300 across, 100 to 140 down; the top layer covers the right one's
    // right half, from 250 on.
    [SetUp]
    public void ShowAPlateUnderTheTopLayer()
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        _left = new Button { Content = "Left", Width = 100, Height = 40 };
        _right = new Button { Content = "Right", Width = 100, Height = 40 };
        _left.Click += (_, _) => _clicked = "Left";
        _right.Click += (_, _) => _clicked = "Right";
        var root = new UIRoot3D
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _left, _right } }
        };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(root);
        overlay.UpdateLayout(400, 300);
        root.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        var universe = new QuietUniverse();
        _layer = new CoveringLayer(universe.EntityWorld, new Rectangle<float>(250, 50, 100, 150));
        universe.EntityWorld.AddService(_layer);
        // Taken in as a frame takes in the services added before it.
        universe.EntityWorld.ServiceManager.SyncServices();
        _output = new TestOutput { Universe = universe };
        _input = new SceneControlsInput(ui);
        _input.Show(overlay, _output);
        _clicked = null;
    }

    [Test]
    public void APressOnAControlUnderTheTopLayer_IsTheTopLayers()
    {
        Point(InputType.Move, 275, 120, 1);
        var hovered = _right.IsPointerOver;
        Point(InputType.Down, 275, 120, 2);
        var taken = _output.Input.IsPointerTaken;
        Point(InputType.Up, 275, 120, 3);

        Assert.Multiple(() =>
        {
            Assert.That(hovered, Is.False, "not hovered where it is not seen");
            Assert.That(_clicked, Is.Null, "not pressed");
            Assert.That(taken, Is.False, "the pointer left to the tools");
        });
    }

    // The keys come with the pointer's events, not from the keyboard: the keyboard may be another view's.
    [Test]
    public void APressWithTheKeysTheTopLayerGivesWayTo_IsTheControls()
    {
        _layer.GivesWayTo = ModifierKeys.Alt;

        Point(InputType.Move, 275, 120, 1, ModifierKeys.Alt);
        Point(InputType.Down, 275, 120, 2, ModifierKeys.Alt);
        Point(InputType.Up, 275, 120, 3, ModifierKeys.Alt);

        Assert.That(_clicked, Is.EqualTo("Right"));
    }

    [Test]
    public void APressOnAControlBesideTheTopLayer_IsTheControls()
    {
        Point(InputType.Move, 150, 120, 1);
        Point(InputType.Down, 150, 120, 2);
        var taken = _output.Input.IsPointerTaken;
        Point(InputType.Up, 150, 120, 3);

        Assert.Multiple(() =>
        {
            Assert.That(_clicked, Is.EqualTo("Left"));
            Assert.That(taken, Is.True);
        });
    }

    // Hovered on its open half, then moved under the top layer while still over it: the control is left.
    [Test]
    public void APointerMovedUnderTheTopLayer_LeavesTheControlUnderIt()
    {
        Point(InputType.Move, 225, 120, 1);
        var before = _right.IsPointerOver;
        Point(InputType.Move, 275, 120, 2);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.True, "precondition: hovered on its open half");
            Assert.That(_right.IsPointerOver, Is.False, "left once under the layer");
        });
    }

    // A list hidden under the top layer does not scroll: the wheel there zooms the camera.
    [Test]
    public void TheWheelOnAControlUnderTheTopLayer_IsTheGames()
    {
        _right.AddHandler(PointerEvents.PointerWheelChangedEvent,
            new PointerWheelEventHandler((_, args) => args.Handled = true));

        Point(InputType.Move, 275, 120, 1);
        _output.Point(new MouseInput
        {
            InputType = InputType.Wheel, Button = UniverseMouseButton.None, Position = new Vector2F(275, 120),
            Timestamp = 2, WheelDelta = 120
        });
        _output.Frame();
        _input.ReadInput();

        Assert.Multiple(() =>
        {
            Assert.That(_output.Input.IsWheelTaken, Is.False);
            Assert.That(_output.Input.MouseWheelDelta, Is.EqualTo(120), "the camera zooms on");
        });
    }

    // The top layer comes under a still pointer - the camera it turns becomes the steered one: the control under it is
    // left at once, not at the next move.
    [Test]
    public void TheTopLayerShownUnderAStillPointer_LeavesTheControl()
    {
        _layer.IsShown = false;
        Point(InputType.Move, 275, 120, 1);
        var before = _right.IsPointerOver;

        _layer.IsShown = true;
        _output.Frame();
        _input.ReadInput();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.True, "precondition: hovered with the layer gone");
            Assert.That(_right.IsPointerOver, Is.False);
        });
    }

    // A drag of the game - the camera turned from the empty scene - let go over the top layer: the control under it is
    // not told the pointer came back, so it does not enter and leave in one frame.
    [Test]
    public void AGameDragLetGoOverTheTopLayer_DoesNotEnterTheControlUnderIt()
    {
        var entered = 0;
        _right.AddHandler(PointerEvents.PointerEnteredEvent, new PointerEventHandler((_, _) => entered++));

        Point(InputType.Move, 20, 20, 1);
        Point(InputType.Down, 20, 20, 2);
        Point(InputType.Move, 275, 120, 3);
        Point(InputType.Up, 275, 120, 4);

        Assert.That(entered, Is.Zero);
    }

    // A drag of the game let go beside the top layer: the control under the pointer is hovered again.
    [Test]
    public void AGameDragLetGoBesideTheTopLayer_HoversTheControlAgain()
    {
        Point(InputType.Move, 20, 20, 1);
        Point(InputType.Down, 20, 20, 2);
        Point(InputType.Move, 225, 120, 3);
        Point(InputType.Up, 225, 120, 4);

        Assert.That(_right.IsPointerOver, Is.True);
    }

    // Let go over the top layer, then moved off it onto the control's open half: the control is hovered again.
    [Test]
    public void APointerMovedOffTheTopLayer_HoversTheControlAgain()
    {
        Point(InputType.Move, 20, 20, 1);
        Point(InputType.Down, 20, 20, 2);
        Point(InputType.Move, 275, 120, 3);
        Point(InputType.Up, 275, 120, 4);
        Point(InputType.Move, 225, 120, 5);

        Assert.That(_right.IsPointerOver, Is.True);
    }

    private void Point(InputType type, float x, float y, uint timestamp, ModifierKeys held = ModifierKeys.None)
    {
        _output.Point(new MouseInput
        {
            InputType = type, Button = type == InputType.Move ? UniverseMouseButton.None : UniverseMouseButton.Left,
            Position = new Vector2F(x, y), Timestamp = timestamp, ClickCount = type == InputType.Down ? 1 : 0,
            Modifiers = held
        });
        _output.Frame();
        _input.ReadInput();
    }
}
