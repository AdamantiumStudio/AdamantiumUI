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
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What a press would drag shows the open hand, and its text selects nothing; a button in it stays a button, and
/// a source with a grip drags only by the grip. A 200-wide source stands at the top of the window: its first 100 the
/// text, the rest a button.</summary>
[TestFixture]
public class DragSourceCursorTests
{
    private Window _window;
    private Border _source;
    private TextBlock _text;
    private Button _button;

    [SetUp]
    public void SetUp()
    {
        _text = new TextBlock { Text = "Apple", Width = 100, Height = 40 };
        _button = new Button { Content = "Go", Width = 100, Height = 40 };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_text);
        row.Children.Add(_button);
        _source = new Border { Child = row, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        DragDrop.SetAllowDrag(_source, true);
        _window = new Window { Width = 300, Height = 300, Content = _source, UIContext = TreeLoop.Context };
        Laid();
    }

    [TearDown]
    public void LetGo()
    {
        Send(RawPointerEventType.Up, new Vector2<double>(250, 250), InputModifiers.None, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(250, 250), InputModifiers.None);
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
    }

    [Test]
    public void TheTextOfASource_ShowsTheOpenHand_NotTheIBeam()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(20, 20), InputModifiers.None);

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
    }

    [Test]
    public void AButtonInASource_StaysAButton()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(150, 20), InputModifiers.None);
        var over = TreeLoop.Context.CursorState.Shown;
        Send(RawPointerEventType.Down, new Vector2<double>(150, 20), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(200, 60), InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Move, new Vector2<double>(250, 120), InputModifiers.LeftMouseButton);

        Assert.Multiple(() =>
        {
            Assert.That(over, Is.Not.EqualTo(Cursors.Grab), "no hand over it");
            Assert.That(TreeLoop.Context.Drag.IsDragging, Is.False, "and its press carries nothing");
        });
    }

    // A cursor the window shows over everything - busy - stays over the sources too.
    [Test]
    public void ACursorFromAbove_IsNotTakenByTheHand()
    {
        _window.Cursor = Cursors.Wait;

        Send(RawPointerEventType.Move, new Vector2<double>(20, 20), InputModifiers.None);

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Wait));
    }

    [Test]
    public void TextNoSourceHolds_ShowsTheIBeam()
    {
        DragDrop.SetAllowDrag(_source, false);

        Send(RawPointerEventType.Move, new Vector2<double>(20, 20), InputModifiers.None);

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.IBeam));
    }

    // A source with a grip drags by the grip only: its text is text again, and the grip shows the hand.
    [Test]
    public void ASourceWithAGrip_DragsOnlyByIt()
    {
        var grip = new DragHandle { Width = 20, Height = 40 };
        ((StackPanel)_source.Child).Children.Insert(0, grip);
        Laid();

        Send(RawPointerEventType.Move, new Vector2<double>(50, 20), InputModifiers.None);
        var overText = TreeLoop.Context.CursorState.Shown;
        Send(RawPointerEventType.Move, new Vector2<double>(10, 20), InputModifiers.None);

        Assert.Multiple(() =>
        {
            Assert.That(overText, Is.EqualTo(Cursors.IBeam));
            Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
        });
    }

    // The pointer stands still over the text while the source stops being one, and while it becomes one again.
    [Test]
    public void ASourceComingOrGoing_UnderAStillPointer_ChangesTheCursor()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(20, 20), InputModifiers.None);

        DragDrop.SetAllowDrag(_source, false);
        var noSource = TreeLoop.Context.CursorState.Shown;
        DragDrop.SetAllowDrag(_source, true);

        Assert.Multiple(() =>
        {
            Assert.That(noSource, Is.EqualTo(Cursors.IBeam));
            Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
        });
    }

    // A grip switched off under a still pointer over the text: the source drags by its whole body again.
    [Test]
    public void AGripSwitchedOff_UnderAStillPointer_GivesTheTextTheHand()
    {
        var grip = new DragHandle { Width = 20, Height = 40 };
        ((StackPanel)_source.Child).Children.Insert(0, grip);
        Laid();
        Send(RawPointerEventType.Move, new Vector2<double>(50, 20), InputModifiers.None);
        var withGrip = TreeLoop.Context.CursorState.Shown;

        grip.IsActive = false;

        Assert.Multiple(() =>
        {
            Assert.That(withGrip, Is.EqualTo(Cursors.IBeam));
            Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
        });
    }

    [Test]
    public void APressOnTheText_CarriesTheSource_AndSelectsNothing()
    {
        Send(RawPointerEventType.Move, new Vector2<double>(10, 20), InputModifiers.None);
        Send(RawPointerEventType.Down, new Vector2<double>(10, 20), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, new Vector2<double>(60, 20), InputModifiers.LeftMouseButton);
        Send(RawPointerEventType.Move, new Vector2<double>(90, 20), InputModifiers.LeftMouseButton);

        Assert.Multiple(() =>
        {
            Assert.That(TreeLoop.Context.Drag.IsDragging, Is.True);
            Assert.That(_text.SelectedText, Is.Empty);
        });
    }

    private void Laid()
    {
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers, MouseButtons changed = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, 0) { ChangedButton = changed });
}
