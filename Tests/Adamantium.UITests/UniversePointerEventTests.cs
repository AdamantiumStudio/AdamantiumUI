using System.Linq;
using Adamantium.Core.Events;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Extensions;
using Adamantium.UI.Universes;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;
using UniverseModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;

namespace Adamantium.UITests;

/// <summary>The mouse over the element a universe is shown in reaches the universe's input as events in order, each
/// where it happened, with the modifier keys and the time: a UI shown in the universe reads them as a window would.
/// </summary>
[TestFixture]
public class UniversePointerEventTests
{
    private Window _window;
    private RenderTargetUniverseOutput _output;

    [SetUp]
    public void SetUp()
    {
        // The context is the tests' own: a pointer another left held would carry its events elsewhere.
        TreeLoop.Context.Pointers.MousePointer.Capture(null);

        // The view on the left half, something else on the right.
        var view = new RenderTargetPanel { Background = Brushes.Gray };
        var aside = new Border { Background = Brushes.White };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(aside, 1);
        grid.Children.Add(view);
        grid.Children.Add(aside);
        _window = new Window { UIContext = TreeLoop.Context, Width = 1000, Height = 600, Content = grid };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        var events = new EventAggregator();
        _output = new RenderTargetUniverseOutput(events, new OutputContext(view));
        _output.Input = new InputWormhole(_output, new GamepadHub(new NoGamepadBackend(), events));
    }

    [TearDown]
    public void TearDown()
    {
        Send(RawPointerEventType.Up, new Vector2<double>(100, 100), InputModifiers.None, 99, MouseButtons.Left);
        Send(RawPointerEventType.LeaveWindow, default, InputModifiers.None, 100);
        _output.Dispose();
    }

    [Test]
    public void APressADragAndARelease_ComeInOrder_EachWhereItHappened()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Send(RawPointerEventType.Down, new Vector2<double>(100, 100),
            InputModifiers.LeftShift | InputModifiers.LeftMouseButton, 2, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(150, 120), InputModifiers.LeftMouseButton, 3);
        Send(RawPointerEventType.Up, new Vector2<double>(150, 120), InputModifiers.None, 4, MouseButtons.Left);
        _output.Input.Update(default);

        var events = _output.Input.PointerEvents;
        Assert.Multiple(() =>
        {
            Assert.That(events.Select(e => e.InputType),
                Is.EqualTo(new[] { InputType.Move, InputType.Down, InputType.Move, InputType.Up }));
            Assert.That(events.Select(e => e.Position),
                Is.EqualTo(new Vector2F?[]
                {
                    new Vector2F(100, 100), new Vector2F(100, 100), new Vector2F(150, 120), new Vector2F(150, 120)
                }));
            Assert.That(events.Select(e => e.Timestamp), Is.EqualTo(new uint[] { 1, 2, 3, 4 }));
            Assert.That(events[1].Button, Is.EqualTo(UniverseMouseButton.Left));
            Assert.That(events[1].Modifiers, Is.EqualTo(UniverseModifierKeys.Shift), "Shift held as it was pressed");
            Assert.That(events[0].Button, Is.EqualTo(UniverseMouseButton.None), "a move has no button");
        });
    }

    [Test]
    public void ThePointerGoneElsewhere_LeavesTheUniverse()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Send(RawPointerEventType.Move, new Vector2<double>(800, 100), InputModifiers.None, 2);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Select(e => e.InputType),
            Is.EqualTo(new[] { InputType.Move, InputType.Leave }), "no move over what is beside the view");
        Assert.That(_output.Input.PointerEvents[1].Position, Is.Null);
    }

    // A drag begun in the view goes on outside it: the view holds the pointer, the universe goes on getting where it is.
    [Test]
    public void ThePointerHeldByTheView_DoesNotLeave_AndMovesOnOutside()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Send(RawPointerEventType.Down, new Vector2<double>(100, 100), InputModifiers.LeftMouseButton, 2,
            MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(800, 100), InputModifiers.LeftMouseButton, 3);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Select(e => e.InputType),
            Is.EqualTo(new[] { InputType.Move, InputType.Down, InputType.Move }));
        Assert.That(_output.Input.PointerEvents[2].Position, Is.EqualTo(new Vector2F(800, 100)));
    }

    // Let go outside the view after a drag: the pointer is no longer there, so it leaves.
    [Test]
    public void ADragLetGoOutsideTheView_Leaves()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Send(RawPointerEventType.Down, new Vector2<double>(100, 100), InputModifiers.LeftMouseButton, 2,
            MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(800, 100), InputModifiers.LeftMouseButton, 3);
        Send(RawPointerEventType.Up, new Vector2<double>(800, 100), InputModifiers.None, 4, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(810, 100), InputModifiers.None, 5);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Select(e => e.InputType),
            Is.EqualTo(new[] { InputType.Move, InputType.Down, InputType.Move, InputType.Up, InputType.Leave }));
    }

    // Dragged out of the window and let go there: the window has lost the pointer, so has the view. The view lets go of
    // the pointer before the release reaches the universe, so the leaving comes first - as a window has it too.
    [Test]
    public void ADragLetGoOutsideTheWindow_Leaves()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Send(RawPointerEventType.Down, new Vector2<double>(100, 100), InputModifiers.LeftMouseButton, 2,
            MouseButtons.Left);
        Send(RawPointerEventType.LeaveWindow, default, InputModifiers.LeftMouseButton, 3);
        Send(RawPointerEventType.Up, new Vector2<double>(-50, 100), InputModifiers.None, 4, MouseButtons.Left);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Select(e => e.InputType),
            Is.EqualTo(new[] { InputType.Move, InputType.Down, InputType.Leave, InputType.Up }));
    }

    // Onto an element laid inside the view the pointer leaves the universe, and comes back as it moves off it.
    [Test]
    public void ThePointerOverAChildOfTheView_LeavesTheUniverse_UntilItComesBack()
    {
        var view = (RenderTargetPanel)((Grid)_window.Content).Children[0];
        view.Children.Add(new Border
        {
            Width = 100, Height = 100, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White
        });
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Send(RawPointerEventType.Move, new Vector2<double>(300, 300), InputModifiers.None, 1);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 50), InputModifiers.None, 2);
        Send(RawPointerEventType.Move, new Vector2<double>(60, 50), InputModifiers.None, 3);
        Send(RawPointerEventType.Move, new Vector2<double>(300, 300), InputModifiers.None, 4);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Select(e => (e.InputType, e.Timestamp)),
            Is.EqualTo(new[] { (InputType.Move, 1u), (InputType.Leave, 2u), (InputType.Move, 4u) }),
            "once off, nothing more until it is back");
    }

    // A finger is not the mouse: the mouse's events are the mouse's alone.
    [Test]
    public void AFinger_GivesNoMouseMovesNorLeaving()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(100, 100), InputModifiers.None, 1);
        Touch(RawPointerEventType.Down, new Vector2<double>(200, 200), 2);
        Touch(RawPointerEventType.Move, new Vector2<double>(210, 200), 3);
        Touch(RawPointerEventType.Up, new Vector2<double>(210, 200), 4);
        Touch(RawPointerEventType.LeaveWindow, new Vector2<double>(210, 200), 5);
        _output.Input.Update(default);

        Assert.That(_output.Input.PointerEvents.Where(e => e.InputType is InputType.Move or InputType.Leave)
            .Select(e => e.Timestamp), Is.EqualTo(new uint[] { 1 }));
    }

    private void Touch(RawPointerEventType type, Vector2<double> at, uint timestamp) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, InputModifiers.None, timestamp)
        {
            PointerId = 120,
            PointerType = PointerType.Touch,
            IsPrimary = true
        });

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers, uint timestamp,
        MouseButtons button = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, timestamp)
        {
            ChangedButton = button
        });
}
