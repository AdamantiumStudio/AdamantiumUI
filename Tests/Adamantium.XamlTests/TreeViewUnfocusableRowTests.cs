using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A tree row that takes no focus - a line typed into under a log's last row - is passed over by the arrows:
/// what it holds is used, not the row.</summary>
[TestFixture]
public class TreeViewUnfocusableRowTests
{
    private FakeApp _app;
    private Window _window;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void UseTheme()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TearDown]
    public void CloseWindow() => _window?.Close();

    [Test]
    public void DownFromTheRowAbove_StaysThere()
    {
        var tree = Shown("a", "b", "line");
        Unfocusable(tree, 2);

        Press(tree, Key.DownArrow);
        Press(tree, Key.DownArrow);
        Press(tree, Key.DownArrow);

        Assert.That(tree.SelectedItem, Is.EqualTo("b"));
    }

    [Test]
    public void End_TakesTheLastRowThatTakesTheFocus()
    {
        var tree = Shown("a", "b", "line");
        Unfocusable(tree, 2);

        Press(tree, Key.End);

        Assert.That(tree.SelectedItem, Is.EqualTo("b"));
    }

    [Test]
    public void TheArrows_StepOverIt()
    {
        var tree = Shown("a", "line", "b");
        Unfocusable(tree, 1);

        Press(tree, Key.DownArrow);
        Press(tree, Key.DownArrow);
        Assert.That(tree.SelectedItem, Is.EqualTo("b"), "down from 'a'");

        Press(tree, Key.UpArrow);
        Assert.That(tree.SelectedItem, Is.EqualTo("a"), "up from 'b'");
    }

    private TreeView Shown(params string[] rows)
    {
        var tree = new TreeView { ItemsSource = new TrackingCollection<string>(rows) };
        _window = new Window
        {
            Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200, UIContext = UIAppContext.Current.UIContext
        };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        TreeLoop.Of(_window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
        _window.Content = tree;
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Of(_window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
            UIAppContext.Current.Dispatcher.Drain();
        }

        return tree;
    }

    private static void Unfocusable(TreeView tree, int index) =>
        ((IInputComponent)tree.ItemContainerGenerator.ContainerFromIndex(index)).Focusable = false;

    private static void Press(TreeView tree, Key key) =>
        tree.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
}
