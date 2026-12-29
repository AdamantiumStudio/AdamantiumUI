using System.Linq;
using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A tab closed with the keyboard on it hands the keyboard to the tab chosen in its place.</summary>
[TestFixture]
public class ClosedTabFocusTests
{
    private FakeApp _app;
    private HostWindow _window;
    private Button _beside;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [SetUp]
    public void UseFluent()
    {
        var theme = new Fluent();
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    [TearDown]
    public void LetGo()
    {
        _window?.Close();
        TreeLoop.Context.Focus.Reset();
    }

    [Test]
    public void ATabClosedWithTheFocusOnIt_GivesItToTheTabChosenInstead()
    {
        var tabs = Shown("One", "Two", "Three");
        FocusManager.Focus(TabOf(tabs, "One"));

        tabs.CloseTab("One");
        Settle();

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(TabOf(tabs, (string)tabs.SelectedItem)));
    }

    [TestCase("One")]
    [TestCase("Two")]
    [TestCase("Four")]
    public void ATabClosedWithTheFocusOnAnother_LeavesItOnThatTab(string closed)
    {
        var tabs = Shown("One", "Two", "Three", "Four");
        FocusManager.Focus(TabOf(tabs, "Three"));

        tabs.CloseTab(closed);
        Settle();

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(TabOf(tabs, "Three")));
    }

    [Test]
    public void ATabClosedWithTheFocusElsewhere_LeavesItThere()
    {
        var tabs = Shown("One", "Two", "Three");
        FocusManager.Focus(_beside);

        tabs.CloseTab("One");
        Settle();

        Assert.That(TreeLoop.Context.Focus.Focused, Is.SameAs(_beside));
    }

    [Test]
    public void ATabClosedWithNothingFocused_TakesNoFocus()
    {
        var tabs = Shown("One", "Two");

        tabs.CloseTab("One");
        Settle();

        Assert.That(TreeLoop.Context.Focus.Focused, Is.Null);
    }

    private TabControl Shown(params string[] items)
    {
        var tabs = new TabControl { ItemsSource = new TrackingCollection<string>(items), SelectedIndex = 0 };
        _beside = new Button { Content = "Beside" };
        var row = new StackPanel();
        row.Children.Add(_beside);
        row.Children.Add(tabs);
        _window = HostWindow.Around(row, 600, 400, TreeLoop.Context);
        Settle();
        return tabs;
    }

    private void Settle()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(_window);
            TreeLoop.Flush(_window);
            LayoutManager.For(_window).ExecuteLayoutPass();
        }
    }

    private static TabItem TabOf(TabControl tabs, string item) =>
        tabs.GetVisualDescendants().OfType<TabItem>().Single(tab => Equals(tab.DataContext, item));
}
