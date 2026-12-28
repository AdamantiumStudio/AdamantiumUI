using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>What another application's drag carries, in the formats of a package: iPadOS only names it until it is
/// dropped. Main thread.</summary>
internal static class IOSDroppedContent
{
    // Of what an item has beside a file, or instead of one.
    private static readonly string[] Written = [DataFormats.Text, DataFormats.Html, DataFormats.Rtf];

    /// <summary>A package with the formats of what <paramref name="session"/> (<see cref="UIDragDropSession"/>) carries,
    /// and nothing in them yet.</summary>
    internal static IDataPackage Describe(IntPtr session)
    {
        var package = new DataPackage();
        foreach (var format in FindProviders(session).SelectMany(FindFormats))
        {
            package.SetDeferred(format, GetNothing);
        }

        return package;
    }

    /// <summary>Reads what was dropped, from within the drop: every file, and each other format of the first that has
    /// it. The application has access to the files from then on.</summary>
    internal static async Task<IDataPackage> ReadAsync(IntPtr session, IOSFileAccess access)
    {
        var files = new List<Task<IntPtr>>();
        var data = new Dictionary<string, Task<byte[]>>();
        foreach (var provider in FindProviders(session))
        {
            foreach (var format in FindFormats(provider))
            {
                if (format == DataFormats.Files)
                {
                    files.Add(IOSItemReader.ReadFileAsync(provider, FindFileType(provider)));
                }
                else if (!data.ContainsKey(format))
                {
                    data[format] = FindType(provider, format) is { } type
                        ? IOSItemReader.ReadDataAsync(provider, type)
                        : IOSItemReader.ReadLinkAsync(provider);
                }
            }
        }

        var package = new DataPackage();
        foreach (var (format, read) in data)
        {
            if (PasteboardFormats.Decode(format, await read) is { } value)
            {
                package.Set(format, value);
            }
        }

        var paths = new List<string>();
        foreach (var url in await Task.WhenAll(files))
        {
            if (url != IntPtr.Zero)
            {
                paths.Add(access.Take(url));
                NSObject.Release(url);
            }
        }

        if (paths.Count > 0)
        {
            package.Set(DataFormats.Files, paths.ToArray());
        }

        return package;
    }

    private static IEnumerable<IntPtr> FindProviders(IntPtr session)
    {
        var items = UIDragDropSession.ItemsOf(session);
        for (var index = 0; index < NSArray.CountOf(items); index++)
        {
            yield return UIDragItem.ProviderOf(NSArray.ObjectAt(items, index));
        }
    }

    // A file is that alone, as on other systems. What only has a name - a photo - is one too, but for text and links,
    // whose name is a title; a picture may have a link beside it, to where it is from.
    private static IEnumerable<string> FindFormats(IntPtr provider)
    {
        var types = NSItemProvider.TypesOf(provider);
        if (types.Contains(PasteboardFormats.FileUrl) || NSItemProvider.TypesInPlaceOf(provider).Length > 0)
        {
            return [DataFormats.Files];
        }

        var formats = Written.Where(format => FindType(provider, format) != null).ToList();
        var isPicture = FindType(provider, DataFormats.Image) != null;
        if (formats.Count == 0 && !isPicture && types.Contains(NSItemProvider.LinkType))
        {
            return [DataFormats.Text];
        }

        if (formats.Count == 0 && types.Length > 0 && !string.IsNullOrEmpty(NSItemProvider.SuggestedNameOf(provider)))
        {
            formats.Add(DataFormats.Files);
        }

        if (isPicture)
        {
            formats.Add(DataFormats.Image);
        }

        return formats;
    }

    // The type the item has a format as; null for none.
    private static string FindType(IntPtr provider, string format) =>
        PasteboardFormats.TypesOf(format).FirstOrDefault(NSItemProvider.TypesOf(provider).Contains);

    // Of a photo in several types, one that is a picture everywhere.
    private static string FindFileType(IntPtr provider) =>
        NSItemProvider.TypesInPlaceOf(provider).FirstOrDefault() ??
        FindType(provider, DataFormats.Image) ?? NSItemProvider.TypesOf(provider)[0];

    private static object GetNothing() => null;
}
