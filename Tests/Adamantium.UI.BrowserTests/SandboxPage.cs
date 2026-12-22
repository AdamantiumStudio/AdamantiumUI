using System.Runtime.InteropServices;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UI.BrowserTests;

/// <summary>What the tests of the sandbox's page share: its files, the browser, a desktop to compare with.</summary>
[SetUpFixture]
public class SandboxPage
{
    private const string NeedABrowser = "ADAMANTIUM_WEBGPU_TESTS_NEED_A_BROWSER";
    private const int NearestColor = 6;

    internal static string Folder { get; private set; }

    internal static DesktopPicture Desktop { get; private set; }

    [OneTimeSetUp]
    public void Prepare()
    {
        var folder = TestContext.CurrentContext.TestDirectory;
        Folder = Path.Combine(folder, "SandboxPage", "wwwroot");
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "Page")))
        {
            File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)), true);
        }

        try
        {
            Desktop = new DesktopPicture(Path.Combine(folder, "InterVariable.ttf"));
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine($"No Vulkan to compare with: {error.Message}");
        }
    }

    [OneTimeTearDown]
    public void CloseVulkan() => Desktop?.Dispose();

    /// <summary>The browser's program; without one the test ends here.</summary>
    internal static string FindBrowser()
    {
        var program = PageBrowser.Find();
        if (program == null) Skip("This machine has neither Edge nor Chrome.");
        return program;
    }

    /// <summary>Ends the test when what the page said is that there is no WebGPU here.</summary>
    internal static void SkipWithoutWebGpu(string errors)
    {
        if (errors.Contains("no graphics card for WebGPU") || errors.Contains("has no WebGPU")) Skip(errors);
    }

    /// <summary>How many pixels of two pictures differ to the eye.</summary>
    internal static int CountDifferent(string left, string right, int width, int height)
    {
        var (one, other) = (ReadPixels(left, width, height), ReadPixels(right, width, height));
        var different = 0;
        for (var i = 0; i < one.Length; i += 4)
        {
            var farthest = Enumerable.Range(i, 4).Max(channel => Math.Abs(one[channel] - other[channel]));
            if (farthest > NearestColor) different++;
        }

        return different;
    }

    /// <summary>Where two pictures differ most, of the squares of <paramref name="side"/> pixels they are cut into: how
    /// many pixels of it differ to the eye, and its corner. A color between those round the same place in the other picture
    /// is the same: an edge less than a pixel aside.</summary>
    internal static (int Different, int X, int Y) FindWorstPart(string left, string right, int width, int height,
        int side)
    {
        var (one, other) = (ReadPixels(left, width, height), ReadPixels(right, width, height));
        var across = (width + side - 1) / side;
        var different = new int[across * ((height + side - 1) / side)];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (!IsAmong(one, other, x, y) || !IsAmong(other, one, x, y))
                {
                    different[y / side * across + x / side]++;
                }
            }
        }

        var worst = Array.IndexOf(different, different.Max());
        return (different[worst], worst % across * side, worst / across * side);

        bool IsAmong(byte[] from, byte[] into, int x, int y)
        {
            for (var channel = 0; channel < 4; channel++)
            {
                var color = from[(y * width + x) * 4 + channel];
                if (Math.Abs(color - into[(y * width + x) * 4 + channel]) <= NearestColor) continue;

                var (least, most) = (byte.MaxValue, byte.MinValue);
                for (var row = Math.Max(y - 1, 0); row <= Math.Min(y + 1, height - 1); row++)
                {
                    for (var column = Math.Max(x - 1, 0); column <= Math.Min(x + 1, width - 1); column++)
                    {
                        var near = into[(row * width + column) * 4 + channel];
                        (least, most) = (Math.Min(least, near), Math.Max(most, near));
                    }
                }

                if (color < least - NearestColor || color > most + NearestColor) return false;
            }

            return true;
        }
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
