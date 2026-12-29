using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>An input method composes for a field of a plate as for one of a window: the composition reaches the field,
/// its caret goes back to the output where the field shows, and a password field turns the output's input method off.
/// </summary>
[TestFixture]
public class SceneInputMethodTests
{
    // Two pixels a point: what the output is told is in its pixels, not the overlay's points.
    private const float Scale = 2;

    private UniverseUI _ui;
    private TextBox _field;
    private PasswordBox _password;
    private TestOutput _output;
    private UIRoot3D _plate;
    private SceneOverlay _overlay;
    private SceneControlsInput _input;

    [SetUp]
    public void ShowAPlateTurnedAway()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _field = new TextBox { Width = 160, Height = 32 };
        _password = new PasswordBox { Width = 160, Height = 32 };
        var root = new UIRoot3D
        {
            Content = new StackPanel { Orientation = Orientation.Vertical, Children = { _field, _password } }
        };
        var overlay = new SceneOverlay { UIContext = _ui.UIContext };
        overlay.Children.Add(root);
        overlay.UpdateLayout(400, 300);
        _plate = root;
        _overlay = overlay;
        // Turned 60 degrees about its left edge: a point u across it shows at 100 + u / 2 points.
        var turn = Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) *
                   Matrix4x4.CreateScale<double>(1, 1, 0.001);
        root.StandAt(100, 100, 0, turn);
        _output = new TestOutput(Scale);
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(overlay, _output);
    }

    [Test]
    public void AComposition_ReachesTheFieldClicked_AndOnlyTheCommittedTextGoesIn()
    {
        Click(110, 115);
        Assume.That(_ui.UIContext.Focus.Focused, Is.SameAs(_field));
        var seen = new List<string>();
        _field.AddHandler(Keyboard.TextCompositionStartedEvent,
            new TextCompositionEventHandler((_, _) => seen.Add("started")));
        _field.AddHandler(Keyboard.TextCompositionChangedEvent,
            new TextCompositionEventHandler((_, e) => seen.Add($"changed {e.Text} {e.CursorPosition}")));
        _field.AddHandler(Keyboard.TextCompositionEndedEvent,
            new TextCompositionEventHandler((_, _) => seen.Add("ended")));

        Compose(InputType.CompositionStarted, string.Empty, 0);
        Compose(InputType.CompositionChanged, "ni", 2);
        Frame();
        var composing = _field.Text;
        Compose(InputType.CompositionEnded, string.Empty, 0);
        _output.Type("你");
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(new[] { "started", "changed ni 2", "ended" }));
            Assert.That(composing, Is.Empty, "what is being composed is not in the text");
            Assert.That(_field.Text, Is.EqualTo("你"));
            Assert.That(_output.Input.Text, Is.Empty, "the game reads none of it");
        });
    }

    [Test]
    public void TheCaretOfAFieldOfATurnedPlate_ReachesTheOutput_WhereTheFieldShows()
    {
        Click(110, 115);
        _output.Type("abcd");
        Frame();
        var caret = _output.InputMethodCaret;
        var shown = _field.TransformBoundsToVisual(_field.RootVisual);

        Assert.Multiple(() =>
        {
            Assert.That(caret.Height, Is.GreaterThan(0));
            Assert.That(shown.Width, Is.EqualTo(80).Within(1), "the field shows half as wide");
            Assert.That(caret.X, Is.InRange(shown.X * Scale, shown.Right * Scale), "in the output's pixels, in the field");
            Assert.That(caret.Y, Is.InRange(shown.Y * Scale, shown.Bottom * Scale));
            Assert.That(caret.X, Is.GreaterThan(shown.X * Scale), "on past the text typed");
        });
    }

    // The plate moved while its field is typed into: the caret follows it, with no key pressed.
    [Test]
    public void TheCaretOfAFieldOfAPlateThatMoves_FollowsIt()
    {
        Click(110, 115);
        _output.Type("ab");
        Frame();
        var before = _output.InputMethodCaret;

        _plate.StandAt(150, 100, 0, _plate.Place.Turn);
        _overlay.UpdateLayout(400, 300);
        _overlay.FollowCaret();

        Assert.That(_output.InputMethodCaret.X, Is.EqualTo(before.X + 50 * Scale).Within(0.5));
    }

    [Test]
    public void APasswordFieldOfAPlate_TurnsTheOutputsInputMethodOff_UntilItLosesTheFocus()
    {
        Click(110, 147);
        Assume.That(_ui.UIContext.Focus.Focused, Is.SameAs(_password));
        var whileTyped = _output.IsInputMethodEnabled;

        Click(20, 20);

        Assert.Multiple(() =>
        {
            Assert.That(whileTyped, Is.False);
            Assert.That(_output.IsInputMethodEnabled, Is.True, "a click beside the plate turns it back on");
        });
    }

    // At points of the overlay, given to the output in its pixels.
    private void Click(float x, float y)
    {
        var at = new Vector2F(x * Scale, y * Scale);
        _output.Point(new MouseInput
        {
            InputType = InputType.Move, Button = UniverseMouseButton.None, Position = at, Timestamp = 1
        });
        _output.Point(new MouseInput
        {
            InputType = InputType.Down, Button = UniverseMouseButton.Left, Position = at, Timestamp = 2, ClickCount = 1
        });
        _output.Point(new MouseInput
        {
            InputType = InputType.Up, Button = UniverseMouseButton.Left, Position = at, Timestamp = 3
        });
        Frame();
    }

    private void Compose(InputType type, string text, int cursorPosition) =>
        _output.Press(new KeyboardInput { InputType = type, Text = text, CursorPosition = cursorPosition });

    private void Frame()
    {
        _output.Frame();
        _input.ReadInput();
    }
}
