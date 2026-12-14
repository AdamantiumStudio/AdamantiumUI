using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.Navigation;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>An overlay opened from the keyboard gives the focus back where it can be seen: scrolled away meanwhile, the
/// field is brought back into view, as the ring it gets back says where the keys go.</summary>
[TestFixture]
public class FocusReturnScrollTests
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

    [TestCase(true, ExpectedResult = true)]
    [TestCase(false, ExpectedResult = false)]
    public async Task<bool> AFieldScrolledAwayWhileAnOverlayWasOpen_IsBroughtBack_WhenItHadTheRing(bool fromKeyboard)
    {
        var field = new TextBox { Width = 100 };
        var scroller = new ScrollViewer
        {
            Height = 100,
            Content = new StackPanel { Children = { field, new Border { Height = 1000 } } }
        };
        var window = new Window { Width = 300, Height = 200, ClientWidth = 300, ClientHeight = 200, Content = scroller };
        await using var session = AutomationSession.InProcess(window);
        await session.WaitForIdleAsync();
        FocusManager.Focus(field, fromKeyboard ? NavigationMethod.Tab : NavigationMethod.Mouse);
        var focusReturn = new FocusReturn();
        focusReturn.Capture(window.UIContext.Focus);
        var overlay = new Border();
        window.UIContext.Focus.Release(field);
        scroller.SetScrollOffset(new Vector2<double>(0, 500));
        await session.WaitForIdleAsync();
        Assume.That(scroller.ScrollOffset.Y, Is.EqualTo(500));

        focusReturn.Restore(overlay);
        await session.WaitForIdleAsync();

        Assert.That(window.UIContext.Focus.Focused, Is.SameAs(field));
        return scroller.ScrollOffset.Y < 500;
    }
}
