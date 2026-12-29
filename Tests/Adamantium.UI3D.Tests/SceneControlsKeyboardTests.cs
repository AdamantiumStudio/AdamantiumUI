using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A field of a plate clicked takes the output's keys and text, as a window's does, and the game and the camera
/// read none while it has the focus; a click beside the plate gives them back.</summary>
[TestFixture]
public class SceneControlsKeyboardTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private TextBox _field;
    private TestOutput _output;
    private SceneControlsInput _input;

    [SetUp]
    public void ShowAPlateWithAField()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _field = new TextBox { Width = 160, Height = 32 };
        var root = new UIRoot3D { Content = _field };
        _overlay = new SceneOverlay { UIContext = _ui.UIContext };
        _overlay.Children.Add(root);
        _overlay.UpdateLayout(400, 300);
        root.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(_overlay, _output);
    }

    [Test]
    public void TextTypedIntoAFieldClicked_GoesThere_AndTheGameReadsNoKey()
    {
        Frame(Move(150, 115, 1), Press(150, 115, 2), Release(150, 115, 3));
        Assume.That(_ui.UIContext.Focus.Focused, Is.SameAs(_field), "the click gives the field the focus");

        _output.Press(new KeyboardInput { Key = Keys.A, InputType = InputType.Down, Timestamp = 4 });
        _output.Type("a");
        _output.Press(new KeyboardInput { Key = Keys.A, InputType = InputType.Up, Timestamp = 5 });
        _output.Type("bc");
        _output.Press(new KeyboardInput { Key = Keys.Back, InputType = InputType.Down, Timestamp = 6 });
        _output.Press(new KeyboardInput { Key = Keys.W, InputType = InputType.Down, Timestamp = 7 });
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_field.Text, Is.EqualTo("ab"), "typed in order, the last letter taken back");
            Assert.That(_output.Input.IsKeyboardTaken, Is.True);
            Assert.That(_output.Input.IsKeyDown(Keys.W) || _output.Input.Text.Length > 0, Is.False,
                "the camera moves no more, the game reads no text");
        });
    }

    [Test]
    public void AClickBesideThePlate_TakesTheFocusAway_AndTheKeysAreTheGamesAgain()
    {
        Frame(Move(150, 115, 1), Press(150, 115, 2), Release(150, 115, 3));
        Frame(Move(20, 20, 4), Press(20, 20, 5), Release(20, 20, 6));

        _output.Press(new KeyboardInput { Key = Keys.W, InputType = InputType.Down, Timestamp = 7 });
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_ui.UIContext.Focus.Focused, Is.Null);
            Assert.That(_ui.UIContext.Keyboard.FocusedComponent, Is.Null, "the field is told it lost the focus");
            Assert.That(_output.Input.IsKeyboardTaken, Is.False);
            Assert.That(_output.Input.IsKeyDown(Keys.W), Is.True);
        });
    }

    [Test]
    public void AShortcutTypedIntoAField_IsTheLayoutsKey_NotThePlace()
    {
        Frame(Move(150, 115, 1), Press(150, 115, 2), Release(150, 115, 3));
        _output.Type("abc");
        Frame();

        // Control with the key a layout puts A on where QWERTY has Q: select all.
        _output.Press(new KeyboardInput
        {
            Key = Keys.Q, LayoutKey = Keys.A, InputType = InputType.Down, Modifiers = ModifierKeys.Control, Timestamp = 4
        });
        _output.Press(new KeyboardInput
        {
            Key = Keys.Q, LayoutKey = Keys.A, InputType = InputType.Up, Modifiers = ModifierKeys.Control, Timestamp = 5
        });
        _output.Type("x");
        Frame();

        Assert.That(_field.Text, Is.EqualTo("x"));
    }

    [Test]
    public void AnOverlayForgotten_GivesUpItsFieldsFocus()
    {
        Frame(Move(150, 115, 1), Press(150, 115, 2), Release(150, 115, 3));
        Assume.That(_ui.UIContext.Focus.Focused, Is.SameAs(_field));

        _input.Forget(_overlay);
        _input.Show(_overlay, _output);
        _output.Press(new KeyboardInput { Key = Keys.W, InputType = InputType.Down, Timestamp = 4 });
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_ui.UIContext.Focus.Focused, Is.Null);
            Assert.That(_output.Input.IsKeyDown(Keys.W), Is.True, "shown again, it takes no key before it is clicked");
        });
    }

    [Test]
    public void WithNoFieldFocused_TheKeysAreTheGames()
    {
        _output.Press(new KeyboardInput { Key = Keys.W, InputType = InputType.Down, Timestamp = 1 });
        Frame();

        Assert.That(_output.Input.IsKeyDown(Keys.W), Is.True);
    }

    private void Frame(params MouseInput[] events)
    {
        foreach (var e in events)
        {
            _output.Point(e);
        }

        _output.Frame();
        _input.ReadInput();
    }

    private static MouseInput Move(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Move, Button = UniverseMouseButton.None, Position = new Vector2F(x, y), Timestamp = timestamp
    };

    private static MouseInput Press(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Down, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = timestamp,
        ClickCount = 1
    };

    private static MouseInput Release(float x, float y, uint timestamp) => new()
    {
        InputType = InputType.Up, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = timestamp
    };
}
