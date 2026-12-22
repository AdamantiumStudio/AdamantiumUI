using System.IO;
using System.Linq;
using System.Reflection;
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
        Directory.CreateDirectory(Folder);
        var application = Assembly.GetEntryAssembly();
        foreach (var name in application?.GetManifestResourceNames().Where(name => name.StartsWith(Prefix)) ?? [])
        {
            // Where the page's file system, which is Linux's, has its fonts: found by their names from now on.
            using var font = application.GetManifestResourceStream(name);
            using var file = File.Create(Path.Combine(Folder, name[Prefix.Length..]));
            font.CopyTo(file);
        }

        var families = FontCollection.System.Families;
        return families.Contains(UsualFamily) ? UsualFamily : families.FirstOrDefault();
    }
}
