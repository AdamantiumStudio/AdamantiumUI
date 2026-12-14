using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Navigation;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Docking;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A panel the keyboard moves the focus into - by Tab or an arrow key - is the one worked in, as a panel
/// touched with the mouse is: the accent goes where the keystrokes now go. Focus given from code without the ring, or put
/// back, is no move.</summary>
[TestFixture]
public class DockingKeyboardFocusTests
{
    private FakeApp _app;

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

    [Test]
    public async Task APanelTheKeyboardFocusComesInto_IsThePaneWorkedIn()
    {
        var field = new TextBox();
        var (window, area, scene, tools) = Layout(new TextBox(), field);
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        area.Activate("Scene");
        await session.WaitForIdleAsync();

        FocusManager.Focus(field, NavigationMethod.Tab);
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(area.ActivePaneId, Is.EqualTo("Inspector"));
            Assert.That(tools.IsActive, Is.True, "its panel wears the accent");
            Assert.That(scene.IsActive, Is.False);
        });
    }

    // A panel put away and shown over the others: its body is drawn apart from the panel, and the focus coming into it
    // makes it the one worked in all the same.
    [Test]
    public async Task APanelShownFromItsStrip_TakesTheAccentWithTheFocus()
    {
        var field = new TextBox();
        var (window, area, _, tools) = Layout(new TextBox(), field);
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        area.ToggleAutoHide(tools);
        await session.WaitForIdleAsync();
        var shown = area.Groups.Single(group => group.Items.OfType<Pane>().Any(pane => pane.Id == "Inspector"));
        area.Reveal(shown);
        await session.WaitForIdleAsync();
        area.Activate("Scene");
        await session.WaitForIdleAsync();

        FocusManager.Focus(field, NavigationMethod.Tab);
        await session.WaitForIdleAsync();

        Assert.That(area.ActivePaneId, Is.EqualTo("Inspector"));
    }

    // A command picked in a menu activates another pane; the menu closes and hands the focus back to the field it was
    // opened from. That is a return, not a move - the pane the command activated keeps the accent.
    [Test]
    public async Task FocusHandedBackAsAPopupCloses_LeavesThePaneACommandActivated()
    {
        var field = new TextBox();
        var item = new Button { Content = "Inspector" };
        var menu = new Popup { Child = item, PlacementTarget = field };
        var (window, area, _, _) = Layout(new Grid { Children = { field, menu } }, new TextBox());
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();

        FocusManager.Focus(field, NavigationMethod.Tab);
        menu.IsOpen = true;
        await session.WaitForIdleAsync();
        FocusManager.Focus(item, NavigationMethod.Tab);
        area.Activate("Inspector");
        menu.IsOpen = false;
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(window.UIContext.Focus.Focused, Is.SameAs(field), "the menu handed the focus back");
            Assert.That(area.ActivePaneId, Is.EqualTo("Inspector"));
        });
    }

    // A toolbar that gives the focus back - Escape in its drop-down - hands it to the field it acts for: a return, the
    // panel touched since keeps the accent.
    [Test]
    public async Task FocusHandedBackByAToolbar_LeavesThePanelTouchedSince()
    {
        var field = new TextBox();
        var box = new DropDown { IsEditable = true, Width = 120 };
        var toolbar = new StackPanel { Children = { box } };
        FocusManager.SetIsFocusScope(toolbar, true);
        FocusManager.SetReturnsFocus(toolbar, true);
        var (window, area, _, _) = Layout(field, new TextBox(), toolbar);
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        FocusManager.Focus(field, NavigationMethod.Tab);
        area.Activate("Inspector");
        var text = (TextBox)box.GetTemplateChild("PART_EditableTextBox");
        FocusManager.Focus(text, NavigationMethod.Mouse);
        await session.WaitForIdleAsync();

        text.RaiseEvent(new KeyEventArgs(window.UIContext.Keyboard, Key.Escape, InputModifiers.None, 0)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        });
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(window.UIContext.Focus.Focused, Is.SameAs(field), "Escape gave the focus back");
            Assert.That(area.ActivePaneId, Is.EqualTo("Inspector"));
        });
    }

    // Focus given from code - a view rebuilt, a field focused as it loads - is nothing the user did: the pane worked in
    // stays the one they chose.
    [Test]
    public async Task FocusGivenFromCode_LeavesThePaneWorkedIn()
    {
        var field = new TextBox();
        var (window, area, scene, _) = Layout(new TextBox(), field);
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        area.Activate("Scene");
        await session.WaitForIdleAsync();

        FocusManager.Focus(field, NavigationMethod.Unspecified);
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(window.UIContext.Focus.Focused, Is.SameAs(field));
            Assert.That(area.ActivePaneId, Is.EqualTo("Scene"));
            Assert.That(scene.IsActive, Is.True);
        });
    }

    // Raised again - by its caption, Alt+Tab - the window puts back the pane it had and the focus it had, the two as
    // they were: a pane a command activated after the keyboard went into another keeps the accent, the focus goes back
    // to the field.
    [Test]
    public async Task AWindowRaisedAgain_PutsBackItsPaneAndItsFocus_AsTheyWere()
    {
        var field = new TextBox();
        var (window, area, scene, _) = Layout(new TextBox(), field);
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        FocusManager.Focus(field, NavigationMethod.Tab);
        area.Activate("Scene");
        await session.WaitForIdleAsync();

        var focus = window.UIContext.Focus;
        window.StopBeingActive(_app);
        window.BecomeActive(_app);
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(focus.Focused, Is.SameAs(field));
            Assert.That(area.ActivePaneId, Is.EqualTo("Scene"));
            Assert.That(scene.IsActive, Is.True);
        });
    }

    // The layout in a window; given a bar, the bar above it.
    private static (Window Window, DockingArea Area, PaneGroup Scene, PaneGroup Tools) Layout(object sceneContent,
        object inspectorContent, StackPanel bar = null)
    {
        var scene = new PaneGroup { Zone = DockZone.Center };
        scene.Items.Add(new Pane { Id = "Scene", Header = "Scene", Kind = PaneKind.Document, Content = sceneContent });
        var tools = new PaneGroup { Zone = DockZone.Right };
        tools.Items.Add(new Pane { Id = "Inspector", Header = "Inspector", Kind = PaneKind.Tool, Content = inspectorContent });
        var area = new DockingArea { Children = { scene, tools } };
        object content = area;
        if (bar != null)
        {
            Grid.SetRow(area, 1);
            var grid = new Grid { Children = { bar, area } };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition());
            content = grid;
        }

        var window = new Window { Width = 1000, Height = 700, ClientWidth = 1000, ClientHeight = 700, Content = content };
        return (window, area, scene, tools);
    }
}
