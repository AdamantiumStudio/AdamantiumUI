using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The clipboard of iPadOS: text, HTML, RTF, pictures, files and one's own formats. The system asks the user
/// before it gives what another application copied.</summary>
internal sealed class IOSClipboard : IClipboard
{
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
        {
            return;
        }

        var files = new List<string>();
        var types = new List<string>();
        var data = new List<byte[]>();
        foreach (var format in package.GetFormats())
        {
            if (format == DataFormats.Files)
            {
                files.AddRange((package.Get(format) as IEnumerable<string> ?? []).Where(IsNamed));
            }
            else if (PasteboardFormats.Encode(format, package.Get(format)) is { } encoded)
            {
                types.Add(encoded.Type);
                data.Add(encoded.Bytes);
            }
        }

        if (files.Count > 0 || data.Count > 0)
        {
            InPool(() => UIPasteboard.Write(UIPasteboard.General, CreateItems(types, data, files)));
        }
    }

    public bool Contains(string format)
    {
        var contains = false;
        InPool(() => contains = PasteboardFormats.TypesOf(format).Any(Has));
        return contains;
    }

    public object GetData(string format)
    {
        object value = null;
        InPool(() => value = format == DataFormats.Files ? ReadFiles() : ReadFirst(format));
        return value;
    }

    // The first has every format, and the first file; each other file is one more.
    private static IntPtr[] CreateItems(List<string> types, List<byte[]> data, List<string> files)
    {
        var items = new IntPtr[Math.Max(1, files.Count)];
        for (var index = 0; index < items.Length; index++)
        {
            string[] itemTypes = index == 0 ? [.. types] : [];
            byte[][] itemData = index == 0 ? [.. data] : [];
            if (index < files.Count)
            {
                itemTypes = [PasteboardFormats.FileUrl, .. itemTypes];
                itemData = [Encoding.UTF8.GetBytes(NSURL.FromPath(files[index])), .. itemData];
            }

            items[index] = NSDictionary.Create(itemTypes,
                Array.ConvertAll(itemData, bytes => NSData.Create(bytes)));
        }

        return items;
    }

    private static object ReadFirst(string format)
    {
        var type = PasteboardFormats.TypesOf(format).FirstOrDefault(Has);
        return type == null
            ? null
            : PasteboardFormats.Decode(format, UIPasteboard.DataOf(UIPasteboard.General, type).FirstOrDefault());
    }

    private static string[] ReadFiles()
    {
        var paths = UIPasteboard.DataOf(UIPasteboard.General, PasteboardFormats.FileUrl)
            .Select(url => NSURL.ToPath(Encoding.UTF8.GetString(url)))
            .Where(IsNamed)
            .ToArray();
        return paths.Length > 0 ? paths : null;
    }

    private static bool Has(string type) => UIPasteboard.Contains(UIPasteboard.General, type);

    private static bool IsNamed(string path) => !string.IsNullOrEmpty(path);

    private static void InPool(Action action)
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
