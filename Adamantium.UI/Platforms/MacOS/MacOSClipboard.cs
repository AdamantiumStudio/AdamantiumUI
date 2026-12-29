using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.MacOS.AppKit;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The macOS clipboard: text, HTML, RTF, pictures, files and one's own formats.</summary>
internal sealed class MacOSClipboard(IntPtr pasteboard) : IClipboard
{
    private readonly object _lock = new();

    public string GetText() => GetData(DataFormats.Text) as string ?? string.Empty;

    public bool HasText() => Contains(DataFormats.Text);

    public void SetText(string text)
    {
        var package = new DataPackage();
        package.Set(DataFormats.Text, text ?? string.Empty);
        SetData(package);
    }

    public void SetData(IDataPackage package)
    {
        if (package == null)
            return;

        InPool(() =>
        {
            var items = CreateItems(package, keepsPromises: false);
            if (items.Length > 0)
                NSPasteboard.Write(pasteboard, items);
            foreach (var item in items)
                NSObject.Release(item);
        });
    }

    /// <summary>Items of what the package holds, owned by the caller; none for a package of nothing a pasteboard takes. The
    /// first has it in every format, and its first file; each other file is one more. What the package promises is made
    /// now, or when it is asked for.</summary>
    internal static IntPtr[] CreateItems(IDataPackage package, bool keepsPromises)
    {
        var data = new List<(string Type, byte[] Bytes)>();
        var promised = new List<(string Type, string Format)>();
        var files = new List<string>();
        foreach (var format in package.GetFormats())
        {
            // Files are an item each, so how many there are has to be known now: promised, they are made at once.
            if (keepsPromises && package.IsDeferred(format) && format != DataFormats.Files)
                promised.Add((PasteboardFormats.TypesOf(format)[0], format));
            else if (format == DataFormats.Files)
                files.AddRange((package.Get(format) as IEnumerable<string> ?? []).Where(path => !string.IsNullOrEmpty(path)));
            else if (PasteboardFormats.Encode(format, package.Get(format)) is { } encoded)
                data.Add(encoded);
        }

        if (PasteboardFormats.EncodeBareText(package) is { } text)
            data.Add(text);

        if (data.Count == 0 && promised.Count == 0 && files.Count == 0)
            return [];

        var items = new IntPtr[Math.Max(1, files.Count)];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = NSPasteboard.CreateItem();
            if (i < files.Count)
                NSPasteboard.SetData(items[i], FileBytes(files[i]), PasteboardFormats.FileUrl);
        }

        foreach (var (type, bytes) in data)
            NSPasteboard.SetData(items[0], bytes, type);
        MacOSPasteboardPromise.Give(items[0], package, promised);
        return items;
    }

    private static byte[] FileBytes(string path) => Encoding.UTF8.GetBytes(NSURL.FromPath(path));

    /// <summary>What is on the pasteboard, read now, in the formats applications have in common.</summary>
    internal IDataPackage Read()
    {
        var package = new DataPackage();
        foreach (var format in (string[])[DataFormats.Files, DataFormats.Text, DataFormats.Html, DataFormats.Rtf, DataFormats.Image])
        {
            if (GetData(format) is { } value)
                package.Set(format, value);
        }

        return package;
    }

    public bool Contains(string format)
    {
        var contains = false;
        InPool(() => contains = PasteboardFormats.TypesOf(format).Any(type => NSPasteboard.Contains(pasteboard, type)));
        return contains;
    }

    public object GetData(string format)
    {
        object value = null;
        InPool(() => value = format == DataFormats.Files ? Files() : PasteboardFormats.Decode(format, Read(format)));
        return value;
    }

    private byte[] Read(string format) =>
        PasteboardFormats.TypesOf(format).Select(type => NSPasteboard.DataOf(pasteboard, type))
            .FirstOrDefault(bytes => bytes != null);

    private string[] Files()
    {
        var items = NSPasteboard.ItemsOf(pasteboard);
        var paths = new List<string>();
        for (var i = 0; i < NSArray.CountOf(items); i++)
        {
            if (NSPasteboard.DataOf(NSArray.ObjectAt(items, i), PasteboardFormats.FileUrl) is { } url &&
                NSURL.ToPath(Encoding.UTF8.GetString(url)) is { } path)
            {
                paths.Add(path);
            }
        }

        return paths.Count > 0 ? paths.ToArray() : null;
    }

    private void InPool(Action action)
    {
        lock (_lock)
        {
            var pool = ObjCRuntime.PushAutoreleasePool();
            try
            {
                action();
            }
            finally
            {
                ObjCRuntime.PopAutoreleasePool(pool);
            }
        }
    }
}
