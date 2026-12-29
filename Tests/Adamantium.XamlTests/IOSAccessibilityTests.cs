using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Apple.Foundation;
using Adamantium.Core.DependencyInjection;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Platforms.Apple;
using Adamantium.UI.Platforms.IOS.Accessibility;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A window as VoiceOver on an iPad goes over it: what it stops at and in which order, what it says there,
/// what its gestures do, and what it is told of.</summary>
[TestFixture]
public class IOSAccessibilityTests
{
    private FakeApp _app;
    private Window _window;
    private IOSAccessibility _accessibility;
    private TellerRecorder _teller;
    private SteppedClock _clock;
    private bool _isVoiceOverOn;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void Fresh()
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;

        var theme = new Fluent();
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TearDown]
    public void LetGo() => _accessibility?.Dispose();

    [Test]
    public void TheElements_AreReadInOrder_WithNoPanelsBetween()
    {
        Show(new Border
        {
            Child = Stack(new TextBlock { Text = "Hello" }, new Button { Content = "Save" },
                new Border { Child = new CheckBox { Content = "Wrap", IsChecked = true } })
        });

        var nodes = _accessibility.Read().Children;

        Assert.Multiple(() =>
        {
            Assert.That(nodes.Select(node => node.Label), Is.EqualTo(new[] { "Hello", "Save", "Wrap" }));
            Assert.That(nodes.Select(node => node.IsElement), Is.All.True);
            Assert.That(nodes[0].Traits, Is.EqualTo(UIAccessibilityTraits.StaticText));
            Assert.That(nodes[1].Traits, Is.EqualTo(UIAccessibilityTraits.Button));
            Assert.That(nodes[2].Traits, Is.EqualTo(UIAccessibilityTraits.Button | UIAccessibilityTraits.ToggleButton));
            Assert.That(nodes[2].Value, Is.EqualTo("1"));
        });
    }

    [Test]
    public void WhatIsNotSeen_IsNotRead()
    {
        Show(Stack(new Button { Content = "Shown" },
            new Button { Content = "Collapsed", Visibility = Visibility.Collapsed },
            new StackPanel { Visibility = Visibility.Collapsed, Children = { new Button { Content = "Inside" } } }));

        Assert.That(Labels(), Is.EqualTo(new[] { "Shown" }));
    }

    [Test]
    public void AnElementThatIsOff_SaysSo_AndIsNotPressed()
    {
        Show(new Button { Content = "Save", IsEnabled = false });
        var save = _accessibility.Read().Children.Single();

        Assert.Multiple(() =>
        {
            Assert.That(save.Traits.HasFlag(UIAccessibilityTraits.NotEnabled), Is.True);
            Assert.That(_accessibility.Press(save), Is.False);
        });
    }

    [Test]
    public void AFieldOfText_IsLeftToATouch_AndAPasswordIsNotTold()
    {
        Show(Stack(new TextBox { Text = "Kyiv", Placeholder = "City" }, new PasswordBox { Password = "secret" }));
        var nodes = _accessibility.Read().Children;

        Assert.Multiple(() =>
        {
            Assert.That(nodes.Select(node => node.TakesText), Is.EqualTo(new[] { true, true }));
            Assert.That(nodes[0].Label, Is.EqualTo("City"));
            Assert.That(nodes[0].Value, Is.EqualTo("Kyiv"));
            Assert.That(nodes[1].Value, Is.Empty);
            Assert.That(_accessibility.Press(nodes[0]), Is.False, "the touch brings the keyboard");
        });
    }

    [Test]
    public void ATextOfAField_IsReadByParts_AndTypedInto_OnlyWithTheKeyboard()
    {
        var box = new TextBox { Text = "Hello world", Width = 300 };
        Show(Stack(box, new PasswordBox { Password = "secret" }));
        var fields = _accessibility.Read().Children;
        var typed = new TypedRecorder();
        var text = new IOSAccessibleText(fields[0].Peer, _window, typed);
        var secret = new IOSAccessibleText(fields[1].Peer, _window, typed);

        text.Select(new NSRange(6, 5));
        text.Insert("Kyiv");

        Assert.Multiple(() =>
        {
            Assert.That(text.Part(new NSRange(6, 5)), Is.EqualTo("world"));
            Assert.That(text.Part(new NSRange(9, 50)), Is.EqualTo("ld"), "no further than the text goes");
            Assert.That((box.SelectionStart, box.SelectionLength), Is.EqualTo((6, 5)));
            Assert.That(typed.Typed, Is.Empty, "the keyboard is elsewhere");
            Assert.That(secret.Text, Is.Empty);
        });
    }

    [Test]
    public void APress_And_AStep_DoWhatTheElementDoes()
    {
        var check = new CheckBox { Content = "Wrap" };
        var slider = new Slider { Minimum = 0, Maximum = 10, Value = 4, SmallChange = 2, Width = 200 };
        Show(Stack(check, slider));
        var nodes = _accessibility.Read().Children;

        var isPressed = _accessibility.Press(nodes[0]);
        _accessibility.Step(nodes[1], 1);
        Lay();

        Assert.Multiple(() =>
        {
            Assert.That(isPressed, Is.True);
            Assert.That(check.IsChecked, Is.True);
            Assert.That(nodes[1].Traits.HasFlag(UIAccessibilityTraits.Adjustable), Is.True);
            Assert.That(slider.Value, Is.EqualTo(6));
            Assert.That(nodes[1].Value, Is.EqualTo("6"));
        });
    }

    [Test]
    public void AListOfMany_GoesOnPastItsMadeItems()
    {
        var list = new ListBox { ItemsSource = Rows(2000), Height = 300 };
        Show(list);
        var node = _accessibility.Read().Children.Single();
        var last = node.Children[^1];
        var made = node.Children.Count;

        _accessibility.Enter(last);
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(node.ContainerType, Is.EqualTo(UIAccessibilityContainerType.List));
            Assert.That(made, Is.LessThan(100), "the rows in sight, and one more");
            Assert.That(last.IsUnmade, Is.True);
            Assert.That(_teller.Told, Does.Contain("LayoutChanged"));
            Assert.That(_teller.Target?.Label, Is.EqualTo(last.Label), "VoiceOver goes on to the row now made");
            Assert.That(_teller.Target?.IsUnmade, Is.False);
            Assert.That(_teller.Tree.Children.Single().Children[0].IsUnmade, Is.True, "and there is a way back");
        });
    }

    [Test]
    public void AnItemWithAButton_IsRead_AndThenItsButton()
    {
        var list = new ListBox { Width = 400, Height = 200 };
        list.Items.Add(new ListBoxItem
        {
            Content = Stack(new TextBlock { Text = "Radio" }, new TextBlock { Text = "Jazz" },
                new Button { Content = "Play" })
        });
        Show(list);
        var items = _accessibility.Read().Children.Single().Children;

        Assert.Multiple(() =>
        {
            Assert.That(items.Select(node => node.IsElement), Is.All.True);
            Assert.That(items.Select(node => node.Label), Is.EqualTo(new[] { "Radio, Jazz", "Play" }));
        });
    }

    [Test]
    public void ATable_IsReadByCells_AndItsRowOpensFromTheFirst()
    {
        var parts = Enumerable.Range(0, 500).Select(index => new PartNode($"P-{index}", new PartNode($"P-{index}.1")));
        var grid = new TreeDataGrid
        {
            Height = 300, Width = 400, ChildrenPath = nameof(PartNode.Children), ItemsSource = parts.ToList()
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Code", Binding = new Binding(nameof(PartNode.Code)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Size", Binding = new Binding(nameof(PartNode.Size)) });
        Show(grid);
        var table = _accessibility.Read().Children.Single();
        var cell = table.Children.First(node => node.Label == "P-0");
        var last = table.Children.Last(node => node.IsUnmade);
        var status = cell.ExpandedStatus;

        _accessibility.SwitchExpanded(cell);
        Lay();
        var opened = cell.ExpandedStatus;
        _accessibility.Enter(last);
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(table.ContainerType, Is.EqualTo(UIAccessibilityContainerType.DataTable));
            Assert.That(table.Children.Select(node => node.IsElement), Is.All.True, "no rows between");
            Assert.That(status, Is.EqualTo(UIAccessibilityExpandedStatus.Collapsed));
            Assert.That(cell.OpensApart, Is.True);
            Assert.That(opened, Is.EqualTo(UIAccessibilityExpandedStatus.Expanded));
            Assert.That(_teller.Target?.IsUnmade, Is.False);
            Assert.That(AccessiblePeers.IsCell(_teller.Target?.Peer), Is.True, "on to the first cell of the row made");
        });
    }

    [Test]
    public void ATreesRows_FollowTheirBranch_OneAfterAnother()
    {
        var tree = new TreeView
        {
            Height = 300,
            ItemTemplate = new HierarchicalDataTemplate(() =>
            {
                var title = new TextBlock();
                title.SetBinding(TextBlock.TextProperty, new Binding(nameof(PartNode.Code)));
                return new TemplateResult { RootComponent = title };
            })
            {
                ItemsSource = new Binding(nameof(PartNode.Children))
            },
            ItemsSource = new List<PartNode> { new("Animals", new PartNode("Cat"), new PartNode("Dog")), new("Plants") }
        };
        Show(tree);
        var branch = _accessibility.Read().Children.Single().Children[0];

        _accessibility.SwitchExpanded(branch);
        Lay();
        var rows = _accessibility.Read().Children.Single().Children;

        Assert.That(rows.Select(node => node.Label), Is.EqualTo(new[] { "Animals", "Cat", "Dog", "Plants" }));
    }

    [Test]
    public void WhatIsScrolledAway_IsAtTheEdge_AndIsBroughtBack()
    {
        var far = new Button { Content = "Far", Height = 40, Margin = new Thickness(0, 2000, 0, 0) };
        var viewer = new ScrollViewer { Height = 300, Content = Stack(new Button { Content = "Near" }, far) };
        Show(viewer);
        var node = _accessibility.Read().Children.Single(found => found.Label == "Far");
        var place = _accessibility.FindPlace(node);

        _accessibility.Enter(node);
        Lay();
        var brought = _accessibility.FindPlace(node);

        Assert.Multiple(() =>
        {
            Assert.That(place.IsEmpty, Is.False);
            Assert.That(place.Height, Is.EqualTo(1).Within(0.01));
            Assert.That(brought.Height, Is.EqualTo(40).Within(1));
        });
    }

    [Test]
    public void ThreeFingers_ScrollByAView_AndTellThePage()
    {
        var viewer = new ScrollViewer
        {
            Height = 300, VerticalAlignment = VerticalAlignment.Top,
            Content = Stack(new Button { Content = "Top", Height = 100 }, new Border { Height = 800 })
        };
        Show(viewer);
        var top = _accessibility.Read().Children[0];

        var isScrolled = _accessibility.Scroll(top, UIAccessibilityScrollDirection.Down);
        Lay();

        Assert.Multiple(() =>
        {
            Assert.That(isScrolled, Is.True);
            Assert.That(viewer.ScrollOffset.Y, Is.EqualTo(300).Within(2));
            Assert.That(_teller.Told, Does.Contain("Page 2 of 3"));
            Assert.That(_accessibility.Scroll(top, UIAccessibilityScrollDirection.Left), Is.False);
        });
    }

    [Test]
    public void AnOpenDropDown_IsAllThereIs_AndClosed_GivesTheWindowBack()
    {
        var plan = new DropDown { ItemsSource = Rows(500), Width = 200 };
        Show(Stack(new Button { Content = "Save" }, plan));
        var box = _accessibility.Read().Children[1];
        _accessibility.Enter(box);

        _accessibility.Press(box);
        Lay();
        _accessibility.TellChanges();
        var opened = _teller.Tree.Children.ToList();
        var openedAt = _teller.Target;

        _accessibility.Press(opened[2]);
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(opened.Take(3).Select(node => node.Label), Is.EqualTo(new[] { "Row 0", "Row 1", "Row 2" }));
            Assert.That(opened[^1].IsUnmade, Is.True, "the list goes on past what is in sight");
            Assert.That(openedAt, Is.SameAs(opened[0]));
            Assert.That(plan.SelectedItem, Is.EqualTo("Row 2"));
            Assert.That(_teller.Told, Is.EqualTo(new[] { "ScreenChanged", "ScreenChanged" }));
            Assert.That(_teller.Target?.Peer, Is.SameAs(box.Peer), "back to where VoiceOver was");
        });
    }

    [Test]
    public void AContextMenu_IsOfferedAsAnAction_AndRead()
    {
        var menu = new ContextMenu { Items = { new MenuItem { Header = "Copy" }, new MenuItem { Header = "Paste" } } };
        Show(new Button { Content = "Save", ContextMenu = menu });
        var save = _accessibility.Read().Children.Single();

        _accessibility.ShowMenu(save);
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(save.HasMenu, Is.True);
            Assert.That(_teller.Told, Is.EqualTo(new[] { "ScreenChanged" }));
            Assert.That(Labels(), Is.EqualTo(new[] { "Copy", "Paste" }));
        });
    }

    [Test]
    public void ACalendarsBlankDays_AreNotStoppedAt()
    {
        Show(new Calendar { DisplayDate = new DateTime(2026, 12, 1), MonthsShown = 2 });

        var stops = Stops(_accessibility.Read().Children);

        Assert.Multiple(() =>
        {
            Assert.That(stops, Has.Count.GreaterThan(61), "the days of both months");
            Assert.That(stops.Where(node => node.Label.Length == 0), Is.Empty);
        });
    }

    [Test]
    public void OnceNothingLooks_NothingIsHeldNorTold()
    {
        Show(new Button { Content = "Save" });
        _accessibility.Read();
        _isVoiceOverOn = false;
        _clock.Advance(TimeSpan.FromMinutes(2));

        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(_teller.Told, Is.EqualTo(new[] { "LayoutChanged" }), "whoever still looks asks anew");
            Assert.That(_teller.Tree.Children, Is.Empty);
        });
    }

    [Test]
    public void WhatStaysAsItWas_IsNotTold()
    {
        Show(new Button { Content = "Save" });
        _accessibility.Read();

        _window.InvalidateMeasure();
        Lay();
        _accessibility.TellChanges();

        Assert.That(_teller.Told, Is.Empty);
    }

    [Test]
    public void AModalDialog_IsAllThereIs_AndWhatChangesInIt_IsTold()
    {
        Show(new Button { Content = "Delete" });
        var delete = _accessibility.Read().Children.Single();
        _accessibility.Enter(delete);
        var answers = Stack(new Button { Content = "Yes" });
        var dialog = new OverlayWindow { IsModal = true, Content = answers, Width = 300, Height = 200 };

        OverlayWindowManager.GetFor(_window).Show(dialog);
        Lay();
        _accessibility.TellChanges();
        var opened = _teller.Told.ToList();
        var labels = Stops(_teller.Tree.Children).Select(node => node.Label).ToList();

        answers.Children.Add(new Button { Content = "No" });
        Lay();
        _accessibility.TellChanges();
        var changed = _teller.Told.Skip(opened.Count).ToList();
        var labelsAfter = Stops(_teller.Tree.Children).Select(node => node.Label).ToList();

        dialog.Close();
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.EqualTo(new[] { "ScreenChanged" }));
            Assert.That(labels, Does.Contain("Yes").And.Not.Contain("Delete"));
            Assert.That(changed, Is.EqualTo(new[] { "LayoutChanged" }));
            Assert.That(labelsAfter, Does.Contain("No"));
            Assert.That(_teller.Told[^1], Is.EqualTo("ScreenChanged"));
            Assert.That(_teller.Target?.Peer, Is.SameAs(delete.Peer), "back to where VoiceOver was");
        });
    }

    [Test]
    public void TheKeyboard_IsFollowed_InTheWindowAndInADialog()
    {
        var name = new TextBox { Text = "Kyiv" };
        var answer = new Button { Content = "No" };
        var answers = Stack(new Button { Content = "Yes" }, answer);
        Show(Stack(new Button { Content = "Save" }, name));
        _accessibility.Read();

        name.Focus();
        _accessibility.TellChanges();
        var inWindow = _teller.Target;
        var dialog = new OverlayWindow { IsModal = true, Content = answers, Width = 300, Height = 200 };
        OverlayWindowManager.GetFor(_window).Show(dialog);
        Lay();
        _accessibility.TellChanges();
        _accessibility.Enter(_teller.Tree.FindFirstElement());
        answer.Focus();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(inWindow?.Peer, Is.SameAs(name.GetAutomationPeer()));
            Assert.That(_teller.Target?.Peer, Is.SameAs(answer.GetAutomationPeer()));
        });
        dialog.Close();
    }

    [Test]
    public void TheRibbonsMenu_ThatTakesTheWindow_IsAllThereIs()
    {
        var menu = new RibbonApplicationMenu { Header = "File", IsBackstage = true };
        menu.Items.Add(new RibbonApplicationMenuItem { Content = "Open", PageContent = "Recent files" });
        Show(Stack(new Ribbon { ApplicationMenu = menu }, new Button { Content = "Save" }));
        _accessibility.Read();

        menu.IsOpen = true;
        Lay();
        _accessibility.TellChanges();
        var labels = Stops(_teller.Tree.Children).Select(node => node.Label).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(_teller.Told, Is.EqualTo(new[] { "ScreenChanged" }));
            Assert.That(labels, Does.Contain("Open").And.Not.Contain("Save"));
        });
    }

    [Test]
    public void AQuestionBeforeTheTelling_DoesNotLoseThePlaceToGoBackTo()
    {
        var plan = new DropDown { ItemsSource = Rows(5), Width = 200 };
        Show(Stack(new Button { Content = "Save" }, plan));
        var box = _accessibility.Read().Children[1];
        _accessibility.Enter(box);

        plan.IsDropDownOpen = true;
        Lay();
        _accessibility.Enter(_accessibility.Read().Children[1]);
        _accessibility.TellChanges();
        var stayedAt = _teller.Target?.Label;
        plan.IsDropDownOpen = false;
        Lay();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(stayedAt, Is.EqualTo("Row 1"), "VoiceOver is in the list already");
            Assert.That(_teller.Target?.Peer, Is.SameAs(box.Peer));
        });
    }

    [Test]
    public void WhatMoves_IsToldOf_OnceItStands()
    {
        var save = new Button { Content = "Save", HorizontalAlignment = HorizontalAlignment.Left };
        Show(Stack(save));
        _accessibility.Enter(_accessibility.Read().Children.Single());

        for (var step = 1; step <= 3; step++)
        {
            save.Margin = new Thickness(step * 10, 0, 0, 0);
            Lay();
            _accessibility.TellChanges();
        }

        var moving = _teller.Told.Count;
        _accessibility.TellChanges();
        _accessibility.TellChanges();

        Assert.Multiple(() =>
        {
            Assert.That(moving, Is.Zero);
            Assert.That(_teller.Told, Is.EqualTo(new[] { "LayoutChanged" }));
        });
    }

    [Test]
    public void ADropDownThatIsTypedInto_IsTouched_AndOpensByAnAction()
    {
        Show(new DropDown { ItemsSource = Rows(5), IsEditable = true, Width = 200 });

        var box = _accessibility.Read().Children.Single();

        Assert.Multiple(() =>
        {
            Assert.That(box.TakesText, Is.True);
            Assert.That(box.CanPress, Is.False);
            Assert.That(box.OpensApart, Is.True);
            Assert.That(box.Traits, Is.EqualTo(UIAccessibilityTraits.None), "a field, not a button");
            Assert.That(AccessiblePeers.TextOf(box.Peer), Is.Not.Null, "its text is read by letters");
        });
    }

    [Test]
    public void LetGoOf_ItFollowsNothingMore()
    {
        Show(new Button { Content = "Save" });
        var wasListening = AutomationEvents.IsListening;
        _accessibility.Read();
        var isListening = AutomationEvents.IsListening;

        _accessibility.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(isListening, Is.True);
            Assert.That(AutomationEvents.IsListening, Is.EqualTo(wasListening));
            Assert.That(wasListening, Is.False, "nothing listens until it is asked");
        });
    }

    [Test]
    public void ADatePicker_IsPressed_AsNoTextIsTypedIntoIt()
    {
        Show(new DatePicker { Width = 200 });

        var date = _accessibility.Read().Children.Single();

        Assert.Multiple(() =>
        {
            Assert.That(date.TakesText, Is.False);
            Assert.That(date.CanPress, Is.True);
        });
    }

    [Test]
    public void AMenuOpenedAnew_StartsFromItsFirstItem()
    {
        var first = new DropDown { ItemsSource = Rows(5), Width = 200 };
        var second = new DropDown { ItemsSource = Rows(3), Width = 200 };
        Show(Stack(first, second));
        _accessibility.Read();

        first.IsDropDownOpen = true;
        Lay();
        _accessibility.Enter(_accessibility.Read().Children[3]);
        _accessibility.TellChanges();
        first.IsDropDownOpen = false;
        second.IsDropDownOpen = true;
        Lay();
        _accessibility.TellChanges();
        second.IsDropDownOpen = false;
        first.IsDropDownOpen = true;
        Lay();
        _accessibility.TellChanges();

        Assert.That(_teller.Target?.Label, Is.EqualTo("Row 0"));
    }

    private static List<string> Rows(int count) => Enumerable.Range(0, count).Select(index => $"Row {index}").ToList();

    private static StackPanel Stack(params IMeasurableComponent[] children)
    {
        var stack = new StackPanel();
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return stack;
    }

    private static List<IOSAccessibilityNode> Stops(IEnumerable<IOSAccessibilityNode> nodes) =>
        nodes.SelectMany(node => node.IsElement ? [node] : Stops(node.Children)).ToList();

    private List<string> Labels() => _accessibility.Read().Children.Select(node => node.Label).ToList();

    private void Show(UIComponent content)
    {
        // With no caption, as a window that fills an iPad.
        _window = new Window
        {
            Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, UseCustomChrome = false, Content = content
        };
        _teller = new TellerRecorder();
        _clock = new SteppedClock();
        _isVoiceOverOn = true;
        Lay();
        _accessibility = new IOSAccessibility(new AccessibleWindow(_window.GetAutomationPeer),
            new AssistiveAttention(() => _isVoiceOverOn, _clock), _window, _teller);
    }

    private void Lay()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Of(_window);
            _window.ApplyCurrentTheme();
            TreeLoop.Of(_window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
            _window.LayoutPopups();
        }
    }
}
