using System.Linq;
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

/// <summary>A list on a plate shows where a drop would land, as in a window: the line is the plate's own decoration,
/// drawn in its plane, and goes when the drag ends. A 100 by 60 source at (50, 50) and a 100 by 60 list at (250, 50) of a
/// 400 by 300 view.</summary>
[TestFixture]
public class SceneDropLineTests
{
    private UniverseUI _ui;
    private SceneOverlay _overlay;
    private ListBox _list;
    private UIRoot3D _to;
    private TestOutput _output;
    private SceneControlsInput _input;

    [SetUp]
    public void ShowASourceAndAList()
    {
        _ui = new UniverseUI();
        _ui.BeginFrame();
        var source = new Border { Width = 100, Height = 60, Background = Brushes.Gray };
        DragDrop.SetAllowDrag(source, true);
        DragDrop.SetDragData(source, "apple");
        _list = new ListBox { Width = 100, Height = 60, Background = Brushes.Gray };
        _list.Items.Add("pear");
        _list.Items.Add("plum");
        DragDrop.SetAllowDrop(_list, true);
        DragDrop.SetInsertionCue(_list, DropInsertionCue.Caret);
        var from = new UIRoot3D { Content = source };
        _to = new UIRoot3D { Content = _list };
        _overlay = new SceneOverlay { UIContext = _ui.UIContext, Snapshots = new TestSnapshots() };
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
    public void AListOnAPlate_ShowsTheLine_AsThePlatesDecoration()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));

        Assert.That(DragDrop.GetIsDragOver(_list), Is.True, "the drag is over the list");
        Assert.That(LinesOn(_to), Has.Length.EqualTo(1));
        Assert.That(LinesOn(_to)[0].AdornedElement, Is.SameAs(_list));
    }

    // Decorations go with what they decorate: a turned plate's line is turned with it, not flat on the overlay.
    [Test]
    public void OnATurnedPlate_TheLineIsTurnedWithIt()
    {
        var turn = Matrix4x4.CreateRotationY<double>(double.DegreesToRadians(60)) * Matrix4x4.CreateScale<double>(1, 1, 0.001);
        _to.StandAt(250, 50, 0, turn);

        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(290, 80, 4));

        Assert.That(LinesOn(_to), Has.Length.EqualTo(1));
        Assert.That(LinesOn(_to)[0].RenderParent, Is.SameAs(_list), "drawn through the list, so through the plate's turn");
    }

    [Test]
    public void TheDrop_TakesTheLineAway()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));

        Frame(Release(300, 80, 5));

        Assert.That(LinesOn(_to), Is.Empty);
    }

    [Test]
    public void AwayFromTheList_TheLineGoes()
    {
        Frame(Move(100, 80, 1), Press(100, 80, 2), Move(150, 80, 3), Move(300, 80, 4));

        Frame(Move(200, 250, 5));

        Assert.That(LinesOn(_to), Is.Empty);
    }

    private static DropInsertionIndicator[] LinesOn(UIRoot3D plate) =>
        plate.AdornerLayer.Adorners.OfType<DropInsertionIndicator>().ToArray();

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
