using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls.Adorners;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Media;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>The scene's controls looked into: while picking, the pointer over a plate frames the control under it and a
/// press chooses it, the control never pressed; the one chosen stays framed in its plate.</summary>
[TestFixture]
public class ControlsInspectionTests
{
    private UniverseUI _ui;
    private UIRoot3D _plate;
    private Border _swatch;
    private Button _button;
    private TestOutput _output;
    private SceneControlsInput _input;
    private ControlsInspection _inspection;
    private int _clicks;

    [SetUp]
    public void ShowAPlate()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _swatch = new Border { Width = 100, Height = 40, Background = Brushes.Red };
        _button = new Button { Content = "Open", Width = 100, Height = 40 };
        _button.Click += (_, _) => _clicks++;
        _plate = new UIRoot3D { Content = new StackPanel { Children = { _swatch, _button } } };
        var overlay = new SceneOverlay { UIContext = _ui.UIContext };
        overlay.Children.Add(_plate);
        overlay.UpdateLayout(400, 300);
        // As the processor stands it over its entity: its corner at 100, 100 - the swatch above, the button below.
        _plate.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        _output = new TestOutput();
        _inspection = new ControlsInspection(_ui.Dispatcher);
        _input = new SceneControlsInput(_ui, _inspection);
        _input.Show(overlay, _output);
        _inspection.IsPicking = true;
        _clicks = 0;
    }

    [Test]
    public void ThePointerOverAControl_FramesIt_AndIsNotTheGames()
    {
        var over = Frame(Move(150, 120, 1));
        var hovered = _inspection.Hovered;
        var framed = Framed<HoverAdorner>();
        var beside = Frame(Move(20, 20, 2));

        Assert.Multiple(() =>
        {
            Assert.That(over, Is.True, "no tool hovers what is under the plate");
            Assert.That(hovered, Is.SameAs(_swatch));
            Assert.That(framed, Is.EqualTo(new[] { _swatch }));
            Assert.That(beside, Is.False);
            Assert.That(_inspection.Hovered, Is.Null, "the frame gone once the pointer is off the plate");
            Assert.That(Framed<HoverAdorner>(), Is.Empty);
        });
    }

    [Test]
    public void APressOnAControl_ChoosesIt_AndTellsOfIt_TheControlAndTheGameSeeingNoPress()
    {
        var told = 0;
        _inspection.ChosenChanged += (_, _) => told++;

        var pressed = Frame(Move(150, 160, 1), Press(150, 160, 2));
        var released = Frame(Release(150, 160, 3));

        Assert.Multiple(() =>
        {
            Assert.That(_clicks, Is.Zero, "the button is not clicked");
            Assert.That(new[] { pressed, released }, Is.All.True);
            Assert.That(_output.Input.IsMouseButtonReleased(UniverseMouseButton.Left), Is.False, "the game saw no release");
            Assert.That(_inspection.Chosen, Is.Not.Null);
            Assert.That(IsWithin(_inspection.Chosen, _button), Is.True, "the button or a part of it is chosen");
            Assert.That(told, Is.EqualTo(1));
        });
    }

    [Test]
    public void TheControlChosen_IsFramedInItsPlate_UntilNoneIsChosen()
    {
        _inspection.Choose(_swatch);
        Flush();
        var framed = Framed<SelectionAdorner>();
        _inspection.Choose(null);
        Flush();

        Assert.Multiple(() =>
        {
            Assert.That(framed, Is.EqualTo(new[] { _swatch }));
            Assert.That(Framed<SelectionAdorner>(), Is.Empty);
            Assert.That(_inspection.Chosen, Is.Null);
        });
    }

    [Test]
    public void APressBesideThePlate_StaysTheGames_WhilePicking()
    {
        var pressed = Frame(Move(20, 20, 1), Press(20, 20, 2));

        Assert.Multiple(() =>
        {
            Assert.That(pressed, Is.False);
            Assert.That(_output.Input.IsMouseButtonDown(UniverseMouseButton.Left), Is.True, "the game reads the press");
            Assert.That(_inspection.Chosen, Is.Null);
        });
    }

    [Test]
    public void PickingStopped_TheControlsArePressedAgain_AndTheHoverFrameIsGone()
    {
        Frame(Move(150, 120, 1));
        _inspection.IsPicking = false;
        Frame(Move(150, 160, 2), Press(150, 160, 3));
        Frame(Release(150, 160, 4));

        Assert.Multiple(() =>
        {
            Assert.That(_clicks, Is.EqualTo(1));
            Assert.That(_inspection.Hovered, Is.Null);
            Assert.That(Framed<HoverAdorner>(), Is.Empty);
        });
    }

    [Test]
    public void PickingStopped_TheChosenFrameIsGone_TheChoiceKept_AndFramedAgainOnceItPicks()
    {
        Frame(Move(150, 120, 1), Press(150, 120, 2));
        Frame(Release(150, 120, 3));
        var framed = Framed<SelectionAdorner>();
        _inspection.IsPicking = false;
        Flush();
        var stopped = Framed<SelectionAdorner>();
        _inspection.Choose(_button);
        Flush();
        var chosenStopped = Framed<SelectionAdorner>();
        _inspection.IsPicking = true;
        Flush();

        Assert.Multiple(() =>
        {
            Assert.That(framed, Is.EqualTo(new[] { _swatch }));
            Assert.That(stopped, Is.Empty, "no frame stays once the picking stops");
            Assert.That(chosenStopped, Is.Empty, "a choice made then is not framed");
            Assert.That(_inspection.Chosen, Is.SameAs(_button));
            Assert.That(Framed<SelectionAdorner>(), Is.EqualTo(new[] { _button }));
        });
    }

    // The frame's events read, then the frame the UI runs what they posted in.
    private bool Frame(params MouseInput[] events)
    {
        foreach (var input in events)
        {
            _output.Point(input);
        }

        _output.Frame();
        _input.ReadInput();
        var taken = _output.Input.IsPointerTaken;
        Flush();
        return taken;
    }

    private void Flush()
    {
        _ui.EndFrame();
        _ui.BeginFrame();
    }

    // What the plate's decorations of the kind frame.
    private object[] Framed<TAdorner>() where TAdorner : Adorner =>
        _plate.AdornerLayer.Adorners.OfType<TAdorner>().Select(adorner => (object)adorner.AdornedElement).ToArray();

    private static bool IsWithin(UI.Core.IUIComponent control, UI.Core.IUIComponent ancestor)
    {
        for (var node = control; node != null; node = node.VisualParent)
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }
        }

        return false;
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
