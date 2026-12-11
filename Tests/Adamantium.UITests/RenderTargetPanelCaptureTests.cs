using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class RenderTargetPanelCaptureTests
{
    [TearDown]
    public void ReleaseThePointer()
    {
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
    }

    [Test]
    public void APress_KeepsThePointerUntilItsRelease()
    {
        var panel = Built();

        Press(panel, MouseButtons.Left);

        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.SameAs(panel));

        Release(panel, MouseButtons.Left);

        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null);
    }

    [Test]
    public void ReleasingOneOfTwoButtons_KeepsThePointer()
    {
        var panel = Built();
        Press(panel, MouseButtons.Left);
        Press(panel, MouseButtons.Middle);

        Release(panel, MouseButtons.Left);

        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.SameAs(panel));

        Release(panel, MouseButtons.Middle);

        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null);
    }

    [Test]
    public void AButtonHeldWhenThePointerIsTaken_IsForgotten()
    {
        var panel = Built();
        Press(panel, MouseButtons.Left);

        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        Press(panel, MouseButtons.Right);
        Release(panel, MouseButtons.Right);

        Assert.That(TreeLoop.Context.Pointers.MousePointer.Captured, Is.Null);
    }

    // The keys go to the universe only while the panel has the focus: a left click into the picture takes it from the
    // button chosen before, as a click into any control does - Esc to a scene's tool went to the ribbon.
    [Test]
    public void ALeftPress_TakesTheFocus()
    {
        var panel = new RenderTargetPanel { Width = 200, Height = 100 };
        var button = new Button { Content = "Tool" };
        var window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = new StackPanel { Children = { button, panel } } };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }

        button.Focus();
        var before = TreeLoop.Context.Focus.Focused;
        Press(panel, MouseButtons.Left);
        Release(panel, MouseButtons.Left);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.SameAs(button));
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(panel));
        });
    }

    private static RenderTargetPanel Built()
    {
        var panel = new RenderTargetPanel { Width = 200, Height = 100 };
        var window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = panel };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(window);
        }

        return panel;
    }

    private static void Press(RenderTargetPanel panel, MouseButtons button) =>
        ((IObservableComponent)panel).RaiseEvent(
            new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, button, InputModifiers.None, 0) { RoutedEvent = PointerEvents.PointerPressedEvent });

    private static void Release(RenderTargetPanel panel, MouseButtons button) =>
        ((IObservableComponent)panel).RaiseEvent(
            new PointerReleasedEventArgs(TreeLoop.Context.Pointers.MousePointer, button, InputModifiers.None, 0) { RoutedEvent = PointerEvents.PointerReleasedEvent });
}
