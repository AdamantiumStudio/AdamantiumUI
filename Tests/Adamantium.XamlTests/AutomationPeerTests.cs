using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Adamantium.Core.Commands;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Localization;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// Controls describe themselves to automation through peers: what they are, what they are called, which id finds them,
/// and what can be done with them - by the same path a click or a keystroke takes. Built under a theme, so a button's
/// template is there to be looked past.
/// </summary>
[TestFixture]
public class AutomationPeerTests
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

    private static Window Shown(UIComponent content)
    {
        var window = new Window { Width = 800, Height = 600, ClientWidth = 800, ClientHeight = 600, Content = content };
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
            window.LayoutPopups();
        }

        return window;
    }

    [Test]
    public void TheTree_LooksThroughPanels_AndNotIntoAButtonsTemplate()
    {
        var save = new Button { Content = "Save" };
        var hello = new TextBlock { Text = "Hello" };
        var wrap = new CheckBox { Content = "Wrap" };
        var stack = new StackPanel();
        stack.Children.Add(save);
        stack.Children.Add(hello);
        stack.Children.Add(wrap);
        var host = new ContentControl { Content = new Border { Child = stack } };
        Shown(host);

        var children = host.GetAutomationPeer().GetChildren();
        AutomationControlType[] types = [AutomationControlType.Button, AutomationControlType.Text, AutomationControlType.CheckBox];
        string[] names = ["Save", "Hello", "Wrap"];

        Assert.Multiple(() =>
        {
            Assert.That(children.Select(peer => peer.ControlType), Is.EqualTo(types));
            Assert.That(children.Select(peer => peer.Name), Is.EqualTo(names));
            Assert.That(save.GetAutomationPeer().GetChildren(), Is.Empty, "the label of its template is its name, not a child");
            Assert.That(save.GetAutomationPeer().GetParent(), Is.SameAs(host.GetAutomationPeer()),
                "the panel and the border have no peer of their own");
        });
    }

    [Test]
    public void TheId_IsTheElementsName_UnlessOneIsGiven()
    {
        var named = new Button { Name = "SaveButton", Content = "Save" };
        var given = new Button { Name = "Other", Content = "Open" };
        AutomationProperties.SetAutomationId(given, "Open");

        Assert.Multiple(() =>
        {
            Assert.That(named.GetAutomationPeer().AutomationId, Is.EqualTo("SaveButton"));
            Assert.That(given.GetAutomationPeer().AutomationId, Is.EqualTo("Open"));
        });
    }

    [Test]
    public void AGivenName_OverridesTheContent()
    {
        var button = new Button { Content = "X" };
        AutomationProperties.SetName(button, "Close");

        Assert.That(button.GetAutomationPeer().Name, Is.EqualTo("Close"));
    }

    [Test]
    public void Invoke_DoesWhatAClickDoes()
    {
        var command = new Counting();
        var clicked = 0;
        var button = new Button { Content = "Run", Command = command };
        button.Click += (_, _) => clicked++;
        Shown(button);

        ((IInvokeProvider)button.GetAutomationPeer().GetPattern(PatternId.Invoke)).Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(command.Runs, Is.EqualTo(1), "the command ran");
            Assert.That(clicked, Is.EqualTo(1), "and Click was raised");
        });
    }

    [Test]
    public void AnItemWithNoElement_IsNotCalledByItsTypeName()
    {
        List<object> items = [new WindowCommand { Label = "Help" }, "Open"];
        var menu = new ContextMenu { ItemsSource = items };

        var names = menu.GetAutomationPeer().GetChildren().Select(child => child.Name).ToList();

        Assert.That(names, Is.EqualTo(new List<string> { string.Empty, "Open" }),
            "an item with no text of its own was called by the name of its class");
    }

    [Test]
    public void ARibbonRadioButton_IsAChoiceSelectedAsAPressSelectsIt_AndCannotBeToggledOff()
    {
        var select = new RibbonRadioButton { Content = "Select", GroupName = "Tool", IsChecked = true };
        var move = new RibbonRadioButton { Content = "Move", GroupName = "Tool" };
        var group = new RibbonGroup { Header = "Tools" };
        group.Items.Add(select);
        group.Items.Add(move);
        Shown(group);
        var peer = move.GetAutomationPeer();

        ((ISelectionItemProvider)peer.GetPattern(PatternId.SelectionItem)).Select();

        Assert.Multiple(() =>
        {
            Assert.That(peer.ControlType, Is.EqualTo(AutomationControlType.RadioButton));
            Assert.That(peer.Name, Is.EqualTo("Move"));
            Assert.That(move.IsChecked, Is.True);
            Assert.That(select.IsChecked, Is.False, "the tool chosen before stayed checked");
            Assert.That(((ISelectionItemProvider)select.GetAutomationPeer()).IsSelected, Is.False);
            Assert.That(peer.GetPattern(PatternId.Toggle), Is.Null, "a choice is never toggled off");
        });
    }

    [Test]
    public void AToggleButton_Toggles_AndIsNotInvoked()
    {
        var box = new CheckBox { Content = "Wrap" };
        Shown(box);
        var peer = box.GetAutomationPeer();

        ((IToggleProvider)peer.GetPattern(PatternId.Toggle)).Toggle();

        Assert.Multiple(() =>
        {
            Assert.That(box.IsChecked, Is.True);
            Assert.That(((IToggleProvider)peer).ToggleState, Is.EqualTo(ToggleState.On));
            Assert.That(peer.GetPattern(PatternId.Invoke), Is.Null);
        });
    }

    [Test]
    public void SetValue_WritesTheText_AndTheBindingKeepsFollowing()
    {
        var model = new Model { Text = "before" };
        var box = new TextBox { DataContext = model };
        box.SetBinding(TextBox.TextProperty, new Binding(nameof(Model.Text)));
        Shown(box);
        var value = (IValueProvider)box.GetAutomationPeer().GetPattern(PatternId.Value);

        value.SetValue("typed");
        TreeLoop.Flush(box);
        Assert.That(model.Text, Is.EqualTo("typed"), "written back to the source");

        model.Text = "changed";
        TreeLoop.Flush(box);
        Assert.That(value.Value, Is.EqualTo("changed"), "and the binding was not cut");
    }

    [Test]
    public void Select_SelectsTheTab()
    {
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "One" });
        tabs.Items.Add(new TabItem { Header = "Two" });
        Shown(tabs);
        var peer = tabs.GetAutomationPeer();
        var two = peer.GetChildren().Single(child => child.Name == "Two");

        ((ISelectionItemProvider)two.GetPattern(PatternId.SelectionItem)).Select();
        AutomationPeer[] selected = [two];

        Assert.Multiple(() =>
        {
            Assert.That(tabs.SelectedIndex, Is.EqualTo(1));
            Assert.That(((ISelectionProvider)peer.GetPattern(PatternId.Selection)).GetSelection(), Is.EqualTo(selected));
            Assert.That(((ISelectionItemProvider)two).SelectionContainer, Is.SameAs(peer));
        });
    }

    [Test]
    public void ACommandInTheQuickAccessBar_IsFoundByItsId()
    {
        var window = new Window
        {
            Width = 800,
            Height = 600,
            ClientWidth = 800,
            ClientHeight = 600,
            Content = new RibbonQuickAccess
            {
                Placement = RibbonQuickAccessPlacement.BelowRibbon,
                ItemsSource = new List<WindowCommand> { new() { AutomationId = "QuickSave", ToolTip = "Save" } }
            }
        };
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        var found = Descendants(window.GetAutomationPeer()).Select(peer => $"{peer.ControlType} {peer.AutomationId}");

        Assert.That(found, Does.Contain($"{AutomationControlType.Button} QuickSave"));
    }

    [Test]
    public void ACaptionCommand_IsFoundByItsId_AndCalledByItsLabel()
    {
        var window = new Window
        {
            Width = 800,
            Height = 600,
            ClientWidth = 800,
            ClientHeight = 600,
            RightWindowCommands = new List<WindowCommand> { new() { AutomationId = "OpenRibbon", Label = "Ribbon" } }
        };
        for (var i = 0; i < 3; i++)
        {
            TreeLoop.Of(window);
            window.ApplyCurrentTheme();
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
            TreeLoop.Flush(window);
        }

        var command = Descendants(window.GetAutomationPeer()).Single(peer => peer.AutomationId == "OpenRibbon");

        Assert.Multiple(() =>
        {
            Assert.That(command.ControlType, Is.EqualTo(AutomationControlType.Button));
            Assert.That(command.Name, Is.EqualTo("Ribbon"));
        });
    }

    [Test]
    public void TabsMadeFromData_TakeTheirIdsFromTheItemContainerStyle()
    {
        var style = new Style { Selector = new StyleSelector { Types = { typeof(TabItem) } } };
        style.Setters.Add(new Setter("AutomationProperties.AutomationId", new Binding(nameof(Page.Key))));
        var tabs = new TabControl { ItemContainerStyle = style };
        tabs.ItemsSource = new List<Page> { new() { Key = "Buttons" }, new() { Key = "Docking" } };
        Shown(tabs);

        var ids = tabs.GetAutomationPeer().GetChildren().OfType<TabItemAutomationPeer>().Select(tab => tab.AutomationId);
        string[] expected = ["Buttons", "Docking"];

        Assert.That(ids, Is.EqualTo(expected));
    }

    // A virtualizing strip lists the tabs it has not made as stand-ins; a reader hears them by the name their tab will
    // have, not as blanks (24.11: on AT-SPI every gallery tab past the first twelve had no name).
    // ...a binding read off the item, or a phrase whose key is - as the gallery names its tabs.
    [TestCase(false)]
    [TestCase(true)]
    public void TabsAVirtualizingStripHasNotMade_TakeTheirNamesFromTheItemContainerStyle(bool localized)
    {
        var style = new Style { Selector = new StyleSelector { Types = { typeof(TabItem) } } };
        BindingBase name = localized
            // No table yet: the phrase is its key, said as it is.
            ? new Localize { TableSource = new Binding { Source = string.Empty }, KeySource = new Binding(nameof(Page.Key)) }
            : new Binding(nameof(Page.Key));
        style.Setters.Add(new Setter("AutomationProperties.Name", name));
        var tabs = new TabControl { ItemContainerStyle = style, IsVirtualizing = true, TabWidth = 100 };
        var pages = Enumerable.Range(0, 40).Select(i => new Page { Key = $"Page {i}" }).ToList();
        tabs.ItemsSource = pages;
        Shown(tabs);

        var listed = tabs.GetAutomationPeer().GetChildren().Where(peer => peer.ControlType == AutomationControlType.TabItem)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(tabs.ItemContainerGenerator.RealizedCount, Is.LessThan(pages.Count), "some tabs are not made");
            Assert.That(listed.Select(peer => peer.Name), Is.EqualTo(pages.Select(page => page.Key)));
        });
    }

    [Test]
    public void ACollapsedElement_IsOffscreen()
    {
        var shown = new Button { Content = "Shown" };
        var collapsed = new Button { Content = "Gone", Visibility = Visibility.Collapsed };
        var stack = new StackPanel();
        stack.Children.Add(shown);
        stack.Children.Add(collapsed);
        Shown(stack);

        Assert.Multiple(() =>
        {
            Assert.That(shown.GetAutomationPeer().IsOffscreen, Is.False);
            Assert.That(collapsed.GetAutomationPeer().IsOffscreen, Is.True);
        });
    }

    [Test]
    public void AnElementCutAwayByWhatClipsIt_IsOffscreen_AndOnePartlyInIsNot()
    {
        var first = new Button { Content = "First", Width = 80 };
        var partly = new Button { Content = "Partly", Width = 80 };
        var cutAway = new Button { Content = "Cut away", Width = 80 };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(first);
        row.Children.Add(partly);
        row.Children.Add(cutAway);
        var clip = new Border { Width = 100, Height = 40, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Child = row };
        Shown(clip);

        Assert.Multiple(() =>
        {
            Assert.That(first.GetAutomationPeer().IsOffscreen, Is.False);
            Assert.That(partly.GetAutomationPeer().IsOffscreen, Is.False);
            Assert.That(cutAway.GetAutomationPeer().IsOffscreen, Is.True);
        });
    }

    private static IEnumerable<AutomationPeer> Descendants(AutomationPeer peer) =>
        peer.GetChildren().SelectMany(child => Descendants(child).Prepend(child));

    private sealed class Page
    {
        public string Key { get; init; }
    }

    private sealed class Counting : ICommand
    {
        public int Runs { get; private set; }

        public event EventHandler CanExecuteChanged;

        public bool CanExecute(object parameter = null) => true;

        public void Execute(object parameter = null) => Runs++;

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private string _text;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }
    }
}
