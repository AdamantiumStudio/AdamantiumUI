using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A plate turned in depth is found under the pointer where it shows: the point under the pointer on its own
/// plane, not where the screen's plane cuts its space.</summary>
[TestFixture]
public class TurnedPlateInputTests
{
    private UniverseUI _ui;
    private TestOutput _output;
    private SceneControlsInput _input;
    private string _clicked;

    [SetUp]
    public void ShowAPlateTurnedAway()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        var left = new Button { Content = "Left", Width = 100, Height = 40 };
        var right = new Button { Content = "Right", Width = 100, Height = 40 };
        left.Click += (_, _) => _clicked = "Left";
        right.Click += (_, _) => _clicked = "Right";
        var root = new UIRoot3D
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } }
        };
        var overlay = new SceneOverlay { UIContext = _ui.UIContext };
        overlay.Children.Add(root);
        overlay.UpdateLayout(400, 300);
        // Turned 60 degrees about its left edge, as the processor turns one: it shows half as wide - a point u across
        // it stands at 100 + u / 2 on the screen - its depth squeezed as the scene's.
        var turn = Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) *
                   Matrix4x4.CreateScale<double>(1, 1, 0.001);
        root.StandAt(100, 100, 0, turn);
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(overlay, _output);
        _clicked = null;
    }

    [Test]
    public void AClickWhereTheRightButtonShows_ClicksIt()
    {
        Click(175, 120);

        Assert.That(_clicked, Is.EqualTo("Right"));
    }

    [Test]
    public void AClickPastWhereThePlateShows_IsTheGames()
    {
        var taken = Click(240, 120);

        Assert.Multiple(() =>
        {
            Assert.That(_clicked, Is.Null);
            Assert.That(taken, Is.False);
        });
    }

    private bool Click(float x, float y)
    {
        _output.Point(new MouseInput
        {
            InputType = InputType.Move, Button = UniverseMouseButton.None, Position = new Vector2F(x, y), Timestamp = 1
        });
        _output.Point(new MouseInput
        {
            InputType = InputType.Down, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = 2,
            ClickCount = 1
        });
        _output.Frame();
        _input.ReadInput();
        var taken = _output.Input.IsPointerTaken;
        _output.Point(new MouseInput
        {
            InputType = InputType.Up, Button = UniverseMouseButton.Left, Position = new Vector2F(x, y), Timestamp = 3
        });
        _output.Frame();
        _input.ReadInput();
        return taken;
    }
}
