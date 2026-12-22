using Adamantium.Imaging;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;
using OnDesktop.Adamantium.UI.Sandbox.Browser;

namespace Adamantium.UI.BrowserTests;

/// <summary>The sandbox's page, opened once: what its window shows is what the desktop draws.</summary>
[TestFixture]
public class SandboxPageTests
{
    private const string Drawn = "data:image/png;base64,";
    private const double MostDifferent = 0.002;

    private Dictionary<string, string> _reports = [];

    [OneTimeSetUp]
    public async Task RunThePage()
    {
        var program = SandboxPage.FindBrowser();
        using var server = new PageServer(SandboxPage.Folder);
        using (PageBrowser.Open(program, server.Address + "check.html"))
        {
            await server.Ended.WaitAsync(TimeSpan.FromMinutes(4));
        }

        _reports = new Dictionary<string, string>(server.Reports);
        SandboxPage.SkipWithoutWebGpu(_reports["Errors"]);
        TestContext.Progress.WriteLine(_reports["Times"]);
    }

    [Test]
    public void ThePage_RunsWithoutErrors() => Assert.That(_reports["Errors"], Is.Empty);

    [TestCase("First", 480, 240)]
    [TestCase("ResizedAtOnce", 600, 200, TestName = "TheWindow_LooksAsOnTheDesktop_InTheFirstFrameOfAnotherSize")]
    [TestCase("Resized", 600, 200, TestName = "TheWindow_LooksAsOnTheDesktop_AlsoOnceThePageResizedIt")]
    [TestCase("AfterLoss", 600, 200, TestName = "TheWindow_LooksAsOnTheDesktop_AlsoOnAnotherCardOnceItsOwnIsLost")]
    public void TheWindow_LooksAsOnTheDesktop(string report, int width, int height)
    {
        Assert.That(_reports[report], Does.StartWith(Drawn), "the window shows a frame");
        var png = Convert.FromBase64String(_reports[report][Drawn.Length..]);
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{report}.webgpu.png");
        File.WriteAllBytes(path, png);
        if (SandboxPage.Desktop == null) Assert.Ignore("No Vulkan here to compare with.");

        using var expected = SandboxPage.Desktop.Draw<ButtonsWindow>(width, height);
        var other = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{report}.vulkan.png");
        expected.Save(other, ImageFileType.Png);

        var different = SandboxPage.CountDifferent(other, path, width, height);
        Assert.That(different / (double)(width * height), Is.LessThan(MostDifferent),
            $"{different} pixels differ: {other}, {path}");
    }

    [Test]
    public void AWindowThatDoesNotChange_IsNotDrawnAgain() => Assert.That(_reports["IdleFrames"], Is.EqualTo("0"));
}
