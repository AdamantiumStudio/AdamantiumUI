using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>An overlay gives the focus back to whatever had it when it opened - unless that is gone from its window
/// since. A slider torn down mid-drag, its value badge closed with it, took the focus back and held its page through the
/// focus manager.</summary>
[TestFixture]
public class FocusReturnTests
{
    [TearDown]
    public void LetGoOfTheFocus() => TreeLoop.Context.Focus.Reset();

    [Test]
    public void AnElementGoneFromItsWindow_IsNotGivenTheFocusBack()
    {
        var opener = new Button();
        var panel = new StackPanel();
        panel.Children.Add(opener);
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 100, Content = panel };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        FocusManager.Focus(opener);
        Assume.That(TreeLoop.Context.Focus.Focused, Is.SameAs(opener));
        var overlay = new Border();
        var focusReturn = new FocusReturn();
        focusReturn.Capture(TreeLoop.Context.Focus);

        panel.Children.Remove(opener);
        focusReturn.Restore(overlay);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.Not.SameAs(opener));
    }

    // A card opened from a menu's item: the item is gone with its menu by the time the card closes, and the focus goes
    // to the field the menu was opened from - it had the focus last in the scope the card stands in.
    [Test]
    public void AnOpenerGone_GivesTheFocusToWhatHadItLastAroundTheOverlay()
    {
        var field = new Button();
        var item = new Button();
        var menu = new StackPanel();
        FocusManager.SetIsFocusScope(menu, true);
        menu.Children.Add(item);
        var panel = new StackPanel();
        panel.Children.Add(field);
        panel.Children.Add(menu);
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 100, Content = panel };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        FocusManager.Focus(field);
        FocusManager.Focus(item);
        Assume.That(TreeLoop.Context.Focus.Focused, Is.SameAs(item));
        var focusReturn = new FocusReturn();
        focusReturn.Capture(TreeLoop.Context.Focus);
        var overlay = new Border();

        panel.Children.Remove(menu);
        TreeLoop.Context.Focus.Reset();
        focusReturn.Restore(overlay, panel);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(field));
    }

    // The keyboard on a display goes by it: it leaves for a dialog over the field.
    [Test]
    public void AField_IsNotEdited_WhileWhatLiesOverItHasTheFocus()
    {
        var field = new TextBox();
        var button = new Button();
        var popup = new Popup { Child = button };
        var panel = new StackPanel();
        panel.Children.Add(field);
        panel.Children.Add(popup);
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 100, Content = panel };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        FocusManager.Focus(field);
        Assume.That(TreeLoop.Context.Focus.FindEditedEntry(), Is.SameAs(field));

        popup.IsOpen = true;
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        FocusManager.Focus(button);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(button));
        Assert.That(TreeLoop.Context.Focus.FindEditedEntry(), Is.Null);
    }

    [Test]
    public void AnElementStillInItsWindow_IsGivenTheFocusBack()
    {
        var opener = new Button();
        var panel = new StackPanel();
        panel.Children.Add(opener);
        var window = new Window { UIContext = TreeLoop.Context, Width = 200, Height = 100, Content = panel };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        FocusManager.Focus(opener);
        var focusReturn = new FocusReturn();
        focusReturn.Capture(TreeLoop.Context.Focus);
        TreeLoop.Context.Focus.Reset();
        Assume.That(TreeLoop.Context.Focus.Focused, Is.Null, "the focus is let go of");

        focusReturn.Restore(new Border());

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(opener));
    }
}
