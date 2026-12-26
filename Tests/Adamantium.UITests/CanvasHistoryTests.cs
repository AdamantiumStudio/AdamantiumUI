using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Undo and redo. A step is a BEFORE and an AFTER of the whole drawing, taken by comparison, so nothing new is
/// asked of an item - which is what makes a third-party one undoable without knowing any of this exists.</summary>
public class CanvasHistoryTests
{
    private static InfiniteCanvas Sized(CanvasScene scene, double width = 400, double height = 300)
    {
        var canvas = new InfiniteCanvas { Scene = scene, History = new CanvasHistory() };
        canvas.Measure(new Size<double>(width, height), force: true);
        canvas.Arrange(new Rect(0, 0, width, height));

        return canvas;
    }

    private static ShapeItem Box(double x, double y, double size = 10) =>
        new(CanvasShape.Rectangle, new Rect(x, y, size, size), Brushes.White, 1);

    [Test]
    public void NothingToUndoToBeginWith()
    {
        var canvas = Sized(new CanvasScene());

        Assert.Multiple(() =>
        {
            Assert.That(canvas.History.CanUndo, Is.False);
            Assert.That(canvas.History.CanRedo, Is.False);
            Assert.That(canvas.Undo(), Is.False);
        });
    }

    // What the next undo and redo are of is shown beside their buttons, and follows each step as the buttons do.
    [Test]
    public void WhatIsNext_IsToldWithEveryStep()
    {
        var scene = new CanvasScene();
        var history = new CanvasHistory();
        var told = new HashSet<string>();
        history.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        history.Record(scene, "Route", () => scene.Add(Box(0, 0)));
        history.Undo(scene);

        Assert.That(told, Is.SupersetOf(new[] { nameof(CanvasHistory.NextUndo), nameof(CanvasHistory.NextRedo) }));
        Assert.That(history.NextRedo, Is.EqualTo("Route"));
    }

    // Something taken out comes back - in its own PLACE in paint order, not on top. Order here is what the drawing
    // looks like, so a step put back in the wrong order is a different drawing.
    [Test]
    public void DeletingIsUndoneInPlace()
    {
        var scene = new CanvasScene();
        var under = Box(0, 0);
        var middle = Box(20, 0);
        var over = Box(40, 0);

        foreach (var item in new[] { under, middle, over }) scene.Add(item);

        var canvas = Sized(scene);
        canvas.Select(middle, false);
        canvas.DeleteSelection();

        Assert.That(scene.Items, Is.EqualTo(new ICanvasItem[] { under, over }));

        Assert.That(canvas.Undo(), Is.True);
        Assert.That(scene.Items, Is.EqualTo(new ICanvasItem[] { under, middle, over }),
            "back where it was, not on top");
    }

    // A step is about the whole drawing, so a thing however far out on the plane is in it.
    [Test]
    public void AThingAtTheFarEdgeOfThePlaneIsInAStep()
    {
        var scene = new CanvasScene();
        var far = Box(double.MaxValue / 2, 0);
        var near = Box(0, 0);
        scene.Add(far);
        scene.Add(near);

        var canvas = Sized(scene);
        canvas.Select(near, false);
        canvas.DeleteSelection();
        canvas.Undo();

        Assert.That(scene.Items, Is.EqualTo(new ICanvasItem[] { far, near }));
    }

    [Test]
    public void RedoPutsItBackAgain()
    {
        var scene = new CanvasScene();
        var only = Box(0, 0);
        scene.Add(only);

        var canvas = Sized(scene);
        canvas.Select(only, false);
        canvas.DeleteSelection();
        canvas.Undo();

        Assert.That(canvas.Redo(), Is.True);
        Assert.That(scene.Items, Is.Empty);
    }

    // A step names what it changed - moved, taken away, put in another place in the paint order - and the history names
    // the step it last pushed, undid or redid, so a listener keeping its own copy of the drawing knows what to look at.
    [Test]
    public void AStepNamesWhatItChanged_AndTheHistoryTheStepLastApplied()
    {
        var scene = new CanvasScene();
        var moved = Box(0, 0);
        var still = Box(20, 0);
        var gone = Box(40, 0);
        foreach (var item in new[] { moved, still, gone })
        {
            scene.Add(item);
        }

        var canvas = Sized(scene);

        canvas.BeginEdit("Move");
        moved.Move(new Vector2<double>(5, 0));
        canvas.EndEdit();
        var move = canvas.History.LastStep;
        canvas.Select(gone, false);
        canvas.DeleteSelection();
        var delete = canvas.History.LastStep;
        var pushed = canvas.History.LastChange;
        canvas.Undo();
        var undone = canvas.History.LastStep;
        var undoneChange = canvas.History.LastChange;
        canvas.Redo();
        var redoneChange = canvas.History.LastChange;
        canvas.Undo();
        canvas.History.Record(scene, "Order", () => scene.Reset([gone, moved, still]));
        var order = canvas.History.LastStep;
        canvas.History.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(move?.Targets, Is.EqualTo(new object[] { moved }), "a move named other items");
            Assert.That(delete?.Targets, Is.EqualTo(new object[] { gone }), "a delete named other items");
            Assert.That(undone, Is.SameAs(delete), "the history does not name the step it undid");
            Assert.That(pushed, Is.EqualTo(CanvasHistoryChange.Pushed));
            Assert.That(undoneChange, Is.EqualTo(CanvasHistoryChange.Undone));
            Assert.That(redoneChange, Is.EqualTo(CanvasHistoryChange.Redone));
            Assert.That(order?.Targets, Is.EqualTo(new object[] { gone }),
                "carried to another end of the paint order, the item named every item it passed");
            Assert.That(canvas.History.LastStep, Is.Null, "a cleared history names a step");
            Assert.That(canvas.History.LastChange, Is.EqualTo(CanvasHistoryChange.Cleared));
        });
    }

    // A MOVE is put back by traveling, which is exact - not by being resized into its old box.
    [Test]
    public void AMoveIsUndoneExactly()
    {
        var scene = new CanvasScene();
        var item = Box(100, 100);
        scene.Add(item);

        var canvas = Sized(scene);
        canvas.BeginEdit("Move");
        item.Move(new Vector2<double>(37.5, -12.25));
        canvas.EndEdit();

        Assert.That(canvas.Undo(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Bounds.X, Is.EqualTo(100).Within(1e-9));
            Assert.That(item.Bounds.Y, Is.EqualTo(100).Within(1e-9));
        });
    }

    [Test]
    public void AResizeIsUndone()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        canvas.BeginEdit("Resize");
        item.Resize(new Rect(5, 5, 80, 40));
        canvas.EndEdit();

        canvas.Undo();

        Assert.That(item.Bounds, Is.EqualTo(new Rect(0, 0, 10, 10)));
    }

    // A gesture that changed nothing - a click that only selected - must not fill the history with steps that undo to
    // the same drawing.
    [Test]
    public void AnEditThatChangedNothingIsNotAStep()
    {
        var scene = new CanvasScene();
        scene.Add(Box(0, 0));

        var canvas = Sized(scene);
        canvas.BeginEdit("Nothing");
        canvas.EndEdit();

        Assert.That(canvas.History.CanUndo, Is.False);
    }

    // One step per GESTURE, however many things it touched: dragging ten things across the plane is one thing to take
    // back, not ten.
    [Test]
    public void OneEditIsOneStepHoweverManyThingsItTouched()
    {
        var scene = new CanvasScene();
        var first = Box(0, 0);
        var second = Box(40, 0);
        scene.Add(first);
        scene.Add(second);

        var canvas = Sized(scene);
        canvas.BeginEdit("Drag");
        first.Move(new Vector2<double>(10, 10));
        second.Move(new Vector2<double>(10, 10));
        canvas.EndEdit();

        canvas.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(first.Bounds.X, Is.EqualTo(0).Within(1e-9));
            Assert.That(second.Bounds.X, Is.EqualTo(40).Within(1e-9));
            Assert.That(canvas.History.CanUndo, Is.False, "one step, and it is spent");
        });
    }

    // Opened inside an open one, an edit JOINS it: a tool that wraps its own work must not split a gesture in two.
    [Test]
    public void AnEditInsideAnEditIsTheSameStep()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        canvas.BeginEdit("Outer");
        canvas.BeginEdit("Inner");
        item.Move(new Vector2<double>(10, 0));
        canvas.EndEdit();
        item.Move(new Vector2<double>(10, 0));
        canvas.EndEdit();

        canvas.Undo();

        Assert.That(item.Bounds.X, Is.EqualTo(0).Within(1e-9), "both moves, one step");
    }

    // Grouping is undoable, and undoing it must put the children back where they were in paint order.
    [Test]
    public void GroupingIsUndone()
    {
        var scene = new CanvasScene();
        var under = Box(0, 0);
        var lower = Box(20, 0);
        var upper = Box(40, 0);

        foreach (var item in new[] { under, lower, upper }) scene.Add(item);

        var canvas = Sized(scene);
        canvas.SelectMany([lower, upper], false);
        canvas.GroupSelection();

        Assert.That(scene.Items, Has.Count.EqualTo(2));

        canvas.Undo();

        Assert.That(scene.Items, Is.EqualTo(new ICanvasItem[] { under, lower, upper }));
    }

    // A new step throws away what was undone: the drawing has taken a different turn, and a redo onto it would put back
    // something that no longer follows from anything.
    [Test]
    public void DoingSomethingElseForgetsWhatWasUndone()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        canvas.BeginEdit("First");
        item.Move(new Vector2<double>(10, 0));
        canvas.EndEdit();
        canvas.Undo();

        Assert.That(canvas.History.CanRedo, Is.True);

        canvas.BeginEdit("Second");
        item.Move(new Vector2<double>(0, 10));
        canvas.EndEdit();

        Assert.That(canvas.History.CanRedo, Is.False);
    }

    // A CANVAS REMEMBERS BY ITSELF. Taking the last thing back is part of what an editor IS, so the control brings its
    // own memory and undo works with nothing wired up - an application that had to hand one over got a canvas that
    // could not undo a single stroke until it did.
    [Test]
    public void ACanvasRemembersByItselfAndCanBeToldNotTo()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = new InfiniteCanvas { Scene = scene };
        canvas.Measure(new Size<double>(400, 300), force: true);
        canvas.Arrange(new Rect(0, 0, 400, 300));

        Assert.That(canvas.History, Is.Not.Null, "a canvas with no memory of its own remembers nothing at all");

        canvas.BeginEdit("Move");
        item.Move(new Vector2<double>(10, 0));
        canvas.EndEdit();

        Assert.Multiple(() =>
        {
            Assert.That(canvas.Undo(), Is.True, "the canvas did not remember a move it made itself");
            Assert.That(item.Bounds.X, Is.EqualTo(0).Within(1e-9), "the move was not taken back");
        });

        // ...and TOLD NOT TO, it does not: remembering nothing has to cost nothing, so no snapshot is taken at all.
        canvas.History = null;

        canvas.BeginEdit("Move");
        item.Move(new Vector2<double>(10, 0));
        canvas.EndEdit();

        Assert.Multiple(() =>
        {
            Assert.That(canvas.Undo(), Is.False);
            Assert.That(item.Bounds.X, Is.EqualTo(10).Within(1e-9));
        });
    }

    // A line written in an INSPECTOR changes no bounds at all - a color, a thickness, a corner radius - so the
    // canvas's before-and-after of where things are records nothing. The grid's own step is what covers it, written
    // from the value that was there just before the write.
    [Test]
    public void APropertyWrittenInThePanelIsUndone()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var grid = new PropertyGrid();
        var definition = new NumericDefinition { Header = "Thickness", Binding = new Binding("Thickness") };
        var history = new CanvasHistory();

        var was = grid.ValueOf(item, definition);
        grid.WriteTo(item, definition, 12.0);

        history.Push(new CanvasPropertyStep(grid, definition,
            [(item, was, grid.ValueOf(item, definition))]));

        Assert.That(item.Thickness, Is.EqualTo(12).Within(1e-9));

        history.Undo(scene);
        Assert.That(item.Thickness, Is.EqualTo(1).Within(1e-9), "back to what it was");

        history.Redo(scene);
        Assert.That(item.Thickness, Is.EqualTo(12).Within(1e-9));
    }

    // AN INSPECTOR HANDED TO THE CANVAS does both halves by itself: the plane repaints as the line is written, and the
    // line becomes a step. The connection is made THIS way round because an inspector is a general-purpose control -
    // it must not learn what a scene or a history is, or every inspector in the application would carry them.
    [Test]
    public void AnInspectorGivenToTheCanvasRepaintsAndRecords()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        var grid = Built(item, out var thickness);

        canvas.Inspector = grid;

        var told = 0;
        scene.Changed += (_, _) => told++;

        grid.Write(Row(grid, thickness), 12.0);

        Assert.Multiple(() =>
        {
            Assert.That(item.Thickness, Is.EqualTo(12).Within(1e-9), "the write itself lands");
            Assert.That(told, Is.GreaterThan(0), "the plane was never told what it draws had changed");
            Assert.That(canvas.History.CanUndo, Is.True, "and it did not become a step");
        });

        canvas.UndoCommand.Execute(null);

        Assert.That(item.Thickness, Is.EqualTo(1).Within(1e-9), "back to what it was");
    }

    // ...and a canvas given NO inspector is untouched by one: nothing here is wired by default, and an inspector over
    // something that is not a plane must not need a canvas to work.
    [Test]
    public void ACanvasWithoutAnInspectorRecordsNothingFromOne()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        var grid = Built(item, out var thickness);

        grid.Write(Row(grid, thickness), 12.0);

        Assert.That(item.Thickness, Is.EqualTo(12).Within(1e-9));
        Assert.That(canvas.History.CanUndo, Is.False);
    }

    // A COLOR is written INTO the item's own brush, so the brush held before the write holds the new color after it.
    // Left as it was, that step undid to the color it had just been given - and, being "no change", was not a step at
    // all: nothing to undo, and nobody following the history told the item had changed.
    [Test]
    public void AColorWrittenIntoTheBrushIsUndone_AndRedone_ThroughSeveralEdits()
    {
        var red = Color.FromRgba(255, 0, 0, 255);
        var blue = Color.FromRgba(0, 0, 255, 255);
        var green = Color.FromRgba(0, 160, 0, 255);
        var scene = new CanvasScene();
        var item = new ShapeItem(CanvasShape.Rectangle, new Rect(0, 0, 10, 10), new SolidColorBrush(red), 1);
        scene.Add(item);
        var canvas = Sized(scene);
        var stroke = new SolidColorBrushDefinition { Header = "Stroke", Binding = new Binding("Stroke") };
        var grid = new PropertyGrid { Template = Chrome() };
        var section = new PropertySection { Header = "Shape", Target = item, IsExpanded = true };
        section.Properties.Add(stroke);
        grid.Sections.Add(section);
        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));
        canvas.Inspector = grid;
        var told = 0;
        canvas.History.Changed += (_, _) => told++;

        grid.Write(Row(grid, stroke), blue);
        var first = told;
        grid.Write(Row(grid, stroke), green);

        Color? Held() => (item.Stroke as SolidColorBrush)?.Color;
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.GreaterThan(0), "the color written was not a step");
            Assert.That(Held(), Is.EqualTo(green));
        });

        canvas.Undo();
        Assert.That(Held(), Is.EqualTo(blue), "the second edit did not undo to the first");
        canvas.Undo();
        Assert.That(Held(), Is.EqualTo(red), "the first edit did not undo to the color before it");
        canvas.Redo();
        Assert.That(Held(), Is.EqualTo(blue), "redone, the first edit took the color of the second");
        canvas.Redo();
        Assert.That(Held(), Is.EqualTo(green));
        grid.Write(Row(grid, stroke), red);
        canvas.Undo();
        canvas.Undo();
        Assert.That(Held(), Is.EqualTo(blue), "an edit after a redo changed what the history keeps");
    }

    private static PropertyGrid Built(object target, out NumericDefinition thickness)
    {
        thickness = new NumericDefinition { Header = "Thickness", Binding = new Binding("Thickness") };

        var grid = new PropertyGrid { Template = Chrome() };
        var section = new PropertySection { Header = "Shape", Target = target, IsExpanded = true };

        section.Properties.Add(thickness);
        grid.Sections.Add(section);

        grid.Measure(new Size<double>(400, 400), force: true);
        grid.Arrange(new Rect(0, 0, 400, 400));

        return grid;
    }

    private static Adamantium.UI.Core.Templates.ControlTemplate Chrome() =>
        new(() =>
        {
            var host = new Adamantium.UI.Controls.Panels.StackPanel();
            var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = host };
            result.RegisterName("PART_Sections", host);
            return result;
        });

    private static PropertyRow Row(PropertyGrid grid, PropertyDefinition definition)
    {
        foreach (var section in grid.Sections)
        {
            if (section.Content is not IUIComponent host) continue;

            foreach (var child in host.VisualChildren)
            {
                if (child is PropertyRow row && ReferenceEquals(row.Definition, definition)) return row;
            }
        }

        return null;
    }

    // ...and a line re-typed with the same number in it is not a step: undoing to what it already was is worse than
    // there being nothing to undo.
    [Test]
    public void APropertyWrittenWithTheSameValueIsNotAStep()
    {
        var item = Box(0, 0);
        var grid = new PropertyGrid();
        var definition = new NumericDefinition { Header = "Thickness", Binding = new Binding("Thickness") };
        var history = new CanvasHistory();

        history.Push(new CanvasPropertyStep(grid, definition, [(item, 1.0, 1.0)]));

        Assert.That(history.CanUndo, Is.False);
    }

    // What was selected may have left the drawing: a frame drawn round something the scene no longer holds is a frame
    // round nothing.
    [Test]
    public void RedoingADeleteLetsGoOfWhatWent()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);

        var canvas = Sized(scene);
        canvas.Select(item, false);
        canvas.DeleteSelection();
        canvas.Undo();
        canvas.Select(item, false);
        canvas.Redo();

        Assert.That(canvas.Selection, Is.Empty);
    }

    // THE PLANE LAID OUT ANEW - a document's sheets turned - puts its things down again as new copies elsewhere. The
    // history follows: an undo moves the new copy back to where the old one was, carried along.
    [Test]
    public void AHistoryCarriedToAPlaneLaidOutAnew_UndoesOnTheNewCopies()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);
        var canvas = Sized(scene);
        canvas.History.Record(scene, "Move", () => item.Move(new Vector2<double>(10, 0)));
        var announced = 0;
        canvas.History.Changed += (_, _) => announced++;

        var copy = Box(110, 0);
        scene.Reset([copy]);
        canvas.History.Remap(new ShiftedRemap(new Dictionary<ICanvasItem, ICanvasItem> { [item] = copy },
            new Vector2<double>(100, 0)));
        var change = canvas.History.LastChange;
        canvas.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(CanvasHistoryChange.Remapped), "the carrying over was not told as such");
        });
        Assert.Multiple(() =>
        {
            Assert.That(announced, Is.EqualTo(2), "the carrying over and the undo were not both announced");
            Assert.That(scene.Items, Is.EqualTo(new ICanvasItem[] { copy }), "the undo brought back the old copy");
            Assert.That(copy.Bounds.X, Is.EqualTo(100).Within(1e-9), "not moved back to where the old one was, carried");
        });
    }

    // ...and a step holding something that has no copy now cannot follow: it goes, with everything done before it.
    [Test]
    public void AStepThatCannotFollow_IsForgottenWithEverythingBeforeIt()
    {
        var scene = new CanvasScene();
        var gone = Box(0, 0);
        var remaining = Box(40, 0);
        scene.Add(gone);
        scene.Add(remaining);
        var canvas = Sized(scene);
        canvas.History.Record(scene, "Move gone", () => gone.Move(new Vector2<double>(5, 0)));
        canvas.History.Record(scene, "Take gone", () => scene.Remove(gone));
        canvas.History.Record(scene, "Move remaining", () => remaining.Move(new Vector2<double>(5, 0)));

        canvas.History.Remap(new ShiftedRemap(new Dictionary<ICanvasItem, ICanvasItem> { [remaining] = remaining },
            new Vector2<double>(0, 0)));

        Assert.Multiple(() =>
        {
            Assert.That(canvas.History.NextUndo, Is.EqualTo("Move remaining"));
            Assert.That(canvas.Undo(), Is.True);
            Assert.That(canvas.History.CanUndo, Is.False, "steps holding what has no copy are still there");
            Assert.That(canvas.History.ForgottenSteps, Is.EqualTo(2));
        });
    }

    // Undone to the end is not the drawing as it was at first once the oldest steps are gone: the history says so.
    [Test]
    public void StepsPastTheLimit_AreCountedAsForgotten()
    {
        var scene = new CanvasScene();
        var item = Box(0, 0);
        scene.Add(item);
        var history = new CanvasHistory { Limit = 3 };
        for (var step = 0; step < 5; step++)
        {
            history.Record(scene, "Move", () => item.Move(new Vector2<double>(1, 0)));
        }

        while (history.Undo(scene)) { }

        Assert.That((history.ForgottenSteps, item.Bounds.X), Is.EqualTo((2, 2.0)));

        history.Clear();
        Assert.That(history.ForgottenSteps, Is.Zero);
    }
}
