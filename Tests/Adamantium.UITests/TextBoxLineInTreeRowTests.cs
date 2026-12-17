using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;
using Adamantium.UI.Rendering;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A name edited in a row of a tree, whose rows are lower than a field: the line is shown whole, and stays where
/// it is as the caret goes along it.</summary>
[TestFixture]
public class TextBoxLineInTreeRowTests
{
    [Test]
    public void TheCaretGoingAlongALineCutByTheRow_LeavesItWhereItIs([Values("macOS", "Fluent", "Graphite")] string theme)
    {
        var (box, root) = EditedRow(theme);
        box.Padding = new Thickness(10, 9, 10, 9);
        Settle(root);
        var viewer = (ScrollViewer)box.GetTemplateChild("PART_ContentHost");
        Assume.That(viewer.RenderSize.Height, Is.LessThan(box.CaretRect(0).Height), "precondition: the line is cut");

        Assert.Multiple(() =>
        {
            foreach (var key in new[] { Key.End, Key.LeftArrow, Key.LeftArrow, Key.RightArrow, Key.Home })
            {
                box.RaiseEvent(new KeyEventArgs(box.UIContext.Keyboard, key, InputModifiers.None, 0)
                {
                    RoutedEvent = Keyboard.KeyDownEvent
                });
                Settle(root);
                Assert.That(viewer.ScrollOffset.Y, Is.Zero, key.ToString());
            }
        });
    }

    [Test]
    public void TheWheelOverALineCutByTheRow_IsLeftToTheTree([Values("macOS", "Fluent", "Graphite")] string theme)
    {
        var (box, root) = EditedRow(theme);
        box.Padding = new Thickness(10, 9, 10, 9);
        Settle(root);
        var viewer = (ScrollViewer)box.GetTemplateChild("PART_ContentHost");

        Assert.That(TakesTheWheel(viewer), Is.False);
    }

    [Test]
    public void SeveralLines_Scroll([Values] bool acceptsReturn)
    {
        var (box, root) = EditedRow("macOS");
        box.AcceptsReturn = acceptsReturn;
        box.Text = "one\ntwo\nthree";
        Settle(root);

        Assert.That(TakesTheWheel((ScrollViewer)box.GetTemplateChild("PART_ContentHost")), Is.True);
    }

    private static bool TakesTheWheel(ScrollViewer viewer)
    {
        var down = new PointerWheelEventArgs(viewer.UIContext.Pointers.MousePointer, InputModifiers.None, -120, 0)
        {
            RoutedEvent = PointerEvents.PointerWheelChangedEvent
        };
        viewer.RaiseEvent(down);
        return down.Handled;
    }

    [Test]
    public void ALineHigherThanTheField_IsCutAboveAndBelowAlike([Values("macOS", "Fluent", "Graphite")] string theme)
    {
        var (box, root) = EditedRow(theme);
        box.Padding = new Thickness(10, 9, 10, 9);
        Settle(root);
        var viewer = (ScrollViewer)box.GetTemplateChild("PART_ContentHost");
        var height = box.CaretRect(0).Height;
        Assume.That(viewer.RenderSize.Height, Is.LessThan(height), "precondition: the line is cut");

        var above = viewer.TranslatePoint(new Vector2<double>(0, 0), box).Y - DrawnLineTop(box);
        var below = height - viewer.RenderSize.Height - above;
        Assert.That(above, Is.EqualTo(below).Within(2));
    }

    // The line is placed as it is drawn.
    private static double DrawnLineTop(TextBox box)
    {
        ((TextPresenter)box.GetTemplateChild("PART_TextPresenter")).Render(new DrawingContext());
        return box.ContextMenuPointFromKeyboard.Y - box.CaretRect(box.CaretIndex).Height;
    }

    [Test]
    public void TheThemesField_ShowsItsLettersWhole([Values("macOS", "Fluent", "Graphite")] string theme)
    {
        var (box, _) = EditedRow(theme);
        var viewer = (ScrollViewer)box.GetTemplateChild("PART_ContentHost");

        // The line itself may be higher than the field: a font leaves room above its letters, more on one system than on
        // another.
        var shownFrom = viewer.TranslatePoint(new Vector2<double>(0, 0), box).Y;
        var lineTop = DrawnLineTop(box);
        var letters = box.Layout.GetTextData();
        Assert.Multiple(() =>
        {
            Assert.That(lineTop + letters.Min(letter => letter.Rect.Top), Is.GreaterThanOrEqualTo(shownFrom));
            Assert.That(lineTop + letters.Max(letter => letter.Rect.Bottom),
                Is.LessThanOrEqualTo(shownFrom + viewer.RenderSize.Height + 0.5));
        });
    }

    private static (TextBox Box, VisualRoot Root) EditedRow(string name)
    {
        var resources = new ResourceManager();
        var themes = new ThemeManager(resources, null);
        foreach (var theme in new Theme[] { new Fluent(), new Graphite(), new MacOs() })
        {
            themes.AddTheme(theme.Name, theme);
        }

        themes.SetTheme(themes[name]);
        var context = IUIContext.Create(new UIDispatcher(), themes, resources, new DragSession());
        context.Dispatcher.Claim();
        var box = new TextBox
        {
            Text = "Pages.auml", MinWidth = 160, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed
        };
        var tree = new TreeView();
        for (var i = 0; i < 4; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = "Row", VerticalAlignment = VerticalAlignment.Center });
            if (i == 2)
            {
                row.Children.Add(box);
            }

            tree.Items.Add(new TreeViewItem { Header = row });
        }

        var root = new VisualRoot(new Border { UIContext = context, Child = tree }, 300, 300);
        Settle(root);
        box.Visibility = Visibility.Visible;
        box.Focus();
        Settle(root);
        return (box, root);
    }

    private static void Settle(VisualRoot root)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Of(root);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(root);
            TreeLoop.Flush(root);
            ((IMeasurableComponent)root).Measure(new Size<double>(300, 300));
            ((IMeasurableComponent)root).Arrange(new Rect(0, 0, 300, 300));
        }
    }
}
