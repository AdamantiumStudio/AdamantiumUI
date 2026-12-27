using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A HUD's controls and backgrounds take the mouse, its empty places leave it to the game.</summary>
[TestFixture]
public class HudMouseTests
{
    private readonly List<Button> _clicked = [];
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private TestOutput _output;
    private SceneControlsInput _input;

    [SetUp]
    public void MakeOutput()
    {
        _clicked.Clear();
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _overlay = new SceneOverlay { UIContext = _ui.UIContext, FillsView = true };
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
    }

    [Test]
    public void AButton_IsClicked()
    {
        Show(new Grid { Children = { ButtonInTheCorner() } });

        var taken = Press(20, 20, UniverseMouseButton.Left);

        Assert.That(taken, Is.True);
        Assert.That(_clicked, Has.Count.EqualTo(1));
    }

    [TestCase(UniverseMouseButton.Left)]
    [TestCase(UniverseMouseButton.Right)]
    public void AnEmptyPlace_LeavesThePressToTheGame(UniverseMouseButton button)
    {
        Show(new Grid { Children = { ButtonInTheCorner() } });

        Assert.That(Press(200, 150, button), Is.False);
    }

    [Test]
    public void APanelWithABackground_TakesThePress()
    {
        Show(new Grid { Background = Brushes.Black });

        Assert.That(Press(200, 150, UniverseMouseButton.Right), Is.True);
    }

    [Test]
    public void ABorderWithABackground_TakesThePress_AndOneWithNoneDoesNot()
    {
        Show(new Border { Background = Brushes.Black });
        var filled = Press(200, 150, UniverseMouseButton.Right);
        _overlay.Children.Clear();
        Show(new Border());

        Assert.That(filled, Is.True);
        Assert.That(Press(200, 150, UniverseMouseButton.Right), Is.False);
    }

    // The HUD of the vehicle driven lies under the game's own.
    [Test]
    public void TheEmptyPlaceOfAHud_LeavesThePressToTheHudUnderIt()
    {
        Show(new Grid { Children = { ButtonInTheCorner() } });
        Show(new Grid());

        Press(20, 20, UniverseMouseButton.Left);

        Assert.That(_clicked, Has.Count.EqualTo(1));
    }

    [Test]
    public void AHudNestedInAnother_IsEmptyWhereItsOwnPlacesAre()
    {
        Show(new ContentControl { Content = new Hud { Content = new Grid { Children = { ButtonInTheCorner() } } } });

        Assert.That(Press(200, 150, UniverseMouseButton.Right), Is.False);
        Assert.That(Press(20, 20, UniverseMouseButton.Left), Is.True);
    }

    private Button ButtonInTheCorner()
    {
        var button = new Button
        {
            Width = 100, Height = 40,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        button.Click += (_, _) => _clicked.Add(button);
        return button;
    }

    private void Show(IUIComponent content)
    {
        _overlay.Children.Add(new Hud { Content = content });
        _overlay.UpdateLayout(400, 300);
        _input.Show(_overlay, _output);
    }

    private bool Press(float x, float y, UniverseMouseButton button)
    {
        _output.Point(At(InputType.Down, x, y, button));
        _output.Frame();
        _input.ReadInput();
        var taken = _output.Input.IsPointerTaken;
        _output.Point(At(InputType.Up, x, y, button));
        _output.Frame();
        _input.ReadInput();
        return taken;
    }

    private static MouseInput At(InputType type, float x, float y, UniverseMouseButton button) => new()
    {
        InputType = type, Button = button, Position = new Vector2F(x, y), ClickCount = type == InputType.Down ? 1 : 0
    };
}
