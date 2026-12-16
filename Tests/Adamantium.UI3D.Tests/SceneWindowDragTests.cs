using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Input;
using NUnit.Framework;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D.Tests;

/// <summary>A scene shown in a window's panel of this process trades drags with the window: one leaving a plate goes on in
/// the window, one of the window over the panel goes on among the plates. A 100 by 60 source at (50, 50) and a 100 by 60
/// list at (250, 50) of a 400 by 300 view.</summary>
[TestFixture]
public class SceneWindowDragTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private Border _source;
    private ListBox _list;
    private BridgedOutput _output;
    private SceneControlsInput _input;
    private DragDropEffects _completedWith;
    private int _completions;
    private object _dropped;

    [SetUp]
    public void ShowASourceAndAList()
    {
        _completions = 0;
        _completedWith = DragDropEffects.None;
        _dropped = null;
        _ui = new UniverseUI();
        _ui.BeginFrame();
        _source = new Border { Width = 100, Height = 60, Background = Brushes.Gray };
        DragDrop.SetAllowDrag(_source, true);
        DragDrop.SetDragData(_source, "apple");
        _source.AddHandler(DragDropEvents.DragCompletedEvent, (DragDropEventHandler)((_, e) =>
        {
            _completions++;
            _completedWith = e.Effects;
        }), true);
        _list = new ListBox { Width = 100, Height = 60, Background = Brushes.Gray };
        _list.Items.Add("pear");
        DragDrop.SetAllowDrop(_list, true);
        _list.AddHandler(DragDropEvents.DropEvent, (DragDropEventHandler)((_, e) => _dropped = e.Data.Get<object>()), true);
        var from = new UIRoot3D { Content = _source };
        var to = new UIRoot3D { Content = _list };
        _overlay = new SceneOverlay { UIContext = _ui.UIContext, Snapshots = new TestSnapshots() };
        _overlay.Children.Add(from);
        _overlay.Children.Add(to);
        _overlay.UpdateLayout(400, 300);
        from.StandAt(50, 50, 0, Matrix4x4<double>.Identity);
        to.StandAt(250, 50, 0, Matrix4x4<double>.Identity);
        _output = new BridgedOutput();
        _input = new SceneControlsInput(_ui, new ControlsInspection(_ui.Dispatcher));
        _input.Show(_overlay, _output);
    }

    [TearDown]
    public void LetGo() => Frame(Release(0, 0, 99));

    [Test]
    public void ShownInAWindow_TheSceneIsReachedThroughThePanel()
    {
        Assert.That(_output.Root, Is.SameAs(_overlay));
    }

    [Test]
    public void ADragLeavingTheScene_GoesOnInTheWindow_WithItsDataAndPicture()
    {
        LiftAndLeaveTheScene();

        Assert.That(_output.CarriedOnCount, Is.EqualTo(1));
        Assert.That(_output.CarriedData.Get<object>(), Is.EqualTo("apple"));
        Assert.That(_output.CarriedPicture.Width * _output.CarriedPicture.Height, Is.GreaterThan(0));
        Assert.That(_completions, Is.Zero, "the source waits to hear how the window ends it");
    }

    [Test]
    public void TheWindowsEnd_IsTheSourcesEnd()
    {
        LiftAndLeaveTheScene();

        _output.EndCarriedDrag(DragDropEffects.Move);
        Frame();

        Assert.That((_completions, _completedWith), Is.EqualTo((1, DragDropEffects.Move)));
    }

    [Test]
    public void ADragOfTheWindow_DropsOnAPlatesList()
    {
        var package = new DataPackage("plum");

        _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(300, 80), DragDropEffects.Move);
        Frame();
        var settled = _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(301, 80), DragDropEffects.Move);
        Frame();
        _ui.UIContext.Drag.Drop(_overlay, package, new PixelPoint(301, 80), DragDropEffects.Move);
        Frame();

        Assert.That(settled, Is.EqualTo(DragDropEffects.Move), "the window is told the scene takes it");
        Assert.That(_dropped, Is.EqualTo("plum"));
    }

    [Test]
    public void BroughtBackAndDropped_OnAPlate_TheSourceHearsOnce()
    {
        LiftAndLeaveTheScene();
        var carried = _output.CarriedData;

        _ui.UIContext.Drag.DragOver(_overlay, carried, new PixelPoint(300, 80), DragDropEffects.Move);
        Frame();
        // As the window's release sends them: the source's end first, then the drop, then the leave.
        _ui.UIContext.Drag.DragOver(_overlay, carried, new PixelPoint(300, 80), DragDropEffects.Move);
        _output.EndCarriedDrag(DragDropEffects.Move);
        _ui.UIContext.Drag.Drop(_overlay, carried, new PixelPoint(300, 80), DragDropEffects.Move);
        _ui.UIContext.Drag.DragLeave(_overlay);
        Frame();

        Assert.That(_dropped, Is.EqualTo("apple"));
        Assert.That((_completions, _completedWith), Is.EqualTo((1, DragDropEffects.Move)));
    }

    // As the window sends them at a release over the panel: its drag-over asked once more, the drop, then the leave.
    [Test]
    public void AWindowsDropOnAPlatesList_ClosesTheGap()
    {
        var package = new DataPackage("plum");
        _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(300, 80), DragDropEffects.Move);
        Frame();
        Assert.That(GapOfTheList, Is.GreaterThanOrEqualTo(0), "the gap opens");

        _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(300, 80), DragDropEffects.Move);
        _ui.UIContext.Drag.Drop(_overlay, package, new PixelPoint(300, 80), DragDropEffects.Move);
        _ui.UIContext.Drag.DragLeave(_overlay);
        Frame();

        Assert.That(GapOfTheList, Is.EqualTo(-1));
    }

    // Released elsewhere in the window: the panel hears only that the drag left.
    [Test]
    public void AWindowsDragLeavingThePanel_ClosesTheGap()
    {
        var package = new DataPackage("plum");
        _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(300, 80), DragDropEffects.Move);
        Frame();
        _ui.UIContext.Drag.DragOver(_overlay, package, new PixelPoint(301, 80), DragDropEffects.Move);
        _ui.UIContext.Drag.DragLeave(_overlay);
        Frame();

        Assert.That(GapOfTheList, Is.EqualTo(-1));
    }

    private int GapOfTheList => ((Adamantium.UI.Controls.Panels.VirtualizingPanel)_list.ItemsHostPanel).DropGapIndex;

    [Test]
    public void ADragOverTheScene_StaysInIt()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(200, 250, 4));

        Assert.That(_output.CarriedOnCount, Is.Zero);
    }

    // Lifts the source and moves over the window's controls drawn above the scene, inside the scene's bounds.
    private void LiftAndLeaveTheScene()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3));
        _output.IsPointerOverRoot = false;
        Frame(Move(200, 250, 4));
    }

    private void Frame(params MouseInput[] events)
    {
        foreach (var e in events)
        {
            _output.Point(e);
        }

        _output.Frame();
        _input.ReadInput();
        _ui.UIContext.Dispatcher.Drain();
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
