using System.Linq;
using Adamantium.Core.DependencyInjection;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A window with no OS window (the designer's preview host) has no platform worker to theme it, yet must still
/// wear the theme's window template.</summary>
[TestFixture]
public class VirtualWindowChromeTests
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
        _app.ResourceManager = new ResourceManager();
        typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current)).SetValue(null, _app);
        var themes = new ThemeManager(UIAppContext.Current.ResourceManager, () => UIAppContext.Current.Windows);
        _app.ThemeManager = themes;
        var theme = ThemeNamed(name);
        themes.AddTheme(theme.Name, theme);
        themes.SetTheme(theme);
    }

    private static Theme ThemeNamed(string name) => name switch
    {
        "MacOs" => new Adamantium.UI.Themes.MacOsTheme.MacOs(),
        "Graphite" => new Adamantium.UI.Themes.GraphiteTheme.Graphite(),
        _ => new Adamantium.UI.Themes.FluentTheme.Fluent()
    };

    private VirtualWindow Attached(string theme, bool customChrome)
    {
        Use(theme);
        var window = new VirtualWindow { Title = "Preview", UseCustomChrome = customChrome };
        window.AttachContextAndInitialize(_app.UIContext);
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);
        window.Measure(new Size<double>(800, 600));
        window.Arrange(new Rect(0, 0, 800, 600));
        return window;
    }

    private static TitleBar TitleBarOf(IUIComponent root) =>
        root.VisualChildren.OfType<TitleBar>().FirstOrDefault()
        ?? root.VisualChildren.Select(TitleBarOf).FirstOrDefault(found => found != null);

    [TestCase("Fluent")]
    [TestCase("MacOs")]
    [TestCase("Graphite")]
    public void AWindowWithNoOsWindow_WearsTheWindowCaption(string theme)
    {
        var window = Attached(theme, customChrome: true);

        var titleBar = TitleBarOf(window);
        Assert.That(titleBar, Is.Not.Null, "the window template was not applied");
        Assert.That(titleBar.Title, Is.EqualTo("Preview"));
        Assert.That(titleBar.Visibility, Is.EqualTo(Visibility.Visible));
    }

    // Over the whole screen the window shows its content alone; back from it, its caption again.
    [TestCase("Fluent")]
    [TestCase("MacOs")]
    [TestCase("Graphite")]
    public void AWindowOverItsScreen_HidesItsCaption_UntilItComesBack(string theme)
    {
        var window = Attached(theme, customChrome: true);
        var titleBar = TitleBarOf(window);

        // The outline is drawn over the content, in a part of its own.
        var border = (Adamantium.UI.Controls.Decorators.Border)window.GetTemplateChild("PART_WindowOutline");

        window.State = WindowState.FullScreen;
        var full = titleBar.Visibility;
        var outline = border.BorderThickness;
        window.State = WindowState.Normal;

        Assert.Multiple(() =>
        {
            Assert.That(full, Is.EqualTo(Visibility.Collapsed));
            Assert.That(outline, Is.EqualTo(new Thickness(0)), "no outline round the screen");
            Assert.That(border.BorderThickness, Is.Not.EqualTo(new Thickness(0)), "back, its outline with it");
            Assert.That(titleBar.IsWindowFullScreen, Is.False);
            Assert.That(titleBar.Visibility, Is.EqualTo(Visibility.Visible));
        });
    }

    // A window is rounded as the platform rounds it - its radius written into the theme, as macOS writes its own - and
    // square where none is written, so its outline follows the corner the system cuts instead of being cut off by it.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    public void AWindow_IsRoundedAsThePlatformRoundsIt(string theme)
    {
        var window = Attached(theme, customChrome: true);
        var border = (Adamantium.UI.Controls.Decorators.Border)window.GetTemplateChild("PART_WindowBorder");
        var unwritten = border.CornerRadius;

        _app.ResourceManager.SetResourceInScope("WindowCornerRadius", new CornerRadius(12), ResourceScope.Theme);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        TreeLoop.Flush(window);
        var written = border.CornerRadius;
        var outline = ((Adamantium.UI.Controls.Decorators.Border)window.GetTemplateChild("PART_WindowOutline")).CornerRadius;
        window.State = WindowState.FullScreen;
        var overTheScreen = border.CornerRadius;
        window.State = WindowState.Normal;

        Assert.Multiple(() =>
        {
            Assert.That(unwritten, Is.EqualTo(new CornerRadius(0)), "square where the platform says nothing");
            Assert.That(written, Is.EqualTo(new CornerRadius(12)), "rounded as the platform says");
            Assert.That(outline, Is.EqualTo(written), "its outline, over the content, bends with it");
            Assert.That(overTheScreen, Is.EqualTo(new CornerRadius(0)), "square over the whole screen");
            Assert.That(border.CornerRadius, Is.EqualTo(new CornerRadius(12)), "and rounded again back from it");
        });
    }

    // As WPF's: a window that cannot be resized has neither button, one that can only be minimized has no maximize.
    [TestCase("Fluent", WindowResizeMode.NoResize, false, false)]
    [TestCase("Graphite", WindowResizeMode.NoResize, false, false)]
    [TestCase("MacOs", WindowResizeMode.NoResize, false, false)]
    [TestCase("Fluent", WindowResizeMode.CanMinimize, true, false)]
    [TestCase("Graphite", WindowResizeMode.CanMinimize, true, false)]
    [TestCase("MacOs", WindowResizeMode.CanMinimize, true, false)]
    [TestCase("Fluent", WindowResizeMode.CanResize, true, true)]
    [TestCase("Graphite", WindowResizeMode.CanResizeWithGrip, true, true)]
    public void TheCaptionButtons_FollowTheResizeMode(string theme, WindowResizeMode mode, bool minimize, bool maximize)
    {
        var window = Attached(theme, customChrome: true);

        window.ResizeMode = mode;
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        var titleBar = TitleBarOf(window);
        Assert.Multiple(() =>
        {
            Assert.That(titleBar.ShowMinButton, Is.EqualTo(minimize), "minimize");
            Assert.That(titleBar.ShowMaxRestoreButton, Is.EqualTo(maximize), "maximize");
            Assert.That(window.CanMinimize, Is.EqualTo(minimize));
            Assert.That(window.CanMaximize, Is.EqualTo(maximize));
        });
    }

    // On macOS the glyphs light up when the pointer reaches the caption; a hidden light takes its glyph along, and both
    // come back once the mode allows the button again.
    [TestCase(WindowResizeMode.NoResize, false, false)]
    [TestCase(WindowResizeMode.CanMinimize, true, false)]
    [TestCase(WindowResizeMode.CanResize, true, true)]
    public void AHiddenTrafficLight_ShowsNoGlyphOnHover(WindowResizeMode mode, bool minimize, bool zoom)
    {
        var window = Attached("MacOs", customChrome: true);
        window.ResizeMode = WindowResizeMode.NoResize;
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        window.ResizeMode = mode;
        var titleBar = TitleBarOf(window);

        Adamantium.UITests.PointerInput.Enter(titleBar);
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        Assert.Multiple(() =>
        {
            Assert.That(((UIComponent)titleBar.GetTemplateChild("CloseGlyph")).Opacity, Is.EqualTo(1), "the glyphs light");
            Assert.That(CellShown("CloseCell"), Is.True, "close");
            Assert.That(CellShown("MinimizeCell"), Is.EqualTo(minimize), "minimize");
            Assert.That(CellShown("ZoomCell"), Is.EqualTo(zoom), "zoom");
        });

        bool CellShown(string cellName) =>
            ((UIComponent)titleBar.GetTemplateChild(cellName)).Visibility == Visibility.Visible;
    }

    // Resizable again, the buttons come back; maximized when it stops being allowed, it is restored.
    [Test]
    public void TheCaptionButtons_ComeBack_AndAMaximizedWindowIsRestored()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Maximize();
        window.ResizeMode = WindowResizeMode.NoResize;
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        var restored = window.State;

        window.ResizeMode = WindowResizeMode.CanResize;
        TreeLoop.Of(window);
        Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);

        var titleBar = TitleBarOf(window);
        Assert.Multiple(() =>
        {
            Assert.That(restored, Is.EqualTo(WindowState.Normal), "no longer allowed maximized");
            Assert.That(titleBar.ShowMinButton, Is.True);
            Assert.That(titleBar.ShowMaxRestoreButton, Is.True);
        });
    }

    // Nor does a double click on the caption, or code, maximize or minimize a window that may not be.
    [Test]
    public void AWindowThatCannotBeResized_IsNeitherMaximizedNorMinimized()
    {
        var window = Attached("Fluent", customChrome: true);
        window.ResizeMode = WindowResizeMode.NoResize;

        window.ToggleMaximizeRestore();
        var afterToggle = window.State;
        window.Maximize();
        var afterMaximize = window.State;
        window.Minimize();

        Assert.Multiple(() =>
        {
            Assert.That(afterToggle, Is.EqualTo(WindowState.Normal));
            Assert.That(afterMaximize, Is.EqualTo(WindowState.Normal));
            Assert.That(window.State, Is.EqualTo(WindowState.Normal));
        });
    }

    [Test]
    public void WithoutCustomChrome_TheCaptionIsHidden()
    {
        var window = Attached("Fluent", customChrome: false);

        Assert.That(TitleBarOf(window)?.Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void AWindowFillsItsAreaWhateverItsContentAsks(string theme)
    {
        var window = Attached(theme, customChrome: true);
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.ClientWidth = 440;
        window.ClientHeight = 260;
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        Assert.Multiple(() =>
        {
            Assert.That(window.Bounds.Size, Is.EqualTo(new Size<double>(440, 260)), "the window fills its area");
            Assert.That(TitleBarOf(window).Bounds.Width, Is.GreaterThan(400), "and so does its title bar");
        });
    }

    [Test]
    public void AWindowSizedToContent_FollowsItsContentUntilGivenASizeFromOutside()
    {
        var window = Attached("Fluent", customChrome: true);
        var text = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.Content = text;
        window.ClientWidth = 440;
        window.ClientHeight = 260;
        window.Width = 450;
        window.Height = 300;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        Settle(window);
        var fitted = new Size<double>(window.ClientWidth, window.ClientHeight);

        text.Text = "Apply the changes to the whole scene, every layer of it?";
        Settle(window);
        var refitted = window.ClientWidth;

        window.ClientWidth = 700;
        text.Text = "Apply?";
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(fitted.Width, Is.LessThan(440), "fitted to the content's width");
            Assert.That(fitted.Height, Is.LessThan(260), "and height");
            Assert.That(window.Bounds.Size, Is.EqualTo(new Size<double>(window.ClientWidth, window.ClientHeight)));
            Assert.That(refitted, Is.GreaterThan(fitted.Width), "and fitted again when the content grew");
            Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.Manual), "a size given from outside ends the fitting");
            Assert.That(window.ClientWidth, Is.EqualTo(700), "and stays");
        });
    }

    [Test]
    public void TheOsReportingTheFittedSizeBack_DoesNotEndTheFitting()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.DpiScale = new Vector2<double>(1.25f, 1.25f);
        window.SizeToContent = SizeToContent.WidthAndHeight;
        Settle(window);
        var first = new Size<double>(window.ClientWidth, window.ClientHeight);
        ((Adamantium.UI.Controls.Text.TextBlock)window.Content).Text = "Apply the changes to the whole scene?";
        Settle(window);

        window.UpdateClientSizeFromPlatform(first.Width - 0.2, first.Height - 0.4);

        Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.WidthAndHeight));
    }

    // Made at a size of its own, the window hears of it from the system only after it was fitted.
    [Test]
    public void TheSizeItWasMadeAt_ToldLate_DoesNotEndTheFitting()
    {
        var window = Attached("Fluent", customChrome: true);
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Renderer = new UndrawnRenderer();
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        Settle(window);
        var fitted = window.ClientWidth;

        window.UpdateClientSizeFromPlatform(800, 600);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.WidthAndHeight));
            Assert.That(window.ClientWidth, Is.EqualTo(fitted).And.LessThan(800));
        });
    }

    // 147 at a scale of 1.5 is 220.5 pixels: the platform gives 221 and tells 147.33.
    [Test]
    public void AFittedSize_RoundedToPixels_IsNotAskedForAgain()
    {
        var window = Attached("Fluent", customChrome: true);
        window.DpiScale = new Vector2<double>(1.5, 1.5);
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        Settle(window);
        var rounded = window.ClientHeight + 1 / 3.0;

        window.UpdateClientSizeFromPlatform(window.ClientWidth, rounded);
        Settle(window);

        Assert.Multiple(() =>
        {
            Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.WidthAndHeight));
            Assert.That(window.ClientHeight, Is.EqualTo(rounded));
        });
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    public void ACenteredTitle_MovesAside_RatherThanIsCut(string theme)
    {
        var window = Attached(theme, customChrome: true);
        window.TitleAlignment = HorizontalAlignment.Center;
        window.Title = "Helm: autopilot";
        window.RightWindowCommands = Enumerable.Range(0, 5).Select(_ => new WindowCommand { Label = "Horn" }).ToList();
        for (var pass = 0; pass < 3; pass++)
        {
            Settle(window);
            window.Measure(new Size<double>(640, 340));
            window.Arrange(new Rect(0, 0, 640, 340));
        }

        var bar = TitleBarOf(window);
        var row = (UIComponent)bar.GetTemplateChild("PART_TitleRow");
        var area = (UIComponent)bar.GetTemplateChild("PART_DragArea");
        var left = row.WorldTransform.M41 - area.WorldTransform.M41;

        Assert.Multiple(() =>
        {
            Assert.That(left, Is.GreaterThanOrEqualTo(-0.5));
            Assert.That(left + row.RenderSize.Width, Is.LessThanOrEqualTo(area.RenderSize.Width + 0.5));
        });
    }

    // An iPad lays its own buttons over the corner of a window smaller than the screen: the caption has only its
    // background there, and all goes back once the window fills the screen.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    [TestCase("MacOs")]
    public void TheSystemsButtons_AreLeftRoomBeside(string theme)
    {
        const double room = 96;
        var window = Attached(theme, customChrome: true);
        window.LeftWindowCommands = Enumerable.Range(1, 2)
            .Select(index => new WindowCommand { Label = $"Horn {index}" }).ToList();
        var bar = TitleBarOf(window);
        LayOut();
        var usual = LeftmostButton();
        var usualWidth = bar.RenderSize.Width;

        window.SystemButtonsInset = new Thickness(room, 0, 0, 0);
        LayOut();
        var beside = LeftmostButton();
        var width = bar.RenderSize.Width;
        var dragged = window.CaptionDragRect;

        window.SystemButtonsInset = default;
        LayOut();

        Assert.Multiple(() =>
        {
            Assert.That(usual, Is.LessThan(room), "the caption begins at the window's edge");
            Assert.That(beside, Is.EqualTo(usual + room).Within(0.5));
            Assert.That(dragged.X, Is.GreaterThanOrEqualTo(room));
            Assert.That(width, Is.EqualTo(usualWidth), "the background is under the system's buttons too");
            Assert.That(LeftmostButton(), Is.EqualTo(usual).Within(0.5));
        });

        double LeftmostButton() => bar.GetVisualDescendants().OfType<Button>()
            .Where(button => button.RenderSize.Width > 0).Min(button => button.WorldTransform.M41);

        void LayOut()
        {
            for (var pass = 0; pass < 3; pass++)
            {
                Settle(window);
                window.Measure(new Size<double>(800, 340));
                window.Arrange(new Rect(0, 0, 800, 340));
            }
        }
    }

    [TestCase("Fluent")]
    [TestCase("Graphite")]
    public void TheRightCommands_GiveWayToTheSystemsButtons(string theme)
    {
        var window = Attached(theme, customChrome: true);
        window.Title = "Helm";
        window.RightWindowCommands = Enumerable.Range(1, 5)
            .Select(index => new WindowCommand { Label = $"Horn {index}" }).ToList();
        var bar = TitleBarOf(window);
        var close = (UIComponent)bar.GetTemplateChild("PART_CloseButton");
        LayOut();
        var usual = bar.HasOverflowWindowCommands;

        window.SystemButtonsInset = new Thickness(200, 0, 0, 0);
        LayOut();

        Assert.Multiple(() =>
        {
            Assert.That(usual, Is.False, "all of them fit");
            Assert.That(bar.HasOverflowWindowCommands, Is.True);
            Assert.That(close.WorldTransform.M41 + close.RenderSize.Width, Is.LessThanOrEqualTo(560.5));
        });

        void LayOut()
        {
            window.ClientWidth = 560;
            for (var pass = 0; pass < 3; pass++)
            {
                Settle(window);
                window.Measure(new Size<double>(560, 340));
                window.Arrange(new Rect(0, 0, 560, 340));
            }
        }
    }

    // The "..." button is there only for the commands that have no room, and its menu holds those alone.
    [TestCase("Fluent")]
    [TestCase("Graphite")]
    public void TheRightCommandsWithNoRoom_GoIntoTheMenu_AndComeBack(string theme)
    {
        var window = Attached(theme, customChrome: true);
        window.Title = "Helm";
        var commands = Enumerable.Range(1, 5).Select(i => new WindowCommand { Label = $"Horn {i}" }).ToList();
        window.RightWindowCommands = commands;
        var bar = TitleBarOf(window);
        var more = (UIComponent)bar.GetTemplateChild("PART_RightOverflowButton");
        var menu = (ContextMenu)bar.GetTemplateChild("PART_RightOverflowMenu");
        var close = (UIComponent)bar.GetTemplateChild("PART_CloseButton");

        LayOut(800);
        Assert.Multiple(() =>
        {
            Assert.That(more.Visibility, Is.EqualTo(Visibility.Collapsed), "all of them fit");
            Assert.That(bar.HasOverflowWindowCommands, Is.False);
        });

        LayOut(380);
        var hidden = bar.OverflowWindowCommands.Cast<WindowCommand>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(more.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(hidden, Is.Not.Empty.And.Count.LessThan(5));
            Assert.That(hidden, Is.EqualTo(commands.Skip(5 - hidden.Count)), "the last ones");
            Assert.That(menu.ItemsSource, Is.EqualTo(hidden));
            Assert.That(close.WorldTransform.M41 + close.RenderSize.Width, Is.LessThanOrEqualTo(380.5),
                "the window's own buttons stay in it");
        });

        LayOut(800);
        Assert.That(more.Visibility, Is.EqualTo(Visibility.Collapsed), "there is room again");

        void LayOut(double width)
        {
            window.ClientWidth = width;
            for (var pass = 0; pass < 3; pass++)
            {
                Settle(window);
                window.Measure(new Size<double>(width, 340));
                window.Arrange(new Rect(0, 0, width, 340));
            }
        }
    }

    // A theme changes the row that lays them out: the new one tells the caption what it has, all of them shown too.
    [Test]
    public void AnotherRowWithRoomForAll_TakesTheMenuAway()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Title = "Helm";
        window.RightWindowCommands = Enumerable.Range(1, 5).Select(i => new WindowCommand { Label = $"Horn {i}" }).ToList();
        LayOut(380);
        var bar = TitleBarOf(window);
        Assume.That(bar.HasOverflowWindowCommands, Is.True);

        var commands = (ItemsControl)bar.GetTemplateChild("PART_RightCommands");
        commands.ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
        {
            RootComponent = new Adamantium.UI.Controls.Panels.WindowCommandsPanel(),
        });
        LayOut(900);

        Assert.That(TitleBarOf(window).HasOverflowWindowCommands, Is.False);

        void LayOut(double width)
        {
            window.ClientWidth = width;
            for (var pass = 0; pass < 3; pass++)
            {
                Settle(window);
                window.Measure(new Size<double>(width, 340));
                window.Arrange(new Rect(0, 0, width, 340));
            }
        }
    }

    // What was drawn on the pixels of the old scale is drawn again, though nothing in the layout changed.
    [Test]
    public void AnotherScale_DrawsEverythingAgain()
    {
        var window = Attached("Fluent", customChrome: true);
        var text = new DrawnMark();
        window.Content = text;
        Settle(window);
        text.MarkDrawn();

        window.DpiScale = new Vector2<double>(1.5, 1.5);

        Assert.That(text.IsGeometryValid, Is.False);
    }

    // Filled with the accent, as the caption of an active window is, the chosen one could not be told from it.
    [TestCase("Fluent")]
    [TestCase("MacOs")]
    [TestCase("Graphite")]
    public void TheChosenSegmentInACaption_StandsOut(string theme)
    {
        var window = Attached(theme, customChrome: true);
        var segments = new SegmentedControl();
        var chosen = new SegmentedControlItem { Content = "Autopilot" };
        segments.Items.Add(chosen);
        segments.Items.Add(new SegmentedControlItem { Content = "By hand" });
        window.TitleBarLeadingContent = segments;
        window.SetIsActive(true);
        Settle(window);

        segments.SelectedIndex = 0;
        Settle(window);
        var chrome = (Adamantium.UI.Controls.Decorators.Border)chosen.GetTemplateChild("Chrome");

        AssertStandsOut();

        window.SetIsActive(false);
        Settle(window);
        AssertStandsOut();

        void AssertStandsOut() => Assert.That(((SolidColorBrush)chrome.Background).Color,
            Is.Not.EqualTo(((SolidColorBrush)TitleBarOf(window).Background).Color));
    }

    [Test]
    public void TheOsMaximizingAFittedWindow_DoesNotEndTheFitting_ButTheUserResizingItDoes()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.SizeToContent = SizeToContent.WidthAndHeight;
        Settle(window);

        window.State = WindowState.Maximized;
        window.UpdateClientSizeFromPlatform(1920, 1080);
        var maximized = window.SizeToContent;
        window.State = WindowState.Normal;
        window.UpdateClientSizeFromPlatform(window.ClientWidth + 120, window.ClientHeight);

        Assert.Multiple(() =>
        {
            Assert.That(maximized, Is.EqualTo(SizeToContent.WidthAndHeight), "maximized is not given a size");
            Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.Manual), "a border drawn out is");
        });
    }

    [Test]
    public void ASizeSetFromCode_EndsTheFitting_EvenOneItHadBefore()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.SizeToContent = SizeToContent.WidthAndHeight;
        Settle(window);

        window.ClientWidth -= 0.2;

        Assert.That(window.SizeToContent, Is.EqualTo(SizeToContent.Manual));
    }

    [Test]
    public void AMaximizedWindow_IsNotFitted()
    {
        var window = Attached("Fluent", customChrome: true);
        window.Content = new Adamantium.UI.Controls.Text.TextBlock { Text = "Apply?" };
        window.ClientWidth = 440;
        window.ClientHeight = 260;
        window.State = WindowState.Maximized;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        Settle(window);

        Assert.That(new Size<double>(window.ClientWidth, window.ClientHeight), Is.EqualTo(new Size<double>(440, 260)));
    }

    [TestCase("Fluent", 20)]
    [TestCase("Graphite", 8)]
    [TestCase("MacOs", 20)]
    public void ADialogsWindow_PadsItsContentAsTheOverlayDoes(string theme, double padding)
    {
        Use(theme);
        var (plain, _) = Shown(null);
        var (dialog, window) = Shown("Dialog");

        Assert.Multiple(() =>
        {
            Assert.That(window.Padding, Is.EqualTo(new Thickness(padding)));
            Assert.That(dialog.Bounds.Width, Is.EqualTo(plain.Bounds.Width - 2 * padding), "the content is inset on both sides");
        });

        (Adamantium.UI.Controls.Decorators.Border, VirtualWindow) Shown(string classes)
        {
            var content = new Adamantium.UI.Controls.Decorators.Border();
            var shown = new VirtualWindow { Title = "Confirm", UseCustomChrome = true, Content = content };
            if (classes != null)
            {
                shown.Classes = Adamantium.UI.Core.Resources.Classes.Parse(classes);
            }

            shown.AttachContextAndInitialize(_app.UIContext);
            shown.ClientWidth = 440;
            shown.ClientHeight = 260;
            Settle(shown);
            return (content, shown);
        }
    }

    private static void Settle(VirtualWindow window)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }
    }

    [Test]
    public void AWindowsOuterSizeDoesNotStretchItsLayout()
    {
        var window = Attached("Fluent", customChrome: true);
        window.ClientWidth = 440;
        window.ClientHeight = 260;
        window.Width = 660;
        window.Height = 390;
        for (var pass = 0; pass < 3; pass++)
        {
            TreeLoop.Of(window);
            Adamantium.UI.Extensions.WindowExtension.UpdateTree(window);
        }

        Assert.That(window.Bounds.Size, Is.EqualTo(new Size<double>(440, 260)));
    }
}
