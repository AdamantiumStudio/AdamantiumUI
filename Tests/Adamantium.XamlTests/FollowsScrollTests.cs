using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A list that follows its end - an output, a log: an item added while it stands at the end stays in view;
/// scrolled up, it stays where it was.</summary>
[TestFixture]
public class FollowsScrollTests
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
    public void AnItemAdded_AtTheEnd_StaysInView()
    {
        var (list, items, viewer) = Show(follows: true);
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();

        items.Add("Line 50");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5), "the new line is in view");
        Assert.That(list.FollowsScroll, Is.True);
    }

    [Test]
    public void AnItemAdded_ScrolledUp_LeavesTheListWhereItWas()
    {
        var (_, items, viewer) = Show(follows: true);
        viewer.SetScrollOffset(new Vector2<double>(0, 40));
        Update();

        items.Add("Line 50");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(40).Within(0.5));
    }

    // A log that lets its oldest line go as each comes keeps its size: scrolled up by the reader, it stays up.
    [Test]
    public void ALogKeepingItsSize_ScrolledUp_StaysUp()
    {
        var (_, items, viewer) = Show(follows: true);
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();
        items.Add("Line 50");
        items.RemoveAt(0);
        Update();

        viewer.SetScrollOffset(new Vector2<double>(0, 40));
        Update();
        items.Add("Line 51");
        items.RemoveAt(0);
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(40).Within(0.5));
    }

    // A line wider than the list brings its horizontal bar, the window shrinking after the line came: still at the end.
    [Test]
    public void ALineThatBringsTheHorizontalBar_StaysInView()
    {
        var (list, items, viewer) = Show(follows: true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        Update();
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();

        items.Add(new string('W', 200));
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5));
    }

    // A long log: a step of a line moves the bar's thumb by less than a pixel, and the scroll viewer tells no such move.
    // Line after line, the list still follows.
    [Test]
    public void ALongLog_FollowsLineAfterLine()
    {
        var (_, items, viewer) = Show(follows: true, count: 5000);
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();

        for (var line = 0; line < 3; line++)
        {
            items.Add("Line " + (5000 + line));
            Update();
        }

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5));
    }

    // In a long log the reader scrolled up, then back to the end by small steps none of which the scroll viewer told:
    // the next line is followed again.
    [Test]
    public void ALongLog_ScrolledBackToTheEnd_FollowsAgain()
    {
        var (_, items, viewer) = Show(follows: true, count: 5000);
        var end = End(viewer);
        viewer.SetScrollOffset(new Vector2<double>(0, end - 400));
        Update();
        for (var step = 1; step <= 20; step++)
        {
            viewer.SetScrollOffset(new Vector2<double>(0, end - 400 + step * 20));
            Update();
        }

        items.Add("Line 5000");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5));
    }

    // Following turned on while the reader is scrolled up: the list stays where the reader is.
    [Test]
    public void FollowingTurnedOn_ScrolledUp_LeavesTheListWhereItWas()
    {
        var (list, items, viewer) = Show(follows: false);
        viewer.SetScrollOffset(new Vector2<double>(0, 40));
        Update();

        list.FollowsScroll = true;
        items.Add("Line 50");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(40).Within(0.5));
    }

    [Test]
    public void ByDefault_AListDoesNotFollow()
    {
        var (_, items, viewer) = Show(follows: false);
        var end = End(viewer);
        viewer.SetScrollOffset(new Vector2<double>(0, end));
        Update();

        items.Add("Line 50");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(end).Within(0.5));
    }

    // A tree that makes every row - a log with a line to type into under its last row: the row added above that line
    // keeps the end in view.
    [Test]
    public void ATreeMakingEveryRow_ARowAddedAboveTheLast_KeepsTheEndInView()
    {
        var (items, viewer) = ShownTree(makesEveryRow: true);
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();

        items.Insert(items.Count - 1, "Line 50\nits second line");
        Update();

        Assert.That(End(viewer), Is.GreaterThan(0));
        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5), "the new line is in view");
    }

    [Test]
    public void ATree_AnItemAdded_AtTheEnd_StaysInView()
    {
        var (items, viewer) = ShownTree(makesEveryRow: false);
        viewer.SetScrollOffset(new Vector2<double>(0, End(viewer)));
        Update();

        for (var line = 0; line < 3; line++)
        {
            items.Add("Line " + (50 + line));
            Update();
        }

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(End(viewer)).Within(0.5));
    }

    [Test]
    public void ATree_AnItemAdded_ScrolledUp_LeavesTheTreeWhereItWas()
    {
        var (items, viewer) = ShownTree(makesEveryRow: true);
        viewer.SetScrollOffset(new Vector2<double>(0, 40));
        Update();

        items.Add("Line 50");
        Update();

        Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(40).Within(0.5));
    }

    private (TrackingCollection<string> Items, ScrollViewer Viewer) ShownTree(bool makesEveryRow)
    {
        var items = new TrackingCollection<string>(Enumerable.Range(0, 50).Select(index => "Line " + index));
        var tree = new TreeView { ItemsSource = items, FollowsScroll = true };
        if (makesEveryRow)
        {
            tree.ItemsPanel = new ItemsPanelTemplate(() => new Adamantium.UI.Core.Templates.TemplateResult
            {
                RootComponent = new Adamantium.UI.Controls.Panels.StackPanel { IsVirtualizing = false }
            });
        }

        return (items, Shown(tree));
    }

    private (ListBox List, TrackingCollection<string> Items, ScrollViewer Viewer) Show(bool follows, int count = 50)
    {
        var items = new TrackingCollection<string>(Enumerable.Range(0, count).Select(index => "Line " + index));
        var list = new ListBox { ItemsSource = items, FollowsScroll = follows };
        return (list, items, Shown(list));
    }

    private ScrollViewer Shown(ItemsControl list)
    {
        _window = new Window
        {
            Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200, UIContext = UIAppContext.Current.UIContext
        };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        TreeLoop.Of(_window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
        _window.Content = list;
        Update();
        return Descendants(list).OfType<ScrollViewer>().First();
    }

    private void Update()
    {
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Of(_window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
            UIAppContext.Current.Dispatcher.Drain();
        }
    }

    private static double End(ScrollViewer viewer) => System.Math.Max(0, viewer.ExtentSize.Height - viewer.ViewportSize.Height);

    private static System.Collections.Generic.IEnumerable<IUIComponent> Descendants(IUIComponent root)
    {
        var pending = new System.Collections.Generic.Stack<IUIComponent>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            foreach (var child in node.VisualChildren)
            {
                pending.Push(child);
            }
        }
    }
}
