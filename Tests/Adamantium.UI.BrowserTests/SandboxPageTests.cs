using System.Runtime.InteropServices;
using Adamantium.Imaging;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;
using OnDesktop.Adamantium.UI.Sandbox.Browser;

namespace Adamantium.UI.BrowserTests;

/// <summary>The sandbox's page, opened once: what its window shows is what the desktop draws.</summary>
[TestFixture]
public class SandboxPageTests
{
    private const string NeedABrowser = "ADAMANTIUM_WEBGPU_TESTS_NEED_A_BROWSER";
    private const string Drawn = "data:image/png;base64,";
    private const int NearestColor = 6;
    private const double MostDifferent = 0.002;

    private Dictionary<string, string> _reports = [];
    private DesktopPicture _desktop;

    [OneTimeSetUp]
    public async Task RunThePage()
    {
        var program = PageBrowser.Find();
        if (program == null)
        {
            Skip("This machine has neither Edge nor Chrome.");
            return;
        }

        var folder = TestContext.CurrentContext.TestDirectory;
        var page = Path.Combine(folder, "SandboxPage", "wwwroot");
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "Page")))
        {
            File.Copy(file, Path.Combine(page, Path.GetFileName(file)), true);
        }

        using var server = new PageServer(page);
        using (PageBrowser.Open(program, server.Address + "check.html"))
        {
            await server.Ended.WaitAsync(TimeSpan.FromMinutes(4));
        }

        _reports = new Dictionary<string, string>(server.Reports);
        if (_reports["Errors"].Contains("no graphics card for WebGPU") || _reports["Errors"].Contains("has no WebGPU"))
        {
            Skip(_reports["Errors"]);
        }

        TestContext.Progress.WriteLine(_reports["Times"]);
    }

    [OneTimeSetUp]
    public void OpenVulkan()
    {
        try
        {
            _desktop = new DesktopPicture(Path.Combine(TestContext.CurrentContext.TestDirectory, "InterVariable.ttf"));
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine($"No Vulkan to compare with: {error.Message}");
        }
    }

    [OneTimeTearDown]
    public void CloseVulkan() => _desktop?.Dispose();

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
        if (_desktop == null) Assert.Ignore("No Vulkan here to compare with.");

        using var expected = _desktop.Draw<ButtonsWindow>(width, height);
        var other = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{report}.vulkan.png");
        expected.Save(other, ImageFileType.Png);

        var different = CountDifferent(ReadPixels(other, width, height), ReadPixels(path, width, height));
        Assert.That(different / (double)(width * height), Is.LessThan(MostDifferent),
            $"{different} pixels differ: {other}, {path}");
    }

    [Test]
    public void AWindowThatDoesNotChange_IsNotDrawnAgain() => Assert.That(_reports["IdleFrames"], Is.EqualTo("0"));

    private static int CountDifferent(byte[] left, byte[] right)
    {
        var different = 0;
        for (var i = 0; i < left.Length; i += 4)
        {
            var farthest = Enumerable.Range(i, 4).Max(channel => Math.Abs(left[channel] - right[channel]));
            if (farthest > NearestColor) different++;
        }

        return different;
    }

    private static byte[] ReadPixels(string path, int width, int height)
    {
        using var image = Image.Load(path);
        Assert.That((image.Description.Width, image.Description.Height), Is.EqualTo(((uint)width, (uint)height)));
        Assert.That(image.TotalSizeInBytes, Is.EqualTo((ulong)(width * height * 4)), "four bytes a pixel");
        var pixels = new byte[width * height * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }

    private static void Skip(string reason)
    {
        if (Environment.GetEnvironmentVariable(NeedABrowser) == "1") Assert.Fail(reason);
        Assert.Ignore(reason);
    }
}
