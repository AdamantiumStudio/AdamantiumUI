using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The functions of browser.js, input.js and clipboard.js, the page's half of the platform.</summary>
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

    /// <summary>Has <paramref name="frame"/> called for each frame, until it gives less than no milliseconds to wait.
    /// The others hear of a canvas's size, the page's rate and what the user does (<see cref="PageInput"/>).</summary>
    [JSImport("start", Module)]
    public static partial void Start([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> sized,
        [JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> rated,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Boolean>>] Func<int, int, bool> told,
        [JSMarshalAs<JSType.Function<JSType.Number>>] Func<double> frame);

    /// <summary>The numbers of what the page is telling of, in the order input.js gives them.</summary>
    [JSImport("readNumbers", Module)]
    public static partial double[] ReadNumbers();

    /// <summary>The text of what the page is telling of.</summary>
    [JSImport("readWords", Module)]
    public static partial string ReadWords();

    [JSImport("isOnApple", Module)]
    public static partial bool IsOnApple();

    /// <summary>The languages the user set up in the browser, the most wanted first.</summary>
    [JSImport("getLanguages", Module)]
    public static partial string[] GetLanguages();

    /// <summary>Gives a canvas the page's focus, if a window has it already or the canvas is all of the page.</summary>
    [JSImport("activate", Module)]
    public static partial void Activate(int id);

    /// <summary>Says whether text typed now goes to an element of the window, and where in it its caret is.</summary>
    [JSImport("takeText", Module)]
    public static partial void TakeText(int id, bool takesText, double x, double y, double height);

    /// <summary>Lets input methods work on the window's text, or not: a password is typed without them.</summary>
    [JSImport("enableInputMethod", Module)]
    public static partial void EnableInputMethod(int id, bool isEnabled);

    [JSImport("captureMouse", Module)]
    public static partial void CaptureMouse(int id, bool isCaptured);

    /// <summary>Has a window hear of the mouse that carries it wherever it goes, until the button is up, whichever window
    /// it was pressed in.</summary>
    [JSImport("holdMouse", Module)]
    public static partial void HoldMouse(int id);

    /// <summary>How much is seen of a window, its shadow too: 0 to 1.</summary>
    [JSImport("setOpacity", Module)]
    public static partial void SetOpacity(int id, double opacity);

    [JSImport("setCursor", Module)]
    public static partial void SetCursor(string name);

    /// <summary>How many pixels the page has to its unit.</summary>
    [JSImport("getScale", Module)]
    public static partial double GetScale();

    /// <summary>Shows a picture over the page: BGRA, premultiplied, placed in pixels.</summary>
    [JSImport("showGhost", Module)]
    public static partial void ShowGhost(byte[] pixels, int width, int height, int x, int y);

    [JSImport("moveGhost", Module)]
    public static partial void MoveGhost(int x, int y);

    [JSImport("hideGhost", Module)]
    public static partial void HideGhost();

    /// <summary>The text pasted or copied last; within a press of the paste keys, the clipboard's.</summary>
    [JSImport("getClipboardText", Module)]
    public static partial string GetClipboardText();

    /// <summary>The HTML beside <see cref="GetClipboardText"/>; empty for none.</summary>
    [JSImport("getClipboardHtml", Module)]
    public static partial string GetClipboardHtml();

    /// <summary>Whether the page is telling of the paste keys now.</summary>
    [JSImport("isPasteTold", Module)]
    public static partial bool IsPasteTold();

    [JSImport("setClipboard", Module)]
    public static partial void SetClipboard(string text, string html);

    /// <summary>Asks the browser for the clipboard's text; the browser may ask the user.</summary>
    [JSImport("readClipboard", Module)]
    public static partial Task<string> ReadClipboardAsync();

    [JSImport("requestFrame", Module)]
    public static partial void RequestFrame();

    /// <summary>Makes a canvas in the place the page has for a window named <paramref name="name"/>, over the whole
    /// page without one; one that <paramref name="floats"/> lies over the page as large as it is. True when it has no
    /// place.</summary>
    [JSImport("openCanvas", Module)]
    public static partial bool OpenCanvas(int id, string name, double width, double height, bool floats);

    /// <summary>Moves a floating window's canvas: its corner on the page's visible part, in physical pixels.</summary>
    [JSImport("placeCanvas", Module)]
    public static partial void PlaceCanvas(int id, double left, double top);

    /// <summary>Puts a floating window's canvas over the others.</summary>
    [JSImport("raiseCanvas", Module)]
    public static partial void RaiseCanvas(int id);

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
        // One module of the three: those of data addresses cannot import each other.
        using var copy = new MemoryStream();
        foreach (var name in new[] { "browser.js", "input.js", "clipboard.js" })
        {
            using var script = typeof(BrowserPage).Assembly.GetManifestResourceStream("Adamantium.UI." + name);
            script.CopyTo(copy);
        }

        return "data:text/javascript;base64," + Convert.ToBase64String(copy.GetBuffer(), 0, (int)copy.Length);
    }
}
