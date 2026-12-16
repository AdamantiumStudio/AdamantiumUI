using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A control's tip on a plate is the plate's: it waits on the universe's own loop, shows in the plate's plane
/// and goes as the pointer leaves the control.</summary>
[TestFixture]
public class PlateToolTipTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private UIRoot3D _plate;
    private Button _button;
    private TestOutput _output;
    private SceneControlsInput _input;

    [SetUp]
    public void Build()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _button = new Button { Content = "Bright", Width = 100, Height = 40 };
        ToolTipService.SetToolTip(_button, "How bright the light is");
        ToolTipService.SetInitialShowDelay(_button, 1);
        _plate = new UIRoot3D { Content = new StackPanel { Children = { _button } } };
        _overlay = new SceneOverlay { UIContext = _ui.UIContext };
        _overlay.Children.Add(_plate);
        _overlay.UpdateLayout(400, 300);
        _plate.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(_overlay, _output);
    }

    [Test]
    public void AControlsTip_ShowsInItsPlate()
    {
        Point(150, 120, 1);

        var card = WaitForCard();

        Assert.Multiple(() =>
        {
            Assert.That(card, Is.Not.Null, "the tip came up");
            Assert.That(card?.RenderParent, Is.SameAs(_plate), "drawn in the plate's plane");
            Assert.That(PlatesCard()?.Child, Is.SameAs(card), "the plate's own card, not one shared with the windows");
        });
    }

    [Test]
    public void ThePointerLeavingTheControl_TakesItsTipAway()
    {
        Point(150, 120, 1);
        Assume.That(WaitForCard(), Is.Not.Null, "the tip came up");

        Point(20, 20, 2);
        _overlay.LayoutPopups();

        Assert.That(_overlay.PopupRoots.OfType<ToolTip>(), Is.Empty);
    }

    // The card the plate's tips keep: each popup host keeps its own.
    private Popup PlatesCard()
    {
        var tips = typeof(PopupLayer).GetProperty("ToolTips", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(_plate.PopupLayer);
        return (Popup)tips.GetType().GetField("_popup", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(tips);
    }

    // The tip's wait ticks on the universe's loop: its frames run what the timer posted there.
    private ToolTip WaitForCard()
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 2000)
        {
            _ui.UIContext.Dispatcher.Drain();
            _overlay.LayoutPopups();
            if (_overlay.PopupRoots.OfType<ToolTip>().FirstOrDefault() is { } card)
            {
                return card;
            }

            Thread.Sleep(5);
        }

        return null;
    }

    private void Point(float x, float y, uint timestamp)
    {
        _output.Point(new MouseInput
        {
            InputType = InputType.Move, Button = UniverseMouseButton.None, Position = new Vector2F(x, y),
            Timestamp = timestamp
        });
        _output.Frame();
        _input.ReadInput();
    }
}
