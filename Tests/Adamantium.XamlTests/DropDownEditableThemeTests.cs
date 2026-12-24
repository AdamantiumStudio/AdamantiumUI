using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>An editable drop-down, as Word's font and size boxes: what is typed picks the item that reads so, or runs
/// the command with a value of the items' type.</summary>
[TestFixture]
public class DropDownEditableThemeTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    private void Use(string name)
    {
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };

        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static void Lay(DropDown drop)
    {
        TreeLoop.Of(drop);
        drop.ApplyCurrentTheme();
        TreeLoop.Of(drop);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(drop);
        TreeLoop.Flush(drop);
        drop.Measure(new Size<double>(200, 40));
        drop.Arrange(new Rect(0, 0, 200, 40));
    }

    private static IValueProvider Value(DropDown drop) =>
        (IValueProvider)drop.GetAutomationPeer().GetPattern(PatternId.Value);

    private static TextBox Box(DropDown drop) => (TextBox)drop.GetTemplateChild("PART_EditableTextBox");

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ANameTyped_PicksTheItemThatReadsSo_IgnoringCase(string theme)
    {
        Use(theme);
        var ran = new List<object>();
        var fonts = new DropDown
        {
            IsEditable = true, SelectedValuePath = "Content", Command = new AdamantiumCommand<object>(ran.Add),
            Items = { new DropDownItem { Content = "Arial" }, new DropDownItem { Content = "Georgia" } }
        };
        Lay(fonts);

        Value(fonts).SetValue("georgia");

        Assert.Multiple(() =>
        {
            Assert.That(Box(fonts).Visibility, Is.EqualTo(Visibility.Visible), "the box is shown");
            Assert.That(fonts.SelectedIndex, Is.EqualTo(1));
            Assert.That(ran, Is.EqualTo(new object[] { "Georgia" }));
            Assert.That(Value(fonts).Value, Is.EqualTo("Georgia"), "the box reads as the item");
            Assert.That(Value(fonts).IsReadOnly, Is.False);
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheNameOfADisabledItem_Typed_PicksNothing(string theme)
    {
        Use(theme);
        var ran = new List<object>();
        var fonts = new DropDown
        {
            IsEditable = true, SelectedValuePath = "Content", Command = new AdamantiumCommand<object>(ran.Add),
            Items = { new DropDownItem { Content = "Arial" }, new DropDownItem { Content = "Georgia", IsEnabled = false } }
        };
        Lay(fonts);
        fonts.SelectedIndex = 0;
        ran.Clear();

        Value(fonts).SetValue("georgia");

        Assert.Multiple(() =>
        {
            Assert.That(fonts.SelectedIndex, Is.EqualTo(0));
            Assert.That(ran, Is.Empty);
            Assert.That(Value(fonts).Value, Is.EqualTo("Arial"), "the box reads as the item still chosen");
        });
    }

    // A size no item has is run as a number, as the items are; what is no number is not taken.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AValueNoItemHas_RunsTheCommandAsTheItemsType(string theme)
    {
        Use(theme);
        var ran = new List<object>();
        var sizes = new DropDown
        {
            IsEditable = true, Command = new AdamantiumCommand<object>(ran.Add), Items = { 10.0, 12.0 }
        };
        Lay(sizes);

        Value(sizes).SetValue("13");
        Value(sizes).SetValue("big");
        Value(sizes).SetValue("12");

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.EqualTo(new object[] { 13.0, 12.0 }), "13 run as a number, 'big' not at all, 12 picked");
            Assert.That(sizes.SelectedIndex, Is.EqualTo(1));
        });
    }

    // The command took 13 and the value became 13, but the box went back to the 12 chosen before.
    [Test]
    public void AValueTakenThoughNoItemHasIt_StaysInTheBox_UntilAnItemIsChosen()
    {
        Use("Fluent");
        var sizes = new DropDown { IsEditable = true, Items = { 10.0, 12.0 }, SelectedValue = 12.0 };
        sizes.Command = new AdamantiumCommand<object>(size => sizes.SelectedValue = size);
        Lay(sizes);

        Value(sizes).SetValue("13");
        var typed = Value(sizes).Value;
        Value(sizes).SetValue("14.5");
        var again = Value(sizes).Value;
        sizes.SelectedIndex = 0;

        Assert.Multiple(() =>
        {
            Assert.That(typed, Is.EqualTo("13"));
            Assert.That(again, Is.EqualTo("14.5"));
            Assert.That(Value(sizes).Value, Is.EqualTo("10"));
            Assert.That(sizes.SelectedValue, Is.EqualTo(10.0));
        });
    }

    // Typed with the list open, "1" lit 10 on the way and "13" lit nothing: Enter took the 10 passed on the way.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void EnterWithTheListOpen_TakesWhatIsTyped_NotARowPassed(string theme)
    {
        Use(theme);
        var ran = new List<object>();
        var sizes = new DropDown
        {
            IsEditable = true, Command = new AdamantiumCommand<object>(ran.Add), Items = { 10.0, 11.0, 12.0 }
        };
        Lay(sizes);
        sizes.IsDropDownOpen = true;

        Box(sizes).Text = "1";
        Box(sizes).Text = "13";
        Box(sizes).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Enter, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent, OriginalSource = Box(sizes)
        });

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.EqualTo(new object[] { 13.0 }));
            Assert.That(sizes.IsDropDownOpen, Is.False);
            Assert.That(sizes.Focusable, Is.False, "the box is the stop, not the drop-down");
        });
    }

    // "Cam" typed, then the list dropped (F4): it opened on the current font, and Enter took that over the typed name.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheListDroppedOverATypedName_OpensOnTheRowThatStartsSo(string theme)
    {
        Use(theme);
        var fonts = new DropDown
        {
            IsEditable = true, SelectedValuePath = "Content",
            Items = { new DropDownItem { Content = "Arial" }, new DropDownItem { Content = "Cambria" } }
        };
        Lay(fonts);
        fonts.SelectedIndex = 0;

        Box(fonts).Text = "Cam";
        fonts.IsDropDownOpen = true;
        Box(fonts).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Enter, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent, OriginalSource = Box(fonts)
        });

        Assert.That(fonts.SelectedIndex, Is.EqualTo(1));
    }

    // A box to find a name in: typing opens the list on the first row that says it anywhere, and Enter takes that row.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ABoxThatFindsAsTyped_OpensOnTyping_OnARowThatSaysItAnywhere(string theme)
    {
        Use(theme);
        var parts = new DropDown
        {
            IsEditable = true, FindsAsTyped = true, SelectedValuePath = "Content",
            Items = { new DropDownItem { Content = "Front axle" }, new DropDownItem { Content = "Rear axle" } }
        };
        Lay(parts);
        parts.SelectedIndex = 0;
        Box(parts).Focus();
        Assert.That(Box(parts).SelectionLength, Is.EqualTo("Front axle".Length), "all it says, selected, to type over");

        Box(parts).Text = "rear";
        Assert.That(parts.IsDropDownOpen, Is.True, "typing opens the list");
        Box(parts).Text = "ar ax";
        Box(parts).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Enter, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent, OriginalSource = Box(parts)
        });

        Assert.Multiple(() =>
        {
            Assert.That(parts.SelectedIndex, Is.EqualTo(1), "found by a part of its name");
            Assert.That(parts.IsDropDownOpen, Is.False);
        });
    }

    // A window made active by a press gives its box the keyboard first, and the press then put the caret down over the
    // selected name: what was typed went into it.
    [Test]
    public void ThePressThatMakesTheWindowActive_LeavesTheNameSelected_AndTheNextPutsTheCaret()
    {
        Use("Fluent");
        var stars = new DropDown { IsEditable = true, FindsAsTyped = true, Items = { "Vega" }, SelectedIndex = 0 };
        Lay(stars);
        Box(stars).Focus();

        var first = Press(stars);
        var selected = Box(stars).SelectionLength;
        var second = Press(stars);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.True, "the first press is taken whole");
            Assert.That(selected, Is.EqualTo("Vega".Length));
            Assert.That(second, Is.False, "the next is the box's own");
        });
    }

    [Test]
    public void APressAfterAKey_PutsTheCaret()
    {
        Use("Fluent");
        var stars = new DropDown { IsEditable = true, FindsAsTyped = true, Items = { "Vega" }, SelectedIndex = 0 };
        Lay(stars);
        Box(stars).Focus();
        Box(stars).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.LeftArrow, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent, OriginalSource = Box(stars)
        });

        Assert.That(Press(stars), Is.False);
    }

    // One Escape: the list closes and the box says what it said before the typing. It took two.
    [Test]
    public void EscapeOverTheOpenList_GivesBackWhatWasShown()
    {
        Use("Fluent");
        var stars = new DropDown { IsEditable = true, FindsAsTyped = true, Items = { "Vega", "Rigel" }, SelectedIndex = 0 };
        var window = new Window { Width = 400, Height = 300, Content = stars, UIContext = _app.UIContext };
        for (var pass = 0; pass < 4; pass++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        Box(stars).Focus();
        Box(stars).Text = "Ri";
        var opened = stars.IsDropDownOpen;
        Box(stars).RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Escape, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent, OriginalSource = Box(stars)
        });

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.True);
            Assert.That(stars.IsDropDownOpen, Is.False);
            Assert.That(Box(stars).Text, Is.EqualTo("Vega"));
            Assert.That(stars.SelectedIndex, Is.Zero);
        });
    }

    private static bool Press(DropDown drop)
    {
        var press = new PointerPressedEventArgs(TreeLoop.Context.Pointers.MousePointer, MouseButtons.Left,
            InputModifiers.LeftMouseButton, 0)
        {
            RoutedEvent = PointerEvents.PreviewPointerPressedEvent,
            Properties = PointerPointProperties.FromMouse(InputModifiers.LeftMouseButton),
        };
        Box(drop).RaiseEvent(press);
        return press.Handled;
    }

    // A space typed into the box is part of the name, not a key that opens the list.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void ASpaceInTheBox_DoesNotOpenTheList(string theme)
    {
        Use(theme);
        var fonts = new DropDown { IsEditable = true, Items = { new DropDownItem { Content = "Times New Roman" } } };
        Lay(fonts);

        var space = new KeyEventArgs(TreeLoop.Context.Keyboard, Key.Space, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent, OriginalSource = Box(fonts)
        };
        Box(fonts).RaiseEvent(space);

        Assert.That(fonts.IsDropDownOpen, Is.False);
    }
}
