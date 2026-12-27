using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using Adamantium.UI.Input;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A press chooses the row it lands on, whatever the pointer has been told it is over.</summary>
[TestFixture]
public class TreeViewRowPressTests
{
    private static readonly Vector2<double> Still = new(120, 90);

    private Window _window;
    private TreeView _tree;

    [SetUp]
    public void Open()
    {
        var resources = new ResourceManager();
        var themes = new ThemeManager(resources, null);
        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
        var context = IUIContext.Create(new UIDispatcher(), themes, resources, new DragSession());
        context.Dispatcher.Claim();
        _tree = new TreeView
        {
            Height = 240,
            VerticalAlignment = VerticalAlignment.Top,
            ItemsSource = new TrackingCollection<string>(Enumerable.Range(0, 300).Select(index => $"Row {index}"))
        };
        _window = new Window { UIContext = context, Width = 300, Height = 300, Content = _tree };
        Settle();
    }

    [Test]
    public void ARowScrolledUnderAStillPointer_IsChosenByAPress()
    {
        Send(RawPointerEventType.Move);
        for (var page = 1; page <= 5; page++)
        {
            _tree.GetVisualDescendants().OfType<ScrollViewer>().First().SetScrollOffset(new Vector2<double>(0, page * 1000));
            Settle();
            var before = _tree.SelectedItem;

            Press();

            Assert.That(_tree.SelectedItem, Is.Not.Null.And.Not.EqualTo(before), $"page {page}");
        }
    }

    [Test]
    public void ARowPressedWithNoMoveBefore_IsChosen()
    {
        Press();

        Assert.That(_tree.SelectedItem, Is.Not.Null);
    }

    private void Press()
    {
        Send(RawPointerEventType.Down, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Up, InputModifiers.None, MouseButtons.Left);
    }

    private void Send(RawPointerEventType type, InputModifiers held = InputModifiers.None,
        MouseButtons changed = MouseButtons.None) =>
        _window.UIContext.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, Still, held, 0)
        {
            ChangedButton = changed
        });

    private void Settle()
    {
        for (var pass = 0; pass < 5; pass++)
        {
            WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
        }
    }
}
