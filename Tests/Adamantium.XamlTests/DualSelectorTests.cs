using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A dual selector in each theme's own template: the button drops its two lists, each chooses apart from the
/// other and two-way, a row chooses nothing where it is given, and a missing second list leaves one.</summary>
[TestFixture]
public class DualSelectorTests
{
    private static readonly string[] Sorts = ["Name", "Date", "Size"];
    private static readonly string[] Groups = ["Kind", "Folder"];

    private FakeApp _app;
    private Window _window;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void UseFluent() => Use("Fluent");

    [TearDown]
    public void LetGo() => FocusManager.ResetFocus();

    // The resource manager first: a theme resolves its references against the manager in force while it is built.
    private void Use(string name)
    {
        _app.ResourceManager = new ResourceManager();
        Theme theme = name switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };

        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private DualSelector Shown(DualSelector selector)
    {
        selector.HorizontalAlignment = HorizontalAlignment.Left;
        selector.VerticalAlignment = VerticalAlignment.Top;
        _window = new Window { Width = 800, Height = 600, Content = selector };
        TreeLoop.Of(_window);
        _window.ApplyCurrentTheme();
        Settle();
        FocusManager.Focus(selector, NavigationMethod.Tab);
        Settle();
        return selector;
    }

    private static DualSelector SortAndGroup() => new()
    {
        Content = "View",
        PrimaryHeader = "Sort by",
        PrimaryItemsSource = Sorts,
        PrimarySelectedItem = "Name",
        SecondaryHeader = "Group by",
        SecondaryNoneContent = "None",
        SecondaryItemsSource = Groups,
    };

    private void Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            TreeLoop.Of(_window);
            WindowExtension.UpdateTree(_window);
            _window.PopupLayer.UpdateLayout(new Adamantium.Mathematics.Size<double>(_window.Width, _window.Height));
            TreeLoop.Flush(_window);
        }
    }

    private static bool Press(IInputComponent target, Key key, InputModifiers modifiers = InputModifiers.None)
    {
        var args = new KeyEventArgs(KeyboardDevice.CurrentDevice, key, modifiers, 0) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(args);
        if (args.Handled)
            return true;

        args.RoutedEvent = Keyboard.KeyDownEvent;
        target.RaiseEvent(args);
        return args.Handled;
    }

    private static T Part<T>(DualSelector selector, string name) where T : class =>
        ((Popup)selector.GetTemplateChild("PART_Popup")).FindContentChild(name) as T;

    [Test]
    public void Enter_DropsBothLists_UnderTheirHeaders_WithWhatIsChosen()
    {
        var selector = Shown(SortAndGroup());

        Assert.That(Press(selector, Key.Enter), Is.True);
        Settle();

        var primary = Part<ListBox>(selector, "PART_PrimaryList");
        var secondary = Part<ListBox>(selector, "PART_SecondaryList");
        Assert.Multiple(() =>
        {
            Assert.That(selector.IsDropDownOpen, Is.True);
            Assert.That(primary.Items.Cast<object>(), Is.EqualTo(Sorts));
            Assert.That(primary.SelectedItem, Is.EqualTo("Name"));
            Assert.That(secondary.Items.Cast<object>(), Is.EqualTo(Groups));
            Assert.That(secondary.SelectedItem, Is.Null);
            Assert.That(Part<ContentPresenter>(selector, "PrimaryHeader").Content, Is.EqualTo("Sort by"));
            Assert.That(Part<ContentPresenter>(selector, "SecondaryHeader").Content, Is.EqualTo("Group by"));
            Assert.That(FocusManager.Focused, Is.SameAs(primary), "the keyboard goes to the first list");
        });
    }

    [Test]
    public void APickInEitherList_IsChosen_AndTheListsStayOpen()
    {
        var selector = Shown(SortAndGroup());
        selector.IsDropDownOpen = true;
        Settle();

        Part<ListBox>(selector, "PART_PrimaryList").SelectedItem = "Size";
        Part<ListBox>(selector, "PART_SecondaryList").SelectedItem = "Folder";
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(selector.PrimarySelectedItem, Is.EqualTo("Size"));
            Assert.That(selector.SecondarySelectedItem, Is.EqualTo("Folder"));
            Assert.That(selector.IsDropDownOpen, Is.True);
        });
    }

    [Test]
    public void TheRowChoosingNothing_ClearsItsList_AndIsLitWhileNothingIsChosen()
    {
        var selector = Shown(SortAndGroup());
        selector.SecondarySelectedItem = "Kind";
        selector.IsDropDownOpen = true;
        Settle();
        var none = Part<Button>(selector, "SecondaryNone");
        var lit = none.Background;

        none.Command.Execute(null);
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(selector.SecondarySelectedItem, Is.Null);
            Assert.That(Part<ListBox>(selector, "PART_SecondaryList").SelectedItem, Is.Null);
            Assert.That(none.Content, Is.EqualTo("None"));
            Assert.That(none.Background, Is.Not.SameAs(lit), "chosen, it takes the accent wash");
            Assert.That(Part<Button>(selector, "PrimaryNone").Visibility, Is.EqualTo(Visibility.Collapsed),
                "no content for it, no such row in the first list");
        });
    }

    [Test]
    public void WithoutASecondList_OneListShows()
    {
        var selector = Shown(new DualSelector { Content = "Sort", PrimaryItemsSource = Sorts, SecondaryNoneContent = "None" });
        selector.IsDropDownOpen = true;
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(Part<ListBox>(selector, "PART_SecondaryList").Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(Part<Button>(selector, "SecondaryNone").Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(Part<Border>(selector, "Rule").Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(Part<ContentPresenter>(selector, "PrimaryHeader").Visibility, Is.EqualTo(Visibility.Collapsed));
        });
    }

    [Test]
    public void Escape_F4_AltUp_AndBeingDisabled_CloseIt()
    {
        var selector = Shown(SortAndGroup());

        Press(selector, Key.DownArrow, InputModifiers.LeftAlt);
        Settle();
        var opened = selector.IsDropDownOpen;
        Press(FocusManager.Focused, Key.Escape);
        Settle();
        var escaped = selector.IsDropDownOpen;
        Press(selector, Key.F4);
        Settle();
        var reopened = selector.IsDropDownOpen;
        Press(FocusManager.Focused, Key.F4);
        Settle();
        var closedByF4 = selector.IsDropDownOpen;
        selector.PrimarySelectedItem = "Size";
        Press(selector, Key.Space);
        Settle();
        Press(FocusManager.Focused, Key.UpArrow, InputModifiers.LeftAlt);
        Settle();
        var closedByAltUp = selector.IsDropDownOpen;
        var keptByAltUp = selector.PrimarySelectedItem;
        Press(selector, Key.Enter);
        Settle();
        var openedByEnter = selector.IsDropDownOpen;
        selector.IsEnabled = false;
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.True, "Alt+Down opens it");
            Assert.That(escaped, Is.False, "Escape closes it");
            Assert.That(reopened, Is.True, "F4 opens it");
            Assert.That(closedByF4, Is.False, "F4 in the lists closes them");
            Assert.That(closedByAltUp, Is.False, "Alt+Up in the lists closes them");
            Assert.That(keptByAltUp, Is.EqualTo("Size"), "and chooses nothing on its way out");
            Assert.That(openedByEnter, Is.True, "Enter opens it");
            Assert.That(selector.IsDropDownOpen, Is.False, "disabled, it closes");
        });
    }

    [Test]
    public void AskedToOpenWhileDisabled_ItOpensOnceEnabled()
    {
        var selector = Shown(SortAndGroup());
        var popup = (Popup)selector.GetTemplateChild("PART_Popup");
        selector.IsEnabled = false;
        Settle();

        selector.IsDropDownOpen = true;
        Settle();
        var shownWhileDisabled = popup.IsOpen;
        selector.IsEnabled = true;
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(shownWhileDisabled, Is.False);
            Assert.That(selector.IsDropDownOpen, Is.True, "the ask is kept, not refused");
            Assert.That(popup.IsOpen, Is.True);
        });
    }

    [Test]
    public void LongLists_ScrollWithinTheTallestItGrows()
    {
        var languages = Enumerable.Range(1, 40).Select(i => $"Language {i}").ToArray();
        var selector = Shown(new DualSelector
        {
            Content = "Tracks", PrimaryItemsSource = Sorts, SecondaryItemsSource = languages, MaxDropDownHeight = 200,
        });

        selector.IsDropDownOpen = true;
        Settle();

        var card = Part<ListBox>(selector, "PART_SecondaryList").GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.Multiple(() =>
        {
            Assert.That(card.ActualHeight, Is.LessThanOrEqualTo(200));
            Assert.That(card.ExtentSize.Height, Is.GreaterThan(card.ViewportHeight), "the rest is reached by scrolling");
        });
    }

    [Test]
    public void ItsPeer_IsAButton_ThatExpandsIntoItsLists()
    {
        var selector = Shown(SortAndGroup());
        var peer = (DualSelectorAutomationPeer)selector.GetAutomationPeer();
        var closed = peer.GetChildren().Count;

        peer.Expand();
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(peer.ControlType, Is.EqualTo(AutomationControlType.Button));
            Assert.That(peer.Name, Is.EqualTo("View"));
            Assert.That(closed, Is.Zero);
            Assert.That(peer.ExpandCollapseState, Is.EqualTo(ExpandCollapseState.Expanded));
            Assert.That(peer.GetChildren().Any(child => child.ControlType == AutomationControlType.List), Is.True);
        });
    }

    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void EveryTheme_DropsBothLists(string name)
    {
        Use(name);
        var selector = Shown(SortAndGroup());

        selector.IsDropDownOpen = true;
        Settle();

        Assert.Multiple(() =>
        {
            Assert.That(Part<ListBox>(selector, "PART_PrimaryList").SelectedItem, Is.EqualTo("Name"));
            Assert.That(Part<ListBox>(selector, "PART_SecondaryList").Items.Cast<object>(), Is.EqualTo(Groups));
            Assert.That(Part<Button>(selector, "SecondaryNone").Visibility, Is.EqualTo(Visibility.Visible));
        });
    }
}
