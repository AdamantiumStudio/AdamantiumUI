using System;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Input;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A drag on a plate stays in the scene: it lands on another plate under the pointer, its ghost is drawn over the
/// plates and follows the pointer, Esc cancels it, and the windows' drag is free all the while. Two plates side by side,
/// a 100 by 60 source at (50, 50) and a 100 by 60 target at (250, 50) of a 400 by 300 view.</summary>
[TestFixture]
public class SceneDragTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private Border _source;
    private Border _target;
    private UIRoot3D _to;
    private TestOutput _output;
    private SceneControlsInput _input;
    private object _dropped;
    private TestSnapshots _snapshots;

    [SetUp]
    public void ShowTwoPlates()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _dropped = null;
        _source = new Border { Width = 100, Height = 60, Background = Brushes.Gray };
        DragDrop.SetAllowDrag(_source, true);
        DragDrop.SetDragData(_source, "apple");
        _target = new Border { Width = 100, Height = 60, Background = Brushes.Gray };
        DragDrop.SetAllowDrop(_target, true);
        DragDrop.SetDropCommand(_target, new TestCommand(e => _dropped = ((DragDropEventArgs)e).Data.Get<string>()));
        var from = new UIRoot3D { Content = _source };
        _to = new UIRoot3D { Content = _target };
        _snapshots = new TestSnapshots();
        _overlay = new SceneOverlay { UIContext = _ui.UIContext, Snapshots = _snapshots };
        _overlay.Children.Add(from);
        _overlay.Children.Add(_to);
        _overlay.UpdateLayout(400, 300);
        from.StandAt(50, 50, 0, Matrix4x4<double>.Identity);
        _to.StandAt(250, 50, 0, Matrix4x4<double>.Identity);
        _output = new TestOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(_overlay, _output);
    }

    [TearDown]
    public void LetGo() => Frame(Release(0, 0, 99));

    [Test]
    public void APlatesElement_DroppedOnAnotherPlate_LandsThere()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));
        Assume.That(DragDrop.GetIsDragOver(_target), Is.True, "the target under the pointer hears the drag");

        Frame(Release(300, 80, 5));

        Assert.Multiple(() =>
        {
            Assert.That(_dropped, Is.EqualTo("apple"));
            Assert.That(DragDrop.GetIsDragOver(_target), Is.False, "nothing is over it any more");
        });
    }

    // The cursor says what a drop would do: a move over the target, nothing off it - shown by the scene's output.
    [Test]
    public void TheCursor_SaysWhetherTheDropWouldLand()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));
        var onItsOwnPlate = _output.Cursor;
        Frame(Move(200, 250, 4));
        var offThePlates = _output.Cursor;
        Frame(Move(300, 80, 5));

        Assert.Multiple(() =>
        {
            Assert.That(onItsOwnPlate, Is.EqualTo(OutputCursor.No));
            Assert.That(offThePlates, Is.EqualTo(OutputCursor.No));
            Assert.That(_output.Cursor, Is.EqualTo(OutputCursor.DragMove));
        });
    }

    // In an application the desktop has a mouse of its own, far from the camera's view: the drag goes by the scene's.
    [Test]
    public void TheDesktopsMouse_SaysNothingOfWhereTheDragIsOnThePlates()
    {
        var before = Mouse.Platform;
        Mouse.Platform = new DesktopMouse { Position = new PixelPoint(3000, 2000) };
        try
        {
            Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));
            Frame(Release(300, 80, 5));
        }
        finally
        {
            Mouse.Platform = before;
        }

        Assert.That(_dropped, Is.EqualTo("apple"));
    }

    // Turned 60 degrees about its left edge, the target shows half as wide - from 250 to 300 - as the processor turns one.
    [TestCase(290, "apple")]
    [TestCase(330, null)]
    public void ADropOnATurnedPlate_LandsWhereItShows(float x, string landed)
    {
        _to.StandAt(250, 50, 0, Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) *
                                Matrix4x4.CreateScale<double>(1, 1, 0.001));

        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(x, 80, 4));
        Frame(Release(x, 80, 5));

        Assert.That(_dropped, Is.EqualTo(landed));
    }

    [Test]
    public void TheGhost_IsDrawnOverThePlates_AndFollowsThePointer()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));
        var first = Ghost()?.Place.TranslateX;
        Frame(Move(220, 120, 4));
        var ghost = Ghost();

        Assert.Multiple(() =>
        {
            Assert.That(ghost, Is.Not.Null, "a plate of its own shows the ghost");
            Assert.That(ghost?.IsHitTestVisible, Is.False, "the pointer finds what is under it");
            Assert.That(ghost?.ZIndex, Is.EqualTo(int.MaxValue), "drawn over every plate");
            Assert.That(ghost?.Place.TranslateX, Is.GreaterThan(first), "it went after the pointer");
        });
    }

    // The ghost is the dragged element's picture, taken by the overlay's own renderer, as big as the element.
    [Test]
    public void TheGhost_IsThePictureOfTheDragged_AsBigAsItIs()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));

        var picture = Ghost()?.Content as Image;
        Assert.Multiple(() =>
        {
            Assert.That(_snapshots.Taken, Is.EqualTo(1), "taken by the overlay's renderer");
            Assert.That(picture?.Width, Is.EqualTo(100));
            Assert.That(picture?.Height, Is.EqualTo(60));
        });
    }

    // At two of the camera's pixels to a point the drag finds its target where the plates show, and its ghost - a picture
    // of twice as many pixels - is as big as the element, its corner past the pointer by the ghost's offset in pixels.
    [Test]
    public void AtTwoPixelsAPoint_TheDropLands_AndTheGhostKeepsItsSize()
    {
        _overlay.RenderScale = 2;

        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));
        var ghost = Ghost();
        var picture = ghost?.Content as Image;
        var corner = ghost?.Place.TranslateX;
        Frame(Release(300, 80, 5));

        Assert.Multiple(() =>
        {
            Assert.That(_dropped, Is.EqualTo("apple"));
            Assert.That(picture?.Width, Is.EqualTo(100));
            Assert.That(corner, Is.EqualTo(300 + DragDropOptions.GhostCursorOffset / 2.0).Within(0.5));
        });
    }

    [Test]
    public void TheDropEnded_TakesTheGhostAway()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));
        Assume.That(Ghost(), Is.Not.Null);

        Frame(Release(150, 80, 4));

        Assert.That(Ghost(), Is.Null);
    }

    [Test]
    public void Escape_CancelsTheDrag_AndNothingLands_ThoughNothingOfThePlatesHasTheFocus()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));
        _output.Press(new KeyboardInput { Key = Keys.Escape, InputType = InputType.Down, Timestamp = 5 });
        Frame();
        Assume.That(Ghost(), Is.Null, "Esc took the ghost away");
        Frame(Release(300, 80, 6));

        Assert.Multiple(() =>
        {
            Assert.That(_dropped, Is.Null);
            Assert.That(Ghost(), Is.Null);
        });
    }

    [Test]
    public void ADragInTheScene_LeavesTheWindowsFreeToDragTheirOwn()
    {
        var inAWindow = new Border
        {
            Width = 100, Height = 40,
            UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession())
        };

        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));
        Assume.That(Ghost(), Is.Not.Null, "the scene's drag is in flight");

        Assert.That(DragDrop.DoDragDrop(inAWindow, "pear"), Is.True);
    }

    // The overlay's ghost plate: the one the pointer passes through.
    private UIRoot3D Ghost() => _overlay.Children.OfType<UIRoot3D>().FirstOrDefault(plate => !plate.IsHitTestVisible);

    private void Frame(params MouseInput[] events)
    {
        foreach (var e in events)
        {
            _output.Point(e);
        }

        _output.Frame();
        _input.ReadInput();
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
