using System.Linq;
using System.Runtime.Versioning;
using Adamantium.Fonts;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The fonts a page brings along, as a browser hands out none of the system's.</summary>
[SupportedOSPlatform("browser")]
internal static class PageFonts
{
    private const string Prefix = "Adamantium.PageFont/";
    private const string Folder = "/usr/share/fonts";
    private const string UsualFamily = "Inter Variable";

    /// <summary>Installs the fonts the application's assembly carries; gives the family text is drawn in.</summary>
    public static string Install()
    {
        // Where the page's file system, which is Linux's, has its fonts: found by their names from now on.
        PageFiles.Unpack(Prefix, Folder);
        var families = FontCollection.System.Families;
        return families.Contains(UsualFamily) ? UsualFamily : families.FirstOrDefault();
    }
}
