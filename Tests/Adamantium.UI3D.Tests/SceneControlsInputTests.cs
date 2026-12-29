using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;
using UniverseModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;

namespace Adamantium.UI3D.Tests;

/// <summary>The mouse over an output reaches the scene's controls before the game: what they are over or hold, the game
/// does not get; a drag the game began stays the game's.</summary>
[TestFixture]
public class SceneControlsInputTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private Button _button;
    private TestOutput _output;
    private SceneControlsInput _input;
    private int _clicks;

    [SetUp]
    public void ShowAPlate()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _button = new Button { Content = "Open", Width = 100, Height = 40 };
        _button.Click += (_, _) => _clicks++;
        var root = new UIRoot3D { Content = _button };
        _overlay = new SceneOverlay { UIContext = _ui.UIContext };
        _overlay.Children.Add(root);
        _overlay.UpdateLayout(400, 300);
        // As the processor stands it over its entity: its corner at 100, 100.
        root.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(_overlay, _output);
        _clicks = 0;
    }

    [Test]
    public void AClickOnThePlatesButton_ClicksIt_AndTheGameGetsNoPress()
    {
        var taken = new List<bool>
        {
            Frame(Move(150, 120, 1), Press(150, 120, 2)),
            Frame(Release(150, 120, 3))
        };

        Assert.Multiple(() =>
        {
            Assert.That(_clicks, Is.EqualTo(1));
            Assert.That(taken, Is.EqualTo(new[] { true, true }), "taken from the press to the release");
            Assert.That(_output.Input.IsMouseButtonReleased(UniverseMouseButton.Left), Is.False, "the game saw no release");
        });
    }

    [Test]
    public void ThePointerOverThePlate_IsTheControls_WithNothingPressed()
    {
        var over = Frame(Move(150, 120, 1));
        var still = Frame();
        var beside = Frame(Move(20, 20, 2));

        Assert.Multiple(() =>
        {
            Assert.That(over, Is.True, "no tool hovers what is under the plate");
            Assert.That(still, Is.True, "nor while the pointer stands there");
            Assert.That(beside, Is.False);
            Assert.That(_button.IsPointerOver, Is.False, "left as the pointer moved off");
        });
    }

    [Test]
    public void APressBesideThePlate_IsTheGames_UntilLetGo()
    {
        var pressed = Frame(Move(20, 20, 1), Press(20, 20, 2));
        var across = Frame(Move(150, 120, 3));
        var hoveredDuringDrag = _button.IsPointerOver;
        var released = Frame(Release(150, 120, 4));

        Assert.Multiple(() =>
        {
            Assert.That(pressed, Is.False);
            Assert.That(across, Is.False, "the game's drag goes on over the plate");
            Assert.That(hoveredDuringDrag, Is.False, "the plate saw the pointer gone");
            Assert.That(released, Is.False, "the release ends the game's drag");
            Assert.That(_output.Input.IsMouseButtonReleased(UniverseMouseButton.Left), Is.True, "and the game reads it");
            Assert.That(_button.IsPointerOver, Is.True, "back over the plate once let go");
            Assert.That(_clicks, Is.Zero);
        });
    }

    [Test]
    public void APressOnThePlate_DraggedOff_StaysTheControls_UntilLetGo()
    {
        var pressed = Frame(Move(150, 120, 1), Press(150, 120, 2));
        var off = Frame(Move(20, 20, 3));
        var held = _output.Input.IsMouseButtonDown(UniverseMouseButton.Left);
        var released = Frame(Release(20, 20, 4));
        var after = Frame(Move(25, 20, 5));

        Assert.Multiple(() =>
        {
            Assert.That(new[] { pressed, off, released }, Is.All.True, "the press, the drag and the release are the controls'");
            Assert.That(held, Is.False, "the game sees no button held");
            Assert.That(after, Is.False, "the pointer is free once let go beside the plate");
            Assert.That(_clicks, Is.Zero, "let go off the button: no click");
        });
    }

    [Test]
    public void TwoPressesCloseTogether_AreADoubleClick_WithTheKeysHeld()
    {
        var counts = new List<int>();
        var shift = new List<bool>();
        _button.AddHandler(PointerEvents.PreviewPointerPressedEvent, new PointerPressedEventHandler((_, e) =>
        {
            counts.Add(e.ClickCount);
            shift.Add((e.Modifiers & InputModifiers.LeftShift) != 0);
        }));

        Frame(Move(150, 120, 1), Press(150, 120, 2, UniverseModifierKeys.Shift), Release(150, 120, 3),
            Press(150, 120, 4, UniverseModifierKeys.Shift), Release(150, 120, 5));

        Assert.Multiple(() =>
        {
            Assert.That(counts, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(shift, Is.All.True);
        });
    }

    // Over a button the camera zooms on: a control that does nothing with the wheel leaves it to the game.
    [Test]
    public void TheWheelOverAButton_StaysTheGames()
    {
        Frame(Move(150, 120, 1), Wheel(150, 120, 2));

        Assert.Multiple(() =>
        {
            Assert.That(_output.Input.IsPointerTaken, Is.True, "the pointer over the plate is still the controls'");
            Assert.That(_output.Input.IsWheelTaken, Is.False);
            Assert.That(_output.Input.MouseWheelDelta, Is.EqualTo(120), "the camera zooms on");
        });
    }

    // A control that uses the wheel - a list it scrolls - takes it: the camera does not zoom with it.
    [Test]
    public void TheWheelAControlUses_IsTheControls()
    {
        _button.AddHandler(PointerEvents.PointerWheelChangedEvent,
            new PointerWheelEventHandler((_, args) => args.Handled = true));

        Frame(Move(150, 120, 1), Wheel(150, 120, 2));

        Assert.Multiple(() =>
        {
            Assert.That(_output.Input.IsWheelTaken, Is.True);
            Assert.That(_output.Input.MouseWheelDelta, Is.Zero);
        });
    }

    [Test]
    public void TheWheelBesideThePlate_IsTheGames()
    {
        Frame(Move(20, 20, 1), Wheel(20, 20, 2));

        Assert.That(_output.Input.MouseWheelDelta, Is.EqualTo(120));
    }

    // The output's pixels are the overlay's points times its scale: a point of a plate is two pixels at 2.
    [Test]
    public void OnADenserOutput_ThePixelIsFoundAsAPoint()
    {
        _input.Forget(_overlay);
        _output = new TestOutput(pixelsPerPoint: 2);
        _input.Show(_overlay, _output);

        Frame(Move(300, 240, 1));

        Assert.That(_button.IsPointerOver, Is.True, "pixel 300, 240 is point 150, 120");
    }

    [Test]
    public void ThePointerLeavingTheOutput_LeavesThePlate()
    {
        Frame(Move(150, 120, 1));
        var left = Frame(new MouseInput { InputType = InputType.Leave, Button = UniverseMouseButton.None, Timestamp = 2 });

        Assert.Multiple(() =>
        {
            Assert.That(_button.IsPointerOver, Is.False);
            Assert.That(left, Is.False);
        });
    }

    [Test]
    public void AnOverlayForgotten_IsReachedNoMore()
    {
        _input.Forget(_overlay);

        var taken = Frame(Move(150, 120, 1), Press(150, 120, 2));

        Assert.Multiple(() =>
        {
            Assert.That(taken, Is.False);
            Assert.That(_button.IsPointerOver, Is.False);
        });
    }

    [Test]
    public void AnOverlayForgotten_UnderThePointer_IsLeft()
    {
        Frame(Move(150, 120, 1));

        _input.Forget(_overlay);

        Assert.That(_button.IsPointerOver, Is.False);
    }

    // Mouse look: the universe holds the pointer, the cursor is hidden - a plate under where it was takes nothing.
    [Test]
    public void ThePointerHeldByTheUniverse_IsNotTheControls()
    {
        Frame(Move(150, 120, 1));
        _output.Input.HoldPointer(true);

        var held = Frame();

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.False);
            Assert.That(_button.IsPointerOver, Is.False);
        });
    }

    // Let go while the game stood at a breakpoint: the frame's input was read with no plate to hand it to.
    [Test]
    public void AReleaseTheControlsWereNotHanded_EndsTheirPress()
    {
        Frame(Move(150, 120, 1), Press(150, 120, 2));
        _output.Point(Release(150, 120, 3));
        _output.Frame();

        var after = Frame(Move(20, 20, 4));

        Assert.Multiple(() =>
        {
            Assert.That(after, Is.False, "the pointer is free beside the plate");
            Assert.That(_button.IsPressed, Is.False);
        });
    }

    // Two views: the pointer moves from a plate of one onto a plate of the other within a frame, whichever is read first.
    [Test]
    public void ThePointerOntoAnotherViewsPlate_StaysOverIt()
    {
        var other = new Button { Content = "Close", Width = 100, Height = 40 };
        var root = new UIRoot3D { Content = other };
        var overlay = new SceneOverlay { UIContext = _ui.UIContext };
        overlay.Children.Add(root);
        overlay.UpdateLayout(400, 300);
        root.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        var output = new TestOutput();
        // The other view read first.
        _input.Forget(_overlay);
        _input.Show(overlay, output);
        _input.Show(_overlay, _output);
        Frame(Move(150, 120, 1));

        output.Point(Move(150, 120, 2));
        output.Frame();
        Frame(new MouseInput { InputType = InputType.Leave, Button = UniverseMouseButton.None, Timestamp = 3 });

        Assert.Multiple(() =>
        {
            Assert.That(other.IsPointerOver, Is.True);
            Assert.That(_button.IsPointerOver, Is.False);
        });
    }

    // The frame's events come in and the controls read them first; whether they took the pointer.
    private bool Frame(params MouseInput[] events)
    {
        foreach (var input in events)
        {
            _output.Point(input);
        }

        _output.Frame();
        _input.ReadInput();
        return _output.Input.IsPointerTaken;
    }

    private static MouseInput Move(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Move, Button = UniverseMouseButton.None, Position = new Vector2F(x, y), Timestamp = timestamp
    };

    private static MouseInput Press(float x, float y, uint timestamp, UniverseModifierKeys keys = UniverseModifierKeys.None) => new()
    {
        InputType = InputType.Down, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = timestamp,
        Modifiers = keys, ClickCount = 1
    };

    private static MouseInput Release(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Up, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = timestamp
    };

    private static MouseInput Wheel(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Wheel, Button = UniverseMouseButton.None, Position = new Vector2F(x, y), Timestamp = timestamp,
        WheelDelta = 120
    };
}
