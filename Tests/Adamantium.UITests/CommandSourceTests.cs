using System.Collections.Generic;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media.Animation;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>Buttons, menu rows, segments and galleries with a routed command: they ask its target and show what it says - can it run, is it
/// on, its key - and run it there; menus, ribbons and popups are focus scopes, so the target stays the field outside.</summary>
[TestFixture]
public class CommandSourceTests
{
    private static readonly RoutedCommand Bold = new("Bold", typeof(CommandSourceTests),
        new KeyGesture(Key.B, ModifierKeys.Control));

    [TearDown]
    public void LetGoOfTheFocus() => TreeLoop.Context.Focus.Reset();

    [Test]
    public void MenusRibbonsAndPopups_AreFocusScopes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(FocusManager.GetIsFocusScope(new ContextMenu()), Is.True);
            Assert.That(FocusManager.GetIsFocusScope(new Ribbon()), Is.True);
            Assert.That(FocusManager.GetIsFocusScope(new Popup()), Is.True);
            Assert.That(FocusManager.GetIsFocusScope(new StackPanel()), Is.False);
        });
    }

    // A popup's content is shown on the window's overlay, not under the popup: it is still inside the popup's scope.
    [Test]
    public void ACommandFromAPopupsContent_GoesToTheFieldWithTheFocus()
    {
        var (field, editor) = Editor();
        var row = new Button { Focusable = true };
        var popup = new Popup { Child = new StackPanel { Children = { row } } };
        _ = new StackPanel { Children = { editor, popup }, UIContext = TreeLoop.Context };
        var ran = 0;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => ran++));
        FocusManager.Focus(field);

        FocusManager.Focus(row);
        CommandManager.ExecuteFrom(Bold, null, row, null);

        Assert.Multiple(() =>
        {
            Assert.That(FocusManager.GetFocusScope(row), Is.SameAs(popup));
            Assert.That(ran, Is.EqualTo(1));
        });
    }

    [Test]
    public void AToggleOnARibbon_FollowsTheFieldOutside_AndRunsTheCommandThere()
    {
        var (field, editor) = Editor();
        var on = false;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => on = !on, (_, e) =>
        {
            e.CanExecute = true;
            e.IsChecked = on;
        }));
        var toggle = new ToggleButton { Command = Bold };
        var ribbon = new StackPanel { Children = { toggle } };
        FocusManager.SetIsFocusScope(ribbon, true);
        Shown(editor, ribbon);
        FocusManager.Focus(field);
        Requery();
        var before = (toggle.IsEnabled, toggle.IsChecked);

        FocusManager.Focus(toggle);
        toggle.PerformClick();
        Requery();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo((true, (bool?)false)));
            Assert.That(on, Is.True);
            Assert.That(toggle.IsChecked, Is.True);
        });
    }

    // A ribbon that names the document it acts on is enabled before anything had the focus, and stays so when another
    // field takes it; what the document says reaches its toggles without the focus on it.
    [Test]
    public void ARibbonWithACommandTarget_ActsOnIt_WhereverTheFocusIs()
    {
        var (field, editor) = Editor();
        var on = false;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => on = !on, (_, e) =>
        {
            e.CanExecute = true;
            e.IsChecked = on;
        }));
        var toggle = new ToggleButton { Command = Bold };
        var ribbon = new StackPanel { Children = { toggle } };
        FocusManager.SetIsFocusScope(ribbon, true);
        CommandManager.SetCommandTarget(ribbon, field);
        var other = new Button { Focusable = true };
        Shown(editor, ribbon, other);
        Requery();
        var unfocused = toggle.IsEnabled;

        FocusManager.Focus(other);
        Requery();
        var elsewhere = toggle.IsEnabled;
        toggle.PerformClick();
        Requery();
        var clicked = toggle.IsChecked;

        on = false;
        CommandManager.InvalidateRequerySuggestedIfTargeted(field);
        Requery();

        Assert.Multiple(() =>
        {
            Assert.That((unfocused, elsewhere), Is.EqualTo((true, true)), "enabled with no focus and with it elsewhere");
            Assert.That(clicked, Is.True, "ran on the document");
            Assert.That(toggle.IsChecked, Is.False, "told of the document's change without the focus on it");
        });
    }

    // The target is where commands go that nothing on their way takes: a field with the focus that handles one - a
    // search box in the document - still gets it first.
    [Test]
    public void AFieldWithTheFocusThatHandlesTheCommand_TakesItBeforeTheRibbonsTarget()
    {
        var (field, editor) = Editor();
        var toDocument = 0;
        var toBox = 0;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => toDocument++));
        var box = new Button { Focusable = true };
        var search = new StackPanel { Children = { box } };
        CommandManager.GetCommandBindings(search).Add(new CommandBinding(Bold, (_, _) => toBox++));
        editor.Children.Add(search);
        var button = new Button { Command = Bold };
        var ribbon = new StackPanel { Children = { button } };
        FocusManager.SetIsFocusScope(ribbon, true);
        CommandManager.SetCommandTarget(ribbon, field);
        Shown(editor, ribbon);
        FocusManager.Focus(box);

        CommandManager.ExecuteFrom(Bold, null, button, null);

        Assert.That((toBox, toDocument), Is.EqualTo((1, 0)));
    }

    // Run on the target with nothing focused, the command leaves the focus there, as a ribbon leaves it in the text.
    [Test]
    public void ACommandTheRibbonsTargetRan_LeavesTheFocusInIt()
    {
        var (field, editor) = Editor();
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => { }));
        var toggle = new ToggleButton { Command = Bold };
        var ribbon = new StackPanel { Children = { toggle } };
        FocusManager.SetIsFocusScope(ribbon, true);
        FocusManager.SetReturnsFocus(ribbon, true);
        CommandManager.SetCommandTarget(ribbon, field);
        Shown(editor, ribbon);
        Requery();

        FocusManager.Focus(toggle);
        toggle.PerformClick();

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(field));
    }

    // The target is inherited: a row in a ribbon's drop-down sends its command to it too.
    [Test]
    public void ARowInAPopupUnderTheRibbon_TakesItsCommandTarget()
    {
        var (field, editor) = Editor();
        var ran = 0;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => ran++));
        var row = new MenuItem { Command = Bold };
        var ribbon = new StackPanel { Children = { new Popup { Child = new StackPanel { Children = { row } } } } };
        FocusManager.SetIsFocusScope(ribbon, true);
        FocusManager.SetReturnsFocus(ribbon, true);
        CommandManager.SetCommandTarget(ribbon, field);
        Shown(editor, ribbon);

        CommandManager.ExecuteFrom(Bold, null, row, null);

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.EqualTo(1));
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(field), "and the focus is in it, as the ribbon's own buttons leave it");
        });
    }

    [Test]
    public void AButtonWhoseCommandNoOneHandles_IsDisabled()
    {
        var (field, _) = Editor();
        var button = new Button { Command = Bold, CommandTarget = field };

        Assert.That(button.IsEnabled, Is.False);
    }

    [Test]
    public void AMenuRow_ShowsItsCommandsKey_UnlessItSaysItsOwn()
    {
        var row = new MenuItem { Command = Bold };
        var own = new MenuItem { InputGestureText = "Ctrl+Shift+B", Command = Bold };

        Assert.That((row.InputGestureText, own.InputGestureText), Is.EqualTo(("Ctrl+B", "Ctrl+Shift+B")));
    }

    [Test]
    public void AMenuRowClicked_RunsTheCommandOnTheFieldTheMenuWasOpenedOver()
    {
        var (field, editor) = Editor();
        var ran = new List<object>();
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (s, _) => ran.Add(s)));
        var row = new MenuItem { Command = Bold };
        var menu = new StackPanel { Children = { row } };
        FocusManager.SetIsFocusScope(menu, true);
        Shown(editor, menu);
        FocusManager.Focus(field);
        Requery();

        FocusManager.Focus(row);
        row.Invoke();

        Assert.That(ran, Is.EqualTo(new object[] { editor }));
    }

    // No focus anywhere: the route starts from the segment, so the binding of the view it sits in takes the command.
    [Test]
    public void ASegmentWithARoutedCommand_AsksAndRunsItFromItself()
    {
        var ran = new List<object>();
        var day = new SegmentedControlItem { Content = "Day", Command = Bold, CommandParameter = "day" };
        var view = new StackPanel { Children = { day } };
        CommandManager.GetCommandBindings(view).Add(new CommandBinding(Bold, (_, e) => ran.Add(e.Parameter)));
        Shown(view);
        Requery();
        var enabled = day.IsEnabled;

        day.RunCommand();

        Assert.Multiple(() =>
        {
            Assert.That(enabled, Is.True);
            Assert.That(ran, Is.EqualTo(new object[] { "day" }));
        });
    }

    [Test]
    public void AGalleryWithARoutedItemCommand_AsksAndRunsItFromItself()
    {
        var ran = new List<object>();
        var allowed = "plane";
        var gallery = new RibbonGallery { ItemCommand = Bold };
        gallery.Items.Add("plane");
        gallery.Items.Add("cube");
        var plane = (RibbonGalleryItem)gallery.ItemContainerGenerator.Realize(0);
        var cube = (RibbonGalleryItem)gallery.ItemContainerGenerator.Realize(1);
        var view = new StackPanel { Children = { gallery } };
        CommandManager.GetCommandBindings(view).Add(new CommandBinding(Bold, (_, e) => ran.Add(e.Parameter),
            (_, e) => e.CanExecute = (string)e.Parameter == allowed));
        var outOfTheTree = (plane.IsEnabled, cube.IsEnabled);
        Shown(view);
        Requery();
        var shown = (plane.IsEnabled, cube.IsEnabled);
        gallery.PickFromContainer(plane);
        gallery.PickFromContainer(cube);

        allowed = "cube";
        CommandManager.InvalidateRequerySuggested(TreeLoop.Owner());
        Requery();

        Assert.Multiple(() =>
        {
            Assert.That(outOfTheTree, Is.EqualTo((false, false)), "out of a tree the route reaches no binding");
            Assert.That(shown, Is.EqualTo((true, false)));
            Assert.That(ran, Is.EqualTo(new object[] { "plane" }));
            Assert.That((plane.IsEnabled, cube.IsEnabled), Is.EqualTo((false, true)));
        });
    }

    [Test]
    public void ADropDownThatLostItsCommand_DropsTheAnswerItGave()
    {
        var box = new DropDown { Command = Bold, Placeholder = "none" };
        box.Items.Add(12.0);
        var view = new StackPanel { Children = { box } };
        CommandManager.GetCommandBindings(view).Add(new CommandBinding(Bold, (_, _) => { }, (_, e) =>
        {
            e.CanExecute = true;
            e.Value = 10.5;
        }));
        Shown(view);
        Requery();
        var answered = box.DisplayContent;

        box.Command = null;
        Requery();

        Assert.Multiple(() =>
        {
            Assert.That(answered, Is.EqualTo(10.5), "the answer shows");
            Assert.That(box.DisplayContent, Is.EqualTo("none"), "with no command, no answer");
        });
    }

    // A font box: it shows what the text has - a size it lists, one it does not, none when mixed - and a pick sets it.
    [Test]
    public void ADropDownWithARoutedCommand_ShowsItsValue_AndAPickRunsIt()
    {
        object size = 12.0;
        var ran = new List<object>();
        var box = new DropDown { Command = Bold, Placeholder = "mixed" };
        box.Items.Add(12.0);
        box.Items.Add(14.0);
        var view = new StackPanel { Children = { box } };
        CommandManager.GetCommandBindings(view).Add(new CommandBinding(Bold, (_, e) => ran.Add(e.Parameter), (_, e) =>
        {
            e.CanExecute = true;
            e.Value = size;
        }));
        Shown(view);
        Requery();
        var listed = (box.SelectedValue, box.DisplayContent);

        size = 10.5;
        CommandManager.InvalidateRequerySuggested(TreeLoop.Owner());
        Requery();
        var unlisted = (box.SelectedItem, box.DisplayContent);
        size = null;
        CommandManager.InvalidateRequerySuggested(TreeLoop.Owner());
        Requery();
        var mixed = box.DisplayContent;
        box.SelectedIndex = 1;

        Assert.Multiple(() =>
        {
            Assert.That(listed, Is.EqualTo(((object)12.0, (object)12.0)));
            Assert.That(unlisted, Is.EqualTo(((object)null, (object)10.5)));
            Assert.That(mixed, Is.EqualTo("mixed"));
            Assert.That(ran, Is.EqualTo(new object[] { 14.0 }), "showing the answer runs nothing");
        });
    }

    // A picture's width box: it shows the width the command answers with, none when nothing is selected, and a number
    // the user puts in runs it - not one set from outside or moved by the limits; while the command cannot run, the box
    // is off, and on again once it has no command.
    [Test]
    public void ANumericUpDownWithARoutedCommand_ShowsItsValue_AndANumberPutInRunsIt()
    {
        object width = 120.0;
        var can = true;
        var ran = new List<object>();
        var box = new NumericUpDown { Command = Bold, Minimum = 1, Maximum = 1000 };
        var view = new StackPanel { Children = { box } };
        CommandManager.GetCommandBindings(view).Add(new CommandBinding(Bold, (_, e) => ran.Add(e.Parameter), (_, e) =>
        {
            e.CanExecute = can;
            e.Value = width;
        }));
        Shown(view);
        Requery();
        var shown = (box.Value, box.IsEnabled);

        width = 64;
        CommandManager.InvalidateRequerySuggested(TreeLoop.Owner());
        Requery();
        var integer = box.Value;
        box.Value = 80;
        ((NumericUpDownAutomationPeer)box.GetAutomationPeer()).SetValue(90.0);
        box.Maximum = 50;
        width = null;
        can = false;
        CommandManager.InvalidateRequerySuggested(TreeLoop.Owner());
        Requery();
        var none = (box.Value, box.IsEnabled);
        box.Command = null;

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(((double?)120.0, true)));
            Assert.That(integer, Is.EqualTo(64.0));
            Assert.That(none, Is.EqualTo(((double?)null, false)));
            Assert.That(ran, Is.EqualTo(new object[] { 90.0 }), "only the number put in runs");
            Assert.That(box.IsEnabled, Is.True, "no command, nothing to wait for");
        });
    }

    // A number box on a ribbon goes on taking steps: the command it runs leaves the focus in it.
    [Test]
    public void ANumberPutInARibbonsBox_LeavesTheFocusInIt()
    {
        var (field, editor) = Editor();
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => { }, (_, e) => e.CanExecute = true));
        var box = new NumericUpDown { Command = Bold, Focusable = true };
        var ribbon = new StackPanel { Children = { box } };
        FocusManager.SetIsFocusScope(ribbon, true);
        FocusManager.SetReturnsFocus(ribbon, true);
        Shown(editor, ribbon);
        FocusManager.Focus(field);
        Requery();

        FocusManager.Focus(box);
        var focused = TreeLoop.Context.Focus.Focused;
        ((NumericUpDownAutomationPeer)box.GetAutomationPeer()).SetValue(5.0);

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(focused));
    }

    // A click on a ribbon's command lands the focus on the button; once the command has run, it is back in the field.
    [TestCase(true, true, ExpectedResult = "field")]
    [TestCase(false, true, ExpectedResult = "button")]
    [TestCase(true, false, ExpectedResult = "button")]
    public string ACommandFromAScopeThatReturnsFocus_GivesItBackToTheField(bool returnsFocus, bool runs)
    {
        var (field, editor) = Editor();
        var can = true;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) => { }, (_, e) => e.CanExecute = can));
        var button = new Button { Command = Bold };
        var ribbon = new StackPanel { Children = { button } };
        FocusManager.SetIsFocusScope(ribbon, true);
        FocusManager.SetReturnsFocus(ribbon, returnsFocus);
        Shown(editor, ribbon);
        FocusManager.Focus(field);
        Requery();

        FocusManager.Focus(button);
        can = runs;
        CommandManager.ExecuteFrom(Bold, null, button, null);

        return ReferenceEquals(TreeLoop.Context.Focus.Focused, field) ? "field" : ReferenceEquals(TreeLoop.Context.Focus.Focused, button) ? "button" : "other";
    }

    // A bar inside the ribbon gives the focus back past the ribbon too; a command that moves it keeps it where it put it.
    [Test]
    public void TheFocusGoesBack_PastANestedScope_ButNotOverWhereTheCommandPutIt()
    {
        var (field, editor) = Editor();
        var search = new Button();
        var moves = false;
        CommandManager.GetCommandBindings(editor).Add(new CommandBinding(Bold, (_, _) =>
        {
            if (moves)
            {
                FocusManager.Focus(search);
            }
        }, (_, e) => e.CanExecute = true));
        var save = new Button { Command = Bold };
        var bar = new StackPanel { Children = { save } };
        var ribbon = new StackPanel { Children = { bar, search } };
        foreach (var scope in new[] { bar, ribbon })
        {
            FocusManager.SetIsFocusScope(scope, true);
            FocusManager.SetReturnsFocus(scope, true);
        }

        Shown(editor, ribbon);
        FocusManager.Focus(field);
        Requery();
        FocusManager.Focus(save);
        CommandManager.ExecuteFrom(Bold, null, save, null);
        var past = TreeLoop.Context.Focus.Focused;

        moves = true;
        FocusManager.Focus(save);
        CommandManager.ExecuteFrom(Bold, null, save, null);

        Assert.Multiple(() =>
        {
            Assert.That(past, Is.SameAs(field));
            Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(search));
        });
    }

    [Test]
    public void ARibbon_AndItsQuickAccessBar_ReturnTheFocus()
    {
        Assert.Multiple(() =>
        {
            Assert.That(FocusManager.GetReturnsFocus(new Ribbon()), Is.True);
            Assert.That(FocusManager.GetReturnsFocus(new RibbonQuickAccess()), Is.True);
            Assert.That(FocusManager.GetReturnsFocus(new RibbonApplicationMenu()), Is.False, "the backstage keeps it");
            Assert.That(FocusManager.GetReturnsFocus(new Popup()), Is.False);
        });
    }

    private static void Shown(params IMeasurableComponent[] parts)
    {
        var root = new StackPanel();
        foreach (var part in parts)
        {
            root.Children.Add(part);
        }

        var window = new Window { UIContext = TreeLoop.Context, Width = 400, Height = 300, Content = root };
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        Assert.That(((IUIComponent)root).IsAttachedToVisualTree, Is.True, "shown in a window");
    }

    private static (Button Field, StackPanel Editor) Editor()
    {
        var field = new Button();
        return (field, new StackPanel { Children = { field } });
    }

    private static void Requery()
    {
        TreeLoop.Animations.Tick(0.016);
    }
}
