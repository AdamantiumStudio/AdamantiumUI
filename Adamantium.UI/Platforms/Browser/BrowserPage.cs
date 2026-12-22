using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The functions of browser.js, the page's half of the platform.</summary>
[SupportedOSPlatform("browser")]
internal static partial class BrowserPage
{
    private const string Module = "Adamantium.UI";

    /// <summary>Loads the page's half, which this assembly carries.</summary>
    public static async Task LoadAsync()
    {
        using (await JSHost.ImportAsync(Module, AddressInAssembly()))
        {
        }
    }

    /// <summary>Has <paramref name="frame"/> called for each frame: it gives how many milliseconds the next may wait,
    /// or less than none to have no more. <paramref name="sized"/> hears which canvas got another size or scale, and
    /// <paramref name="rated"/> how many frames a second the page draws, once that is not 60.</summary>
    [JSImport("start", Module)]
    public static partial void Start([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> sized,
        [JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> rated,
        [JSMarshalAs<JSType.Function<JSType.Number>>] Func<double> frame);

    [JSImport("requestFrame", Module)]
    public static partial void RequestFrame();

    /// <summary>Makes a canvas in the place the page has for a window named <paramref name="name"/>, over the whole
    /// page without one.</summary>
    [JSImport("openCanvas", Module)]
    public static partial void OpenCanvas(int id, string name, double width, double height);

    /// <summary>The width and the height of a canvas in pixels, and their scale.</summary>
    [JSImport("getSize", Module)]
    public static partial double[] GetSize(int id);

    [JSImport("closeCanvas", Module)]
    public static partial void CloseCanvas(int id);

    [JSImport("showCanvas", Module)]
    public static partial void ShowCanvas(int id, bool isShown);

    /// <summary>Gives a canvas that has a place on the page another size, in the page's units.</summary>
    [JSImport("sizeCanvas", Module)]
    public static partial void SizeCanvas(int id, double width, double height);

    [JSImport("setTitle", Module)]
    public static partial void SetTitle(int id, string title);

    /// <summary>Where the upper left corner of a canvas is in the page's visible part, in pixels.</summary>
    [JSImport("findCorner", Module)]
    public static partial double[] FindCorner(int id);

    private static string AddressInAssembly()
    {
        using var script = typeof(BrowserPage).Assembly.GetManifestResourceStream("Adamantium.UI.browser.js");
        using var copy = new MemoryStream();
        script.CopyTo(copy);
        return "data:text/javascript;base64," + Convert.ToBase64String(copy.GetBuffer(), 0, (int)copy.Length);
    }
}
