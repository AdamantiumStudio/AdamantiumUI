using System;
using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>Letters typed at a list and a drop-down, and the keys that go far: to the ends, and a page along.</summary>
[TestFixture]
public class ListTypingTests
{
    private static readonly string[] Ports =
        ["Ceres Yard", "Halden", "New Haven", "New York Ring", "Old Harbor", "Vesta Ring", "Vulcan"];

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        var app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(app, null);
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, app);
        var themes = new ThemeManager(app.ResourceManager, () => app.Windows);
        app.ThemeManager = themes;
        var theme = new Adamantium.UI.Themes.FluentTheme.Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static void Lay(MeasurableUIComponent control, double height = 100)
    {
        TreeLoop.Of(control);
        control.ApplyCurrentTheme();
        for (var pass = 0; pass < 3; pass++)
        {
            WindowExtension.UpdateTree(control);
            TreeLoop.Flush(control);
            control.Measure(new Size<double>(200, height));
            control.Arrange(new Rect(0, 0, 200, height));
        }
    }

    private static bool Type(InputUIComponent at, string text)
    {
        var taken = true;
        foreach (var letter in text)
        {
            if (letter == ' ') Press(at, Key.Space);
            var typed = new TextInputEventArgs(letter.ToString())
            {
                RoutedEvent = Keyboard.TextInputEvent, OriginalSource = at
            };
            at.RaiseEvent(typed);
            taken &= typed.Handled;
        }

        return taken;
    }

    private static void Press(InputUIComponent at, Key key) =>
        at.RaiseEvent(new KeyEventArgs(TreeLoop.Context.Keyboard, key, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.KeyDownEvent, OriginalSource = at
        });

    [Test]
    public void LettersTypedAtAList_GoToTheRowThatStartsSo()
    {
        var list = new ListBox { ItemsSource = Ports, SelectedIndex = 0 };
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(Type(list, "new y"), Is.True);
            Assert.That(list.SelectedItem, Is.EqualTo("New York Ring"));
        });
    }

    [Test]
    public void OneLetterAgain_GoesToTheNextRowThatStartsWithIt_AndRound()
    {
        var list = new ListBox { ItemsSource = Ports };
        Lay(list);

        Type(list, "v");
        var first = list.SelectedItem;
        Type(list, "v");
        var second = list.SelectedItem;
        Type(list, "v");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo("Vesta Ring"));
            Assert.That(second, Is.EqualTo("Vulcan"));
            Assert.That(list.SelectedItem, Is.EqualTo("Vesta Ring"));
        });
    }

    [Test]
    public void LettersNoRowStartsWith_AreLeftAlone()
    {
        var list = new ListBox { ItemsSource = Ports, SelectedIndex = 1 };
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(Type(list, "q"), Is.False);
            Assert.That(list.SelectedIndex, Is.EqualTo(1));
        });
    }

    [Test]
    public void AnObject_IsFoundByTheMemberItIsShownBy_AndOneATemplateDraws_ByNothing()
    {
        var ships = new[] { new NamedShip("Meridian", null), new NamedShip("Long Haul", null) };
        var named = new ListBox { ItemsSource = ships, DisplayMemberPath = "Name" };
        var drawn = new ListBox
        {
            ItemsSource = ships,
            ItemTemplate = new Adamantium.UI.Core.Templates.DataTemplate(() =>
                new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = new TextBlock { Text = "ship" } })
        };
        Lay(named);
        Lay(drawn);

        Type(named, "lo");

        Assert.Multiple(() =>
        {
            Assert.That(named.SelectedIndex, Is.EqualTo(1));
            Assert.That(Type(drawn, "n"), Is.False);
        });
    }

    [Test]
    public void HomeEndAndAPage_SelectInAList()
    {
        var list = new ListBox { ItemsSource = Enumerable.Range(1, 200).Select(n => $"Row {n}").ToList(), SelectedIndex = 0 };
        Lay(list, 200);

        Press(list, Key.PageDown);
        Lay(list, 200);
        var page = list.SelectedIndex;
        Press(list, Key.End);
        Lay(list, 200);
        var end = list.SelectedIndex;
        Press(list, Key.PageUp);
        Lay(list, 200);
        var back = list.SelectedIndex;
        Press(list, Key.Home);

        Assert.Multiple(() =>
        {
            Assert.That(page, Is.InRange(3, 12), "as many rows as the list shows");
            Assert.That(end, Is.EqualTo(199));
            Assert.That(back, Is.EqualTo(199 - page));
            Assert.That(list.SelectedIndex, Is.Zero);
        });
    }

    [Test]
    public void AClosedDropDown_ChoosesByLetters()
    {
        var drop = new DropDown { ItemsSource = Ports, SelectedIndex = 0 };
        Lay(drop);

        Type(drop, "new y");

        Assert.Multiple(() =>
        {
            Assert.That(drop.SelectedItem, Is.EqualTo("New York Ring"));
            Assert.That(drop.IsDropDownOpen, Is.False, "the space is part of the name, not the key that opens the list");
        });
    }

    // An enum's values named by a template are found by those names, the values' own names not shown.
    [TestCase(false)]
    [TestCase(true)]
    public void ADropDownOfTemplatedItems_FindsThemByWhatTheTemplateShows(bool open)
    {
        var drop = MakeTemplatedDropDown();
        drop.IsDropDownOpen = open;

        var taken = Type(drop, "shown c");
        if (open)
        {
            Press(drop, Key.Enter);
        }

        Assert.Multiple(() =>
        {
            Assert.That(taken, Is.True);
            Assert.That(drop.SelectedItem, Is.EqualTo(Visibility.Collapsed));
        });
    }

    [Test]
    public void ADropDownOfTemplatedItems_FindsNoneByANameTheTemplateDoesNotShow()
    {
        var drop = MakeTemplatedDropDown();

        Assert.Multiple(() =>
        {
            Assert.That(Type(drop, "c"), Is.False);
            Assert.That(drop.SelectedItem, Is.EqualTo(Visibility.Visible));
        });
    }

    // As the print dialog's collation: one title is the template's own, the other a trigger's.
    [TestCase("apart", false)]
    [TestCase("together", true)]
    public void ADropDownOfTemplatedItems_FindsThemByATextATriggerSets(string typed, bool found)
    {
        var loaded = AumlLoader.Load(
            """
            <DropDown xmlns="http://adamantium/ui" xmlns:x="http://adamantium/ui/xaml/extensions">
                <DropDown.ItemTemplate>
                    <DataTemplate>
                        <StackPanel>
                            <TextBlock x:Name="Title" Text="{Binding StringFormat='Together {0}'}"/>
                        </StackPanel>
                        <DataTemplate.Triggers>
                            <DataTrigger Binding="{Binding}" Value="false">
                                <Setter TargetName="Title" Property="Text" Value="Apart"/>
                            </DataTrigger>
                        </DataTemplate.Triggers>
                    </DataTemplate>
                </DropDown.ItemTemplate>
            </DropDown>
            """);
        Assert.That(loaded.Diagnostics, Is.Empty, string.Join(" | ", loaded.Diagnostics));
        var drop = (DropDown)loaded.Root;
        drop.ItemsSource = new object[] { true, false };
        drop.SelectedIndex = found ? 1 : 0;
        Lay(drop);

        Assert.Multiple(() =>
        {
            Assert.That(Type(drop, typed), Is.True);
            Assert.That(drop.SelectedItem, Is.EqualTo(found));
        });
    }

    // A string that is a key, its template showing the phrase: the phrase finds it, the key does not.
    [Test]
    public void ADropDownOfTemplatedStrings_FindsThemByWhatTheTemplateShows()
    {
        var drop = MakeTemplatedDropDown();
        drop.EnumType = null;
        drop.ItemsSource = new[] { "first", "second" };
        drop.SelectedIndex = 0;

        Assert.Multiple(() =>
        {
            Assert.That(Type(drop, "shown s"), Is.True);
            Assert.That(drop.SelectedItem, Is.EqualTo("second"));
        });
    }

    // Of two texts a row swaps by its item, the one it shows is what letters find it by - as "no graph" of a mixer.
    [Test]
    public void ADropDownOfTemplatedItems_FindsThemByTheTextNotHidden()
    {
        var loaded = AumlLoader.Load(
            """
            <DropDown xmlns="http://adamantium/ui" xmlns:x="http://adamantium/ui/xaml/extensions">
                <DropDown.ItemTemplate>
                    <DataTemplate>
                        <StackPanel>
                            <TextBlock x:Name="Own" Text="{Binding StringFormat='Own {0}'}"/>
                            <TextBlock x:Name="Other" Text="{Binding StringFormat='Other {0}'}"/>
                        </StackPanel>
                        <DataTemplate.Triggers>
                            <DataTrigger Binding="{Binding}" Value="false">
                                <Setter TargetName="Own" Property="Visibility" Value="Collapsed"/>
                            </DataTrigger>
                        </DataTemplate.Triggers>
                    </DataTemplate>
                </DropDown.ItemTemplate>
            </DropDown>
            """);
        Assert.That(loaded.Diagnostics, Is.Empty, string.Join(" | ", loaded.Diagnostics));
        var drop = (DropDown)loaded.Root;
        drop.ItemsSource = new object[] { true, false };
        drop.SelectedIndex = 0;
        Lay(drop);

        Assert.Multiple(() =>
        {
            Assert.That(Type(drop, "other"), Is.True);
            Assert.That(drop.SelectedItem, Is.EqualTo(false));
        });
    }

    // A list as a drop-down: by the phrase its template shows, not by the key.
    [Test]
    public void AListOfTemplatedStrings_FindsThemByWhatTheTemplateShows()
    {
        var list = new ListBox
        {
            ItemsSource = new[] { "first", "second" }, SelectedIndex = 0, ItemTemplate = MakeShownTemplate()
        };
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(Type(list, "shown s"), Is.True);
            Assert.That(list.SelectedItem, Is.EqualTo("second"));
        });
    }

    [Test]
    public void AListOfTemplatedStrings_FindsNoneByAKeyTheTemplateDoesNotShow()
    {
        var list = new ListBox { ItemsSource = new[] { "first", "second" }, ItemTemplate = MakeShownTemplate() };
        Lay(list);

        Assert.That(Type(list, "f"), Is.False);
    }

    // One row reads the items in turn: what a trigger set for one is gone for the next.
    [Test]
    public void ATextATriggerSets_IsNotReadForTheItemAfter()
    {
        var loaded = AumlLoader.Load(
            """
            <ListBox xmlns="http://adamantium/ui" xmlns:x="http://adamantium/ui/xaml/extensions">
                <ListBox.ItemTemplate>
                    <DataTemplate>
                        <StackPanel>
                            <TextBlock x:Name="Title" Text="{Binding StringFormat='Together {0}'}"/>
                        </StackPanel>
                        <DataTemplate.Triggers>
                            <DataTrigger Binding="{Binding}" Value="false">
                                <Setter TargetName="Title" Property="Text" Value="Apart"/>
                            </DataTrigger>
                        </DataTemplate.Triggers>
                    </DataTemplate>
                </ListBox.ItemTemplate>
            </ListBox>
            """);
        Assert.That(loaded.Diagnostics, Is.Empty, string.Join(" | ", loaded.Diagnostics));
        var list = (ListBox)loaded.Root;
        list.ItemsSource = new object[] { "start", false, true };
        list.SelectedIndex = 0;
        Lay(list);

        Assert.Multiple(() =>
        {
            Assert.That(Type(list, "together t"), Is.True);
            Assert.That(list.SelectedItem, Is.EqualTo(true));
        });
    }

    // Built for each of thousands, rows held up every letter.
    [Test]
    public void ALetter_BuildsOneRow_HoweverLongTheList()
    {
        var built = 0;
        var drop = new DropDown
        {
            ItemsSource = Enumerable.Range(0, 1000).ToList(), SelectedIndex = 0,
            ItemTemplate = MakeShownTemplate(() => built++)
        };
        Lay(drop);
        built = 0;

        Assert.Multiple(() =>
        {
            Assert.That(Type(drop, "q"), Is.False);
            Assert.That(built, Is.EqualTo(1));
        });
    }

    private static DropDown MakeTemplatedDropDown()
    {
        var drop = new DropDown
        {
            EnumType = typeof(Visibility), SelectedIndex = 0, ItemTemplate = MakeShownTemplate()
        };
        Lay(drop);
        return drop;
    }

    private static Adamantium.UI.Core.Templates.DataTemplate MakeShownTemplate(Action built = null) => new(() =>
    {
        built?.Invoke();
        var text = new TextBlock();
        var result = new Adamantium.UI.Core.Templates.TemplateResult { RootComponent = text };
        result.AddBinding(text, nameof(TextBlock.Text), new Binding { StringFormat = "Shown {0}" });
        return result;
    });

    [Test]
    public void AnOpenDropDown_LightsByLettersAndFarKeys_AndEnterTakes()
    {
        var drop = new DropDown { ItemsSource = Ports, SelectedIndex = 0 };
        Lay(drop);
        drop.IsDropDownOpen = true;

        Type(drop, "o");
        var before = drop.SelectedIndex;
        Press(drop, Key.Enter);
        var letter = drop.SelectedItem;
        drop.IsDropDownOpen = true;
        Press(drop, Key.End);
        Press(drop, Key.Enter);
        var end = drop.SelectedItem;
        drop.IsDropDownOpen = true;
        Press(drop, Key.Home);
        Press(drop, Key.Enter);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Zero, "lit, not chosen yet");
            Assert.That(letter, Is.EqualTo("Old Harbor"));
            Assert.That(end, Is.EqualTo("Vulcan"));
            Assert.That(drop.SelectedItem, Is.EqualTo("Ceres Yard"));
        });
    }

    [Test]
    public void ARowThatCannotBeChosen_IsPassedByTheLetters()
    {
        var drop = new DropDown
        {
            Items = { new DropDownItem { Content = "Vesta", IsEnabled = false }, new DropDownItem { Content = "Vulcan" } }
        };
        Lay(drop);

        Type(drop, "v");

        Assert.That(drop.SelectedIndex, Is.EqualTo(1));
    }

    // A row that cannot be chosen with the mouse is passed by the keys as well.
    [Test]
    public void ADisabledRow_IsPassedByLettersAndFarKeys()
    {
        var list = new ListBox();
        foreach (var (name, enabled) in new[] { ("Arc", false), ("Bow", true), ("Mercury", false), ("Mars", true), ("Zed", false) })
        {
            list.Items.Add(new ListBoxItem { Content = name, IsEnabled = enabled });
        }

        Lay(list, 400);
        Type(list, "m");
        var typed = list.SelectedIndex;
        Press(list, Key.End);
        var end = list.SelectedIndex;
        Press(list, Key.Home);

        Assert.That((typed, end, list.SelectedIndex), Is.EqualTo((3, 3, 1)));
    }

    // The keys that move through a text are the text's, though the box stands in a row of a list.
    [Test]
    public void FarKeysInATextInsideARow_LeaveTheSelection()
    {
        var box = new TextBox { Text = "note" };
        var list = new ListBox { SelectedIndex = 0 };
        list.Items.Add(new ListBoxItem { Content = box });
        list.Items.Add(new ListBoxItem { Content = "last" });
        list.SelectedIndex = 0;
        Lay(list, 400);

        Press(box, Key.PageDown);

        Assert.That(list.SelectedIndex, Is.EqualTo(0));
    }
}
