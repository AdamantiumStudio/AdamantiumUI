using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Rows of a table that lets them be dragged, carried by the mouse in a window: a row pressed and moved carries
/// its record; pressed among the selected, all of theirs. Four rows of a 200-wide table at the top of a 300-high window.
/// </summary>
[TestFixture]
public class TreeDataGridRowDragTests
{
    private Window _window;
    private TreeDataGrid _grid;
    private List<DraggedRecord> _records;

    [SetUp]
    public void SetUp()
    {
        _records = Enumerable.Range(1, 4).Select(i => new DraggedRecord { Name = $"Row {i}" }).ToList();
        _grid = new TreeDataGrid
        {
            Width = 200, Height = 200, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
            SelectionUnit = DataGridSelectionUnit.FullRow, CanUserDragRows = true
        };
        _grid.Columns.Add(new DataGridTextColumn { Binding = new Binding("Name"), Width = new GridLength(200) });
        _grid.Template = new ControlTemplate(() =>
        {
            var presenter = new ItemsPresenter();
            var result = new TemplateResult { RootComponent = presenter };
            result.RegisterName("PART_ItemsPresenter", presenter);
            return result;
        });
        _grid.ItemsSource = _records;
        _window = new Window { Width = 200, Height = 300, Content = _grid, UIContext = TreeLoop.Context };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }
    }

    [TearDown]
    public void TearDown() => Send(RawPointerEventType.Up, new Vector2<double>(0, 0), InputModifiers.None, MouseButtons.Left);

    [Test]
    public void ARowPressedAndMoved_CarriesItsRecord()
    {
        var carried = CarriedByDragFrom(1);

        Assert.That(carried, Is.EqualTo(new object[] { _records[1] }));
    }

    [Test]
    public void ARowPressedAmongTheSelected_CarriesThemAll()
    {
        _grid.SelectedItems = new TrackingCollection<object> { _records[0], _records[2] };

        var carried = CarriedByDragFrom(2);

        Assert.That(carried, Is.EqualTo(new object[] { _records[0], _records[2] }));
    }

    [Test]
    public void ATableThatDoesNotLetRowsBeDragged_CarriesNothing()
    {
        _grid.CanUserDragRows = false;

        var carried = CarriedByDragFrom(1);

        Assert.That(carried, Is.Null);
    }

    // Shift with the press extends the selection: no drag.
    [Test]
    public void AShiftPress_CarriesNothing()
    {
        var carried = CarriedByDragFrom(1, InputModifiers.LeftShift);

        Assert.That(carried, Is.Null);
    }

    // The drag decides the cursor by the rule it presses by: over a row it would carry, the open hand, text in it too.
    [Test]
    public void ARowThatWouldBeDragged_ShowsTheOpenHand()
    {
        Send(RawPointerEventType.Move, MiddleOf(1), InputModifiers.None);

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
    }

    [Test]
    public void ARowOfATableThatDoesNotLetRowsBeDragged_ShowsNoHand()
    {
        _grid.CanUserDragRows = false;

        Send(RawPointerEventType.Move, MiddleOf(1), InputModifiers.None);

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.Not.EqualTo(Cursors.Grab));
    }

    [Test]
    public void RowsLetBeDragged_UnderAStillPointer_GiveTheHand()
    {
        _grid.CanUserDragRows = false;
        Send(RawPointerEventType.Move, MiddleOf(1), InputModifiers.None);

        _grid.CanUserDragRows = true;

        Assert.That(TreeLoop.Context.CursorState.Shown, Is.EqualTo(Cursors.Grab));
    }

    // A view model that says what its row carries is heard over the table's records.
    [Test]
    public void ARowsOwnDragData_IsCarriedInsteadOfItsRecord()
    {
        var row = (DataGridRow)_grid.ItemContainerGenerator.ContainerFromIndex(1);
        DragDrop.SetDragData(row, "its own");
        string carried = null;
        DragDrop.SetDragStartedCommand(row,
            new AdamantiumCommand<object>(arg => carried = ((DragDropEventArgs)arg).Data?.Get<string>()));

        Send(RawPointerEventType.Down, MiddleOf(1), InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, MiddleOf(1) + new Vector2<double>(0, 60), InputModifiers.LeftMouseButton);

        Assert.That(carried, Is.EqualTo("its own"));
    }

    private Vector2<double> MiddleOf(int index)
    {
        var row = (DataGridRow)_grid.ItemContainerGenerator.ContainerFromIndex(index);
        return row.TranslatePoint(new Vector2<double>(row.RenderSize.Width / 2, row.RenderSize.Height / 2), _window);
    }

    // What a press in the middle of the row, then a move well past the threshold, starts carrying - null for no drag.
    private IReadOnlyList<object> CarriedByDragFrom(int index, InputModifiers keys = InputModifiers.None)
    {
        var row = (DataGridRow)_grid.ItemContainerGenerator.ContainerFromIndex(index);
        IReadOnlyList<object> carried = null;
        DragDrop.SetDragStartedCommand(row,
            new AdamantiumCommand<object>(arg => carried = ((DragDropEventArgs)arg).Data?.Get<IReadOnlyList<object>>()));
        var middle = row.TranslatePoint(new Vector2<double>(row.RenderSize.Width / 2, row.RenderSize.Height / 2), _window);

        Send(RawPointerEventType.Down, middle, InputModifiers.LeftMouseButton | keys, MouseButtons.Left);
        Send(RawPointerEventType.Move, middle + new Vector2<double>(0, 60), InputModifiers.LeftMouseButton | keys);
        return carried;
    }

    private void Send(RawPointerEventType type, Vector2<double> at, InputModifiers modifiers, MouseButtons changed = MouseButtons.None) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, modifiers, 0) { ChangedButton = changed });
}
