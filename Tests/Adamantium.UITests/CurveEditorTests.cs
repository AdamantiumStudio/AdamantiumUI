using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A curve's points dragged up and down and moved by the arrows, and the curve between them. Its points lie 50
/// apart, a value of one 100 high.</summary>
[TestFixture]
public class CurveEditorTests
{
    private const double Inset = 7;

    private Window _window;
    private CurveEditor _curve;
    private int _changes;
    private int _ends;

    [SetUp]
    public void SetUp()
    {
        _curve = new CurveEditor
        {
            Width = 200 + 2 * Inset, Height = 100 + 2 * Inset, Values = [0, 0.5, 1, 0.5, 0], Step = 0.05,
            Focusable = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        _changes = 0;
        _ends = 0;
        _curve.ValuesChanged += OnChanged;
        _curve.InteractionEnded += OnEnded;
        _window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = _curve };
        for (var i = 0; i < 5; i++)
            WindowExtension.UpdateTree(_window);
    }

    [TearDown]
    public void TearDown()
    {
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        TreeLoop.Context.CursorState.Override = null;
    }

    [Test]
    public void APointDragged_TakesTheValueUnderThePointer_AndIsSettledOnceLetGo()
    {
        var before = _curve.Values;

        Send(RawPointerEventType.Down, 50, 50, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, 60, 28, InputModifiers.LeftMouseButton);
        var dragged = (_curve.IsInteracting, _ends);
        Send(RawPointerEventType.Up, 60, 28, InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(_curve.Values, Is.EqualTo(new[] { 0, 0.7, 1, 0.5, 0 }));
            Assert.That(before, Is.EqualTo(new[] { 0, 0.5, 1, 0.5, 0 }), "the values there were are not written into");
            Assert.That(dragged, Is.EqualTo((true, 0)));
            Assert.That((_curve.IsInteracting, _changes, _ends), Is.EqualTo((false, 1, 1)));
        });
    }

    [Test]
    public void TakenOffTheScreen_WhileDragged_ItIsSettled_AndHoldsThePointerNoMore()
    {
        Send(RawPointerEventType.Down, 50, 50, InputModifiers.LeftMouseButton, MouseButtons.Left);
        _window.Content = null;
        for (var i = 0; i < 5; i++)
            WindowExtension.UpdateTree(_window);

        Assert.Multiple(() =>
        {
            Assert.That((_curve.IsInteracting, _ends), Is.EqualTo((false, 1)));
            Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null);
        });
    }

    [Test]
    public void DraggedPastTheEdge_APointStopsAtIt()
    {
        Send(RawPointerEventType.Down, 50, 50, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, 50, -90, InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Up, 50, -90, InputModifiers.None, MouseButtons.Left);

        Assert.That(_curve.Values[1], Is.EqualTo(1));
    }

    [Test]
    public void TheArrows_ChooseAPoint_AndMoveIt()
    {
        Press(Key.RightArrow);
        Press(Key.RightArrow);
        Press(Key.UpArrow);
        Press(Key.DownArrow, InputModifiers.LeftShift);

        Assert.Multiple(() =>
        {
            Assert.That(_curve.ChosenPoint, Is.EqualTo(1));
            Assert.That(_curve.Values[1], Is.EqualTo(0.05).Within(1e-9));
        });
    }

    [Test]
    public void TheCurve_GoesThroughItsValues_AndNeverPastThem()
    {
        _curve.Values = [0, 1, 1, 0.2, 0.3];

        Assert.Multiple(() =>
        {
            for (var i = 0; i < 5; i++)
                Assert.That(_curve.ValueAt(i / 4.0), Is.EqualTo(_curve.Values[i]).Within(1e-9));
            for (var along = 0.0; along <= 1; along += 0.01)
                Assert.That(_curve.ValueAt(along), Is.InRange(0, 1));
            Assert.That(_curve.ValueAt(0.375), Is.EqualTo(1).Within(1e-9), "level between two alike");
        });
    }

    [Test]
    public void FewerValues_LeaveNoPointChosenThatIsNotThere()
    {
        _curve.ChosenPoint = 4;

        _curve.Values = [0.5];

        Assert.That((_curve.ChosenPoint, _curve.ValueAt(0.7)), Is.EqualTo((-1, 0.5)));
    }

    [Test]
    public void Automation_ReadsAndSetsTheValues()
    {
        var peer = new CurveEditorAutomationPeer(_curve);
        var read = peer.Value;
        peer.SetValue("1 0.75 0.5 0.25 0");

        Assert.Multiple(() =>
        {
            Assert.That(read, Is.EqualTo("0 0.5 1 0.5 0"));
            Assert.That(_curve.Values, Is.EqualTo(new[] { 1, 0.75, 0.5, 0.25, 0 }));
            Assert.That(() => peer.SetValue("1 2"), Throws.TypeOf<FormatException>());
            Assert.That(() => peer.SetValue("1 2 0 0 0"), Throws.TypeOf<FormatException>());
        });
    }

    private void OnChanged(object sender, EventArgs e) => _changes++;

    private void OnEnded(object sender, EventArgs e) => _ends++;

    // At a place on the curve's field, from its upper left.
    private void Send(RawPointerEventType type, double x, double y, InputModifiers modifiers,
        MouseButtons changed = MouseButtons.None) => TreeLoop.Context.Pointers.ProcessEvent(
        new RawPointerEventArgs(type, _window, new Vector2<double>(x + Inset, y + Inset), modifiers, 0)
        {
            ChangedButton = changed
        });

    private void Press(Key key, InputModifiers modifiers = InputModifiers.None) => _curve.RaiseEvent(
        new KeyEventArgs(TreeLoop.Context.Keyboard, key, modifiers, 0) { RoutedEvent = Keyboard.KeyDownEvent });
}
