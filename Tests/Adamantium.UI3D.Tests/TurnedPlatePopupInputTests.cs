using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>What a popup of a plate turned in depth holds is hovered and pressed where it shows: the pointer is found on
/// the plate's plane, as on the plate itself.</summary>
[TestFixture]
public class TurnedPlatePopupInputTests
{
    private UniverseUI _ui;
    private TestOutput _output;
    private SceneControlsInput _input;
    private Button _right;
    private string _clicked;

    [SetUp]
    public void OpenAPopupOnAPlateTurnedAway()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        var left = new Button { Content = "Left", Width = 100, Height = 40 };
        _right = new Button { Content = "Right", Width = 100, Height = 40 };
        left.Click += (_, _) => _clicked = "Left";
        _right.Click += (_, _) => _clicked = "Right";
        var target = new Border { Width = 200, Height = 40 };
        var popup = new Popup
        {
            PlacementTarget = target,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { left, _right } }
        };
        var plate = new UIRoot3D { Content = new StackPanel { Children = { target, popup } } };
        var overlay = new SceneOverlay { UIContext = _ui.UIContext };
        overlay.Children.Add(plate);
        overlay.UpdateLayout(400, 300);
        // Turned 60 degrees about its left edge: a point u across it shows at 100 + u / 2. The popup's buttons stand
        // right below the target, 40 to 80 down the plate.
        var turn = Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) *
                   Matrix4x4.CreateScale<double>(1, 1, 0.001);
        plate.StandAt(100, 100, 0, turn);
        popup.IsOpen = true;
        overlay.LayoutPopups();
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(overlay, _output);
        _clicked = null;
    }

    [Test]
    public void ThePointerWhereTheRightButtonShows_HoversIt()
    {
        Point(InputType.Move, 175, 160, 1);

        Assert.That(_right.IsPointerOver, Is.True);
    }

    [Test]
    public void AClickWhereTheRightButtonShows_ClicksIt_AndIsNotTheGames()
    {
        Point(InputType.Move, 175, 160, 1);
        Point(InputType.Down, 175, 160, 2);
        var taken = _output.Input.IsPointerTaken;
        Point(InputType.Up, 175, 160, 3);

        Assert.Multiple(() =>
        {
            Assert.That(_clicked, Is.EqualTo("Right"));
            Assert.That(taken, Is.True);
        });
    }

    private void Point(InputType type, float x, float y, uint timestamp)
    {
        _output.Point(new MouseInput
        {
            InputType = type, Button = type == InputType.Move ? UniverseMouseButton.None : UniverseMouseButton.Left,
            Position = new Vector2F(x, y), Timestamp = timestamp, ClickCount = type == InputType.Down ? 1 : 0
        });
        _output.Frame();
        _input.ReadInput();
    }
}
