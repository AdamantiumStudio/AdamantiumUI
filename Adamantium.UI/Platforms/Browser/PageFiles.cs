using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The files a page brings along in the application's assembly, put on its disk before it starts.</summary>
[SupportedOSPlatform("browser")]
internal static class PageFiles
{
    private const string Prefix = "Adamantium.PageFile/";

    /// <summary>Puts the application's files where a program finds those beside it.</summary>
    public static void Install() => Unpack(Prefix, AppContext.BaseDirectory);

    /// <summary>Writes the files the application's assembly names with <paramref name="prefix"/> into
    /// <paramref name="folder"/>.</summary>
    public static void Unpack(string prefix, string folder)
    {
        Directory.CreateDirectory(folder);
        var application = Assembly.GetEntryAssembly();
        foreach (var name in application?.GetManifestResourceNames().Where(name => name.StartsWith(prefix)) ?? [])
        {
            var path = Path.Combine(folder, name[prefix.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var carried = application.GetManifestResourceStream(name);
            using var file = File.Create(path);
            carried.CopyTo(file);
        }
    }
}
