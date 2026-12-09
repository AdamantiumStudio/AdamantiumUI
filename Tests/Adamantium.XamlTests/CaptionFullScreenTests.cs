using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The caption as its platform has it: the maximize button takes a full screen of its own where that is the way
/// (macOS), a double-click does what the desktop is set to, and over a full screen the caption comes down when the pointer
/// reaches the top edge - unless the system shows its own there, as macOS does under its menu bar.</summary>
[TestFixture]
public class CaptionFullScreenTests
{
    private FakeApp _app;

    [OneTimeSetUp]
    public void EnsureAppContext()
    {
        _app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
        UIAppContext.Initialize(_app, null);
    }

    [TearDown]
    public void BackToTheDefault() => SystemAppearance.CaptionDoubleClick = CaptionDoubleClickAction.Maximize;

    private VirtualWindow Shown(string theme)
    {
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        ((FakeContext)_app.UIContext).ThemeEngine = themes;
        Theme wearing = theme switch
        {
            "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
            "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
            _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
        };
        themes.AddTheme(wearing.Name, wearing);
        themes.SetTheme(wearing);

        var window = new VirtualWindow { Title = "Caption", UseCustomChrome = true };
        window.AttachContextAndInitialize(_app.UIContext);
        TreeLoop.Of(window);
        Laid(window);
        return window;
    }

    private static void Laid(VirtualWindow window)
    {
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);
        window.Measure(new Size<double>(800, 600));
        window.Arrange(new Rect(0, 0, 800, 600));
    }

    private static TitleBar TitleBarOf(VirtualWindow window) => (TitleBar)window.GetTemplateChild("PART_TitleBar");

    private static ButtonBase MaxButtonOf(VirtualWindow window) =>
        (ButtonBase)TitleBarOf(window).GetTemplateChild("PART_MaxButton");

    private static void MoveTo(VirtualWindow window, double y)
    {
        PointerDevice.Current.SetExternalMousePosition(window, new PixelPoint(400, y));
        window.RaiseEvent(new PointerEventArgs(Mouse.Pointer, InputModifiers.None, 0)
        {
            RoutedEvent = PointerEvents.PointerMovedEvent,
            Properties = PointerPointProperties.FromMouse(InputModifiers.None),
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheMaximizeButton_TakesAFullScreen_AndBackToHowTheWindowWas(string theme)
    {
        var window = Shown(theme);
        TitleBarOf(window).MaximizeButtonAction = CaptionMaximizeAction.FullScreen;
        window.State = WindowState.Maximized;

        MaxButtonOf(window).PerformClick();
        var taken = window.State;
        MaxButtonOf(window).PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(taken, Is.EqualTo(WindowState.FullScreen));
            Assert.That(window.State, Is.EqualTo(WindowState.Maximized), "back maximized, as it was");
        });
    }

    [Test]
    public void TheMaximizeButton_Maximizes_WhereThatIsThePlatformsWay()
    {
        var window = Shown("Fluent");
        TitleBarOf(window).MaximizeButtonAction = CaptionMaximizeAction.Maximize;

        MaxButtonOf(window).PerformClick();

        Assert.That(window.State, Is.EqualTo(WindowState.Maximized));
    }

    [TestCase(CaptionDoubleClickAction.Maximize, WindowState.Maximized)]
    [TestCase(CaptionDoubleClickAction.Minimize, WindowState.Minimized)]
    [TestCase(CaptionDoubleClickAction.None, WindowState.Normal)]
    public void ADoubleClickOnTheCaption_DoesWhatTheDesktopIsSetTo(CaptionDoubleClickAction set, WindowState expected)
    {
        var window = Shown("Fluent");
        SystemAppearance.CaptionDoubleClick = set;
        var dragArea = (IObservableComponent)TitleBarOf(window).GetTemplateChild("PART_DragArea");

        dragArea.RaiseEvent(new PointerPressedEventArgs(Mouse.Pointer, MouseButtons.Left, InputModifiers.LeftMouseButton, 0)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent,
            Properties = PointerPointProperties.FromMouse(InputModifiers.LeftMouseButton),
            ClickCount = 2,
        });

        Assert.That(window.State, Is.EqualTo(expected));
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void OverAFullScreen_TheCaptionComesDownAtTheTopEdge_OverTheContent_AndGoesBelow(string theme)
    {
        var window = Shown(theme);
        TitleBarOf(window).RevealsOverFullScreen = true;
        window.State = WindowState.FullScreen;
        Laid(window);
        var titleBar = TitleBarOf(window);
        var content = (IUIComponent)window.GetTemplateChild("PART_ContentPresenter");
        var hidden = titleBar.Visibility;
        var contentTop = content.Bounds.Y;

        MoveTo(window, 0);
        Laid(window);
        var down = titleBar.Visibility;
        var contentTopWithIt = content.Bounds.Y;
        MoveTo(window, 300);
        Laid(window);

        Assert.Multiple(() =>
        {
            Assert.That(hidden, Is.EqualTo(Visibility.Collapsed), "over a full screen, the content alone");
            Assert.That(down, Is.EqualTo(Visibility.Visible), "the pointer at the top edge brings it down");
            Assert.That(contentTopWithIt, Is.EqualTo(contentTop), "over the content, not pushing it");
            Assert.That(titleBar.Visibility, Is.EqualTo(Visibility.Collapsed), "and it goes once the pointer is below");
        });
    }

    // Where the system shows the window's own title bar over a full screen - macOS, under its menu bar - this one stays up.
    [Test]
    public void OverAFullScreen_WhereTheSystemShowsItsOwnCaption_ThisOneStaysUp()
    {
        var window = Shown("MacOs");
        TitleBarOf(window).RevealsOverFullScreen = false;
        window.State = WindowState.FullScreen;
        Laid(window);

        MoveTo(window, 0);
        Laid(window);

        Assert.That(TitleBarOf(window).Visibility, Is.EqualTo(Visibility.Collapsed));
    }
}
