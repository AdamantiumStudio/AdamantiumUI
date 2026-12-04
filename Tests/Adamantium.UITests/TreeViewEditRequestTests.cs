using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Adamantium.Core.Collections;
using Adamantium.Core.Commands;
using Adamantium.Mathematics;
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

/// <summary>A tree asks for its selected item to be edited on F2, and on a click on the one item chosen that no second
/// click follows within a double click's time.</summary>
[TestFixture]
public class TreeViewEditRequestTests
{
    private sealed class Node
    {
        public Node(string name) => Name = name;

        public string Name { get; }
        public TrackingCollection<Node> Children { get; } = [];
        public override string ToString() => Name;
    }

    private sealed class Settings : INativePlatformSettings
    {
        public uint DoubleClickTime => 20;

        public Size<double> DoubleClickSize => new(4, 4);

        public Size<double> DragThreshold => new(4, 4);

        public uint HoverTime => 400;

        public uint KeyRepeatDelay => 500;

        public uint KeyRepeatInterval => 33;
    }

    private sealed class EditCommand : ICommand
    {
        public readonly List<object> Edited = [];
        public bool Allowed = true;

        public event EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter = null) => Allowed;

        public void RaiseCanExecuteChanged()
        {
        }

        public void Execute(object parameter = null)
        {
            lock (Edited)
            {
                Edited.Add(parameter);
            }
        }

        public int Count
        {
            get
            {
                lock (Edited)
                {
                    return Edited.Count;
                }
            }
        }
    }

    private INativePlatformSettings _previous;

    [SetUp]
    public void SetUp()
    {
        _previous = PlatformSettings.Platform;
        PlatformSettings.Platform = new Settings();
    }

    [TearDown]
    public void TearDown() => PlatformSettings.Platform = _previous;

    private static TreeView Tree(EditCommand command, out Node a, out Node b)
    {
        a = new Node("a");
        b = new Node("b");
        var tree = new TreeView
        {
            ItemTemplate = new HierarchicalDataTemplate(() => new TemplateResult { RootComponent = new Border() })
            {
                ItemsSource = new Binding(nameof(Node.Children))
            },
            SelectionMode = TreeViewSelectionMode.Extended,
            ItemsSource = new TrackingCollection<Node>([a, b]),
            ItemEditRequestedCommand = command
        };

        // In a window, the keyboard in the tree: a click's request holds only while it stays there.
        var window = new Window { Width = 200, Height = 200, Content = tree };
        WindowExtension.UpdateTree(window);
        tree.Focus();
        return tree;
    }

    private static KeyEventArgs Press(TreeView tree, Key key)
    {
        var args = new KeyEventArgs(KeyboardDevice.CurrentDevice, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        tree.RaiseEvent(args);
        return args;
    }

    private static TreeRow RowAt(TreeView tree, int index) => (TreeRow)tree.Items[index];

    // Long past the double click's 20 ms: a request the timer was to make has been made.
    private static void WaitOut(EditCommand command, int count)
    {
        var watch = Stopwatch.StartNew();
        while (command.Count < count && watch.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(5);
        }

        Thread.Sleep(100);
    }

    [Test]
    public void F2_AsksForTheSelectedItem_AndIsLeftAloneWhenNothingTakesIt()
    {
        var command = new EditCommand();
        var tree = Tree(command, out var a, out _);

        Assert.That(Press(tree, Key.F2).Handled, Is.False, "nothing selected: F2 is left to others");
        Assert.That(command.Edited, Is.Empty);

        tree.SelectedItem = a;
        Assert.That(Press(tree, Key.F2).Handled, Is.True);
        Assert.That(command.Edited, Is.EqualTo(new object[] { a }));

        command.Allowed = false;
        Assert.That(Press(tree, Key.F2).Handled, Is.False, "a command that cannot edit leaves F2 to others");
        Assert.That(command.Edited, Has.Count.EqualTo(1));
    }

    [Test]
    public void AClickOnTheOneChosen_AsksOnceADoubleClicksTimePasses()
    {
        var command = new EditCommand();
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
        var command = new EditCommand();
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
    public void SeveralChosen_F2AsksNothing()
    {
        var command = new EditCommand();
        var tree = Tree(command, out var a, out var b);
        var chosen = new TrackingCollection<object>();
        tree.SelectedItems = chosen;
        chosen.Add(a);
        chosen.Add(b);

        Assert.That(Press(tree, Key.F2).Handled, Is.False);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void TheKeyboardGoneElsewhere_TakesTheRequestBack()
    {
        var command = new EditCommand();
        var tree = Tree(command, out var a, out _);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        var field = new TextBox();
        var other = new Window { Width = 200, Height = 200, Content = field };
        WindowExtension.UpdateTree(other);
        field.Focus();

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }

    [Test]
    public void ARowNoLongerTheOneChosen_IsNotAskedFor()
    {
        var command = new EditCommand();
        var tree = Tree(command, out var a, out var b);
        tree.SelectedItem = a;

        tree.ArmEdit(RowAt(tree, 0));
        tree.SelectedItem = b;

        WaitOut(command, 1);
        Assert.That(command.Count, Is.Zero);
    }
}
