using System.Globalization;
using Adamantium.UI.Automation;
using Adamantium.UI.Core;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UI.BrowserTests;

/// <summary>The sandbox as a page beside the sandbox on the desktop: every tab opened in both looks the same.</summary>
[TestFixture]
[Category("Scenario")]
[NonParallelizable]
public class SandboxTabsTests
{
    private const double WindowWidth = 1280;
    private const double StripWidth = 160;
    private const double FirstCommand = 23;
    private const double VariantFromTheRight = 133;
    private const double VariantFromTheTop = 203;
    private const int PartSide = 64;
    private const int MostDifferent = 40;
    private const string RememberErrors = """
        window.errors = [];
        const said = console.error;
        console.error = (...words) => { window.errors.push(words.join(' ')); said(...words); };
        addEventListener('unhandledrejection', event => window.errors.push(`${event.reason?.stack ?? event.reason}`));
        """;

    private static readonly TimeSpan LongestStart = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LongestTab = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Still = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LessThanACaretBlinks = TimeSpan.FromSeconds(0.3);

    private static readonly string[] Compared =
    [
        "Navigation", "VisualToImage", "DragDrop", "Buttons", "DataGrid", "Tabs", "Splitter", "ColorPicker", "Ranges",
        "Keyboard", "Markup", "ScrollBar", "Lists", "MultiTouch", "Shapes", "InfoBar", "Animations", "Brushes",
        "SlidePanel", "VectorIcons", "Clipping", "PdfDrawing", "Printing", "Opacity", "Viewbox", "ZoomBox", "Tiles3D",
        "Instancing", "Transforms", "PropertyGrid", "InfiniteCanvas", "NodeGraph", "Cursors"
    ];

    private static readonly string[] Moving = ["Loaders", "Marquee", "Image", "Particles"];

    private static readonly string[] WithTheSystemsFonts =
        ["Menus", "ToolBars", "DateTime", "AudioPlayer", "Text", "PdfPage"];

    private static readonly string[] WithTheSystemsDisksPrintersAndColors =
        ["Trees", "Docking", "PrintPage", "Resources"];

    private static readonly string[] WithTooManyTilesForTheInterpreter = ["Layout"];

    private AutomationSession _desktop;
    private PageServer _server;
    private PageDriver _page;
    private double _scale;
    private double _captionHeight;
    private int _pixelsAcross;
    private int _pixelsDown;

    [OneTimeSetUp]
    public async Task OpenBoth()
    {
        var program = SandboxPage.FindBrowser();
        await OpenTheDesktopAsync();
        _server = new PageServer(Path.Combine(TestContext.CurrentContext.TestDirectory, "BigSandboxPage", "wwwroot"));
        _page = await PageDriver.OpenAsync(program, _scale);
        await _page.RunBeforeEachPageAsync(RememberErrors);
        var (width, height) = (_pixelsAcross / _scale, _pixelsDown / _scale + _captionHeight);
        await _page.SetSizeAsync((int)Math.Ceiling(width), (int)Math.Ceiling(height));
        await _page.GoAsync(_server.Address);
        await WaitForThePageAsync("document.readyState", "complete");

        // A screen of 5120 pixels at 150% is 3413.33 units: a page's size is in whole ones, an element's in 64ths.
        var (across, down) = (Math.Ceiling(width * 64) / 64, Math.Ceiling(height * 64) / 64);
        await _page.EvaluateAsync(string.Create(CultureInfo.InvariantCulture, $$"""
            document.head.append(Object.assign(document.createElement('style'), { textContent:
                'canvas { width: {{across}}px !important; height: {{down}}px !important; }' }))
            """));
        await WaitForThePageAsync("document.querySelector('canvas')?.style.visibility", "visible");
        await TakeStillPictureAsync(Still);
    }

    [OneTimeTearDown]
    public async Task CloseBoth()
    {
        _page?.Dispose();
        _server?.Dispose();
        if (_desktop != null) await _desktop.DisposeAsync();
    }

    [TestCaseSource(nameof(Compared))]
    public Task ATab_LooksAsOnTheDesktop(string tab) => CompareAsync(tab, "");

    [Test]
    public async Task TheTheme_SwitchedFromThePagesCaption_LooksAsOnTheDesktop()
    {
        await SwitchVariantAsync("Light");
        try
        {
            await CompareAsync("Buttons", ".light");
        }
        finally
        {
            await SwitchVariantAsync("Dark");
        }
    }

    private async Task SwitchVariantAsync(string variant)
    {
        await _desktop.ThemeAsync("Fluent", variant);
        await _page.ClickAsync(FirstCommand, _captionHeight / 2);
        await TakeStillPictureAsync(LessThanACaretBlinks);
        await _page.ClickAsync(_pixelsAcross / _scale - VariantFromTheRight, VariantFromTheTop);
        await TakeStillPictureAsync(LessThanACaretBlinks);
        await _page.ClickAsync(FirstCommand, _captionHeight / 2);
        await TakeStillPictureAsync(LessThanACaretBlinks);
    }

    private async Task CompareAsync(string tab, string kind)
    {
        await OpenTabAsync(tab);
        var onPage = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{tab}{kind}.webgpu.png");
        await File.WriteAllBytesAsync(onPage, await TakeStillPictureAsync(Still));
        await WaitForTheDesktopAsync();
        var onDesktop = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{tab}{kind}.vulkan.png");
        await _desktop.Find(By.Id("MainWindow")).ShotAsync(onDesktop);

        await ThePageSaysNoErrorsAsync();
        var (different, left, top) =
            SandboxPage.FindWorstPart(onDesktop, onPage, _pixelsAcross, _pixelsDown, PartSide);
        Assert.That(different, Is.LessThan(MostDifferent),
            $"{different} pixels differ in the square at {left}, {top}: {onDesktop}, {onPage}");
    }

    [TestCaseSource(nameof(Moving))]
    public async Task ATabThatNeverStandsStill_Moves(string tab)
    {
        await OpenTabAsync(tab);
        await Task.Delay(TimeSpan.FromSeconds(3));
        var first = await TakePictureAsync();
        await Task.Delay(TimeSpan.FromSeconds(0.5));

        Assert.That(await TakePictureAsync(), Is.Not.EqualTo(first), "nothing moves on it");
        await ThePageSaysNoErrorsAsync();
    }

    [TestCaseSource(nameof(WithTheSystemsFonts))]
    [TestCaseSource(nameof(WithTheSystemsDisksPrintersAndColors))]
    [TestCaseSource(nameof(WithTooManyTilesForTheInterpreter))]
    public async Task ATabThatCannotLookTheSame_Opens(string tab)
    {
        await OpenTabAsync("Splitter");
        var before = await TakeStillPictureAsync(Still);
        await OpenTabAsync(tab);
        await Task.Delay(TimeSpan.FromSeconds(3));
        var after = await TakePictureAsync();
        await File.WriteAllBytesAsync(
            Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{tab}.webgpu.png"), after);

        Assert.That(after, Is.Not.EqualTo(before), "another tab is shown");
        await ThePageSaysNoErrorsAsync();
    }

    private async Task OpenTheDesktopAsync()
    {
        var folder = TestContext.CurrentContext.TestDirectory;
        var program = Path.Combine(folder, "Adamantium.UI.Sandbox" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        var options = new LaunchOptions { FreshData = true };
        options.Environment["ADAM_UI_FONT"] = Path.Combine(folder, "InterVariable.ttf");
        _desktop = await AutomationSession.LaunchAsync(program, options);
        var window = _desktop.Find(By.Id("MainWindow"));
        _scale = (await window.GetAsync()).Bounds[2] / WindowWidth;
        var caption = (await window.InspectAsync("TitleBarHeight")).Properties.Single().Value;
        _captionHeight = double.Parse(caption, CultureInfo.InvariantCulture);

        // Over the whole screen it is its content alone: no caption, which on the page stands over the same content, and
        // no frame. The theme is changed after that, so everything is drawn anew where it now stands: an outline is put
        // on whole pixels as it is drawn.
        await window.SetWindowStateAsync(WindowState.FullScreen);
        await _desktop.WaitForIdleAsync();
        await _desktop.ThemeAsync("Graphite", "Dark");
        await _desktop.WaitForIdleAsync();
        await _desktop.ThemeAsync("Fluent", "Dark");
        await _desktop.WaitForIdleAsync();
        var shot = Path.Combine(TestContext.CurrentContext.WorkDirectory, "First.vulkan.png");
        await window.ShotAsync(shot);
        using var picture = Image.Load(shot);
        (_pixelsAcross, _pixelsDown) = ((int)picture.Description.Width, (int)picture.Description.Height);
    }

    private async Task WaitForTheDesktopAsync()
    {
        var until = DateTime.UtcNow + LongestTab;
        while (true)
        {
            try
            {
                await _desktop.WaitForIdleAsync();
                return;
            }
            catch (AutomationException) when (DateTime.UtcNow < until)
            {
                // Thousands of tiles are still being made: it answers so every ten seconds.
            }
        }
    }

    private async Task WaitForThePageAsync(string expression, string expected)
    {
        var until = DateTime.UtcNow + LongestStart;
        while (await _page.EvaluateAsync(expression) != expected)
        {
            var errors = await _page.EvaluateAsync("window.errors?.join('\\n') ?? ''");
            SandboxPage.SkipWithoutWebGpu(errors);
            Assert.That(errors, Is.Empty);
            Assert.That(DateTime.UtcNow, Is.LessThan(until), "the page has not started");
            await Task.Delay(200);
        }
    }

    private async Task OpenTabAsync(string tab)
    {
        await _page.EvaluateAsync("window.errors.length = 0");
        var strip = _desktop.Find(By.Id("GalleryTabs"));
        var search = _desktop.Find(By.Id("TabSearch"));
        await search.SetValueAsync("");
        var title = await strip.Find(By.Id(tab)).NameAsync();
        await search.ClickAsync();
        await search.TypeAsync(title);
        try
        {
            await strip.Find(By.Id(tab)).ClickAsync();
        }
        catch (AutomationException)
        {
            // Clicked, but a tab of thousands of tiles is not made in the ten seconds it waits for.
            await WaitForTheDesktopAsync();
        }

        var (x, y) = await FindOnThePageAsync(search);
        await _page.ClickAsync(x, y);
        await _page.PressKeyAsync("KeyA", "a", 65, held: PageKeys.Control);
        await _page.InsertTextAsync(title);

        // The strip alone is waited for: the tab open before may never stand still.
        await TakeStillPictureAsync(LessThanACaretBlinks, StripWidth);
        (x, y) = await FindOnThePageAsync(strip.Find(By.Id(tab)));
        await _page.ClickAsync(x, y);
        await _page.MoveMouseAsync(_pixelsAcross / _scale / 2, 1);
    }

    private async Task<(double X, double Y)> FindOnThePageAsync(AutomationElement element)
    {
        var window = (await _desktop.Find(By.Id("MainWindow")).GetAsync()).Bounds;
        var bounds = (await element.GetAsync()).Bounds;
        return ((bounds[0] + bounds[2] / 2 - window[0]) / _scale,
            (bounds[1] + bounds[3] / 2 - window[1]) / _scale + _captionHeight);
    }

    private Task<byte[]> TakeStillPictureAsync(TimeSpan still) => TakeStillPictureAsync(still, _pixelsAcross / _scale);

    private async Task<byte[]> TakeStillPictureAsync(TimeSpan still, double width)
    {
        var until = DateTime.UtcNow + LongestTab;
        byte[] last = [];
        var since = DateTime.UtcNow;
        while (DateTime.UtcNow - since < still && DateTime.UtcNow < until)
        {
            var picture = await _page.TakePictureAsync(0, _captionHeight, width, _pixelsDown / _scale);
            if (!picture.AsSpan().SequenceEqual(last)) (last, since) = (picture, DateTime.UtcNow);
            await Task.Delay(100);
        }

        return last;
    }

    private Task<byte[]> TakePictureAsync() =>
        _page.TakePictureAsync(0, _captionHeight, _pixelsAcross / _scale, _pixelsDown / _scale);

    private async Task ThePageSaysNoErrorsAsync() =>
        Assert.That(await _page.EvaluateAsync("window.errors.join('\\n')"), Is.Empty);
}
