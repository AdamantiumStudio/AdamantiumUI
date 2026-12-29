using System;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A mouse press on a drag source, until the drag starts: a quick stroke that leaves the source before it
/// crosses the threshold still carries it, unless something else took the mouse for it, and a press released somewhere
/// the source did not hear drags nothing afterwards. Two 100-square pads stand side by side at the top of a 300-high
/// window; the first is the source.</summary>
[TestFixture]
public class DragDropPressTests
{
    private Window _window;
    private Border[] _pads;
    private int _started;
    private int _completed;

    [SetUp]
    public void SetUp()
    {
        _pads = [Pad(), Pad()];
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        row.Children.Add(_pads[0]);
        row.Children.Add(_pads[1]);
        _window = new Window { Width = 200, Height = 300, Content = row, UIContext = TreeLoop.Context };
        TextBlock.SetIsTextSelectionEnabled(_window, true);
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        _started = 0;
        _completed = 0;
        DragDrop.SetAllowDrag(_pads[0], true);
        DragDrop.SetDragStartedCommand(_pads[0], new TestCommand(_ => _started++));
        DragDrop.SetDragCompletedCommand(_pads[0], new TestCommand(_ => _completed++));
    }

    [Test]
    public void AStrokeThatLeavesTheSourceBeforeTheThreshold_StillCarriesIt()
    {
        Send(RawPointerEventType.Down, new Vector2<double>(50, 50), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 150), InputModifiers.LeftMouseButton);
        Assert.That(_started, Is.EqualTo(1), "the first move heard is already off the source, and past the threshold");

        Send(RawPointerEventType.Up, new Vector2<double>(50, 150), InputModifiers.None, MouseButtons.Left);
        Assert.That(_completed, Is.EqualTo(1));
    }

    [Test]
    public void APressReleasedOffTheSource_DragsNothingAfterwards()
    {
        Send(RawPointerEventType.Down, new Vector2<double>(98, 50), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Up, new Vector2<double>(102, 50), InputModifiers.None, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 50), InputModifiers.None);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 150), InputModifiers.None);
        Send(RawPointerEventType.Down, new Vector2<double>(150, 50), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Up, new Vector2<double>(150, 50), InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(_started, Is.Zero, "nothing is held, so nothing is carried");
            Assert.That(_completed, Is.Zero, "and the next click drops nothing");
        });
    }

    [Test]
    public void AStrokeSomethingElseTookTheMouseFor_CarriesNothing()
    {
        Send(RawPointerEventType.Down, new Vector2<double>(50, 50), InputModifiers.LeftMouseButton, MouseButtons.Left);
        TreeLoop.Context.Pointers.MousePointer.Capture(_pads[1]);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 150), InputModifiers.LeftMouseButton);

        Assert.That(_started, Is.Zero, "what took the mouse - a scroll area panning - has the stroke");

        Send(RawPointerEventType.Up, new Vector2<double>(50, 150), InputModifiers.None, MouseButtons.Left);
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Send(RawPointerEventType.Move, new Vector2<double>(50, 50), InputModifiers.None);
    }

    // A button lets go of the pointer as it is released: what it carries is dropped all the same, and it is not clicked.
    [Test]
    public void AButton_DropsWhatItCarries()
    {
        var clicked = 0;
        var letGo = false;
        var carriedToTheEnd = false;
        var button = new Button { Width = 100, Height = 100 };
        button.Click += (_, _) => clicked++;
        DragDrop.SetAllowDrag(_pads[0], false);
        DragDrop.SetAllowDrag(button, true);
        // Heard after the drag hears of it: a drag given up as the pointer is let go is over before this.
        DragDrop.SetDragStartedCommand(button, new TestCommand(_ =>
            button.AddHandler(PointerEvents.PointerCaptureLostEvent, new PointerEventHandler((_, _) => letGo = true))));
        DragDrop.SetDragCompletedCommand(button, new TestCommand(_ => carriedToTheEnd = letGo));
        _pads[0].Child = button;
        for (var i = 0; i < 3; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        Send(RawPointerEventType.Down, new Vector2<double>(50, 50), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.SameAs(button), "the button is pressed");
        Send(RawPointerEventType.Move, new Vector2<double>(70, 50), InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Move, new Vector2<double>(150, 50), InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Up, new Vector2<double>(150, 50), InputModifiers.None, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(carriedToTheEnd, Is.True);
            Assert.That(clicked, Is.Zero);
        });
    }

    // Text on what is dragged is picked up with it: a double click selects no word there and takes no keyboard - on the
    // pad beside it, which drags nothing, it does.
    [Test]
    public void TextOnADragSource_DoesNotSelect_OrTakeTheKeyboard()
    {
        var onSource = new TextBlock { Text = "Moon", VerticalAlignment = VerticalAlignment.Center };
        var beside = new TextBlock { Text = "Mars", VerticalAlignment = VerticalAlignment.Center };
        _pads[0].Child = onSource;
        _pads[1].Child = beside;
        for (var i = 0; i < 3; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        DoubleClick(new Vector2<double>(10, 50));
        DoubleClick(new Vector2<double>(110, 50));

        Assert.Multiple(() =>
        {
            Assert.That(onSource.SelectedText, Is.Empty);
            Assert.That(onSource.IsKeyboardFocused, Is.False);
            Assert.That(beside.SelectedText, Is.EqualTo("Mars"), "text where nothing drags still selects");
        });
    }

    private void DoubleClick(Vector2<double> at)
    {
        for (var click = 0; click < 2; click++)
        {
            Send(RawPointerEventType.Down, at, InputModifiers.LeftMouseButton, MouseButtons.Left);
            Send(RawPointerEventType.Up, at, InputModifiers.None, MouseButtons.Left);
        }
    }

    private static Border Pad() =>
        new() { Width = 100, Height = 100, Background = Adamantium.UI.Core.Media.Brushes.Gray };

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers, MouseButtons changed = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, 0) { ChangedButton = changed });

    private sealed class TestCommand(Action<object> run) : ICommand
    {
        public bool CanExecute(object parameter = null) => true;
        public void Execute(object parameter = null) => run(parameter);
        public event EventHandler CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
