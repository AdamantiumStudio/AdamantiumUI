using System.Diagnostics;
using System.Threading;
using Adamantium.Core.Collections;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A tree asks for its selected item to be edited on a click on the one item chosen that no second click
/// follows within a double click's time; a key for it is the markup's.</summary>
[TestFixture]
public class TreeViewEditRequestTests
{
    private INativePlatformSettings _previous;

    [SetUp]
    public void SetUp()
    {
        _previous = PlatformSettings.Platform;
        PlatformSettings.Platform = new ShortDoubleClickSettings();
    }

    [TearDown]
    public void TearDown() => PlatformSettings.Platform = _previous;

    private static TreeView Tree(RecordedEditCommand command, out EditRequestNode a, out EditRequestNode b)
    {
        a = new EditRequestNode("a");
        b = new EditRequestNode("b");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(EditRequestNode.Children))
            },
            SelectionMode = TreeViewSelectionMode.Extended,
            ItemsSource = new TrackingCollection<EditRequestNode>([a, b]),
            ItemEditRequestedCommand = command
        };

        // In a window, the keyboard in the tree: a click's request holds only while it stays there.
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 200, Content = tree };
        WindowExtension.UpdateTree(window);
        tree.Focus();
        return tree;
    }

    private static KeyEventArgs Press(TreeView tree, Key key)
    {
        var args = new KeyEventArgs(TreeLoop.Context.Keyboard, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        tree.RaiseEvent(args);
        return args;
    }

    private static TreeRow RowAt(TreeView tree, int index) => (TreeRow)tree.Items[index];

    // Long past the double click's 20 ms: a request the timer was to make has been made.
    private static void WaitOut(RecordedEditCommand command, int count)
    {
        var watch = Stopwatch.StartNew();
        // The tree's timer ticks on its context's loop, which the test runs.
        while (command.Count < count && watch.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(5);
            TreeLoop.Shared.Drain();
        }

        Thread.Sleep(100);
        TreeLoop.Shared.Drain();
    }

    // A key for editing is the markup's KeyBinding: the tree takes none of its own.
    [Test]
    public void F2_IsLeftToTheMarkup()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        Assert.That(Press(tree, Key.F2).Handled, Is.False);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void ACommandThatCannotEdit_IsNotRun()
    {
        var command = new RecordedEditCommand { Allowed = false };
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void AClickOnTheOneChosen_AsksOnceADoubleClicksTimePasses()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        Assert.That(command.Count, Is.Zero, "not before the double click's time");

        WaitOut(command, 1);
        Assert.That(command.Edited, Is.EqualTo(new object[] { a }), "asked once, with the item");
    }

    [Test]
    public void ASecondPressOrAKey_TakesTheRequestBack()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        var waited = tree.DisarmEdit();   // what a press does: the double click's second one, say
        tree.ArmEdit(RowAt(tree, 0));
        Press(tree, Key.DownArrow);

        WaitOut(command, 1);
        Assert.Multiple(() =>
        {
            Assert.That(waited, Is.True, "a press while a request waits is a double click's second: it asks nothing");
            Assert.That(tree.DisarmEdit(), Is.False, "nothing waits once taken back");
            Assert.That(command.Count, Is.Zero);
        });
    }

    [Test]
    public void AnotherItemChosenToo_TakesTheRequestBack()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out var b);
        var chosen = new TrackingCollection<object>();
        tree.SelectedItems = chosen;
        chosen.Add(a);

        tree.ArmEdit(RowAt(tree, 0));
        chosen.Add(b);

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void TheKeyboardGoneElsewhere_TakesTheRequestBack()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        var field = new TextBox();
        var other = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 200, Content = field };
        WindowExtension.UpdateTree(other);
        field.Focus();

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void ARowNoLongerTheOneChosen_IsNotAskedFor()
    {
        var command = new RecordedEditCommand();
        var tree = Tree(command, out var a, out var b);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        tree.SelectedItem = b;

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }
}
