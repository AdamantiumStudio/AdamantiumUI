using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>What a package has but files, as another application takes it: what the package promises is made when it is
/// asked for. An Objective-C object that <see cref="NSItemProvider"/> retains.</summary>
internal sealed unsafe class IOSDraggedData
{
    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumDraggedData", "NSObject")
        .AddProtocol(NSItemProvider.WritingProtocol)
        .AddClassMethod(NSItemProvider.WritableTypesMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetNoTypes, "@@:")
        .AddMethod(NSItemProvider.WritableTypesMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetTypes, "@@:")
        .AddMethod(NSItemProvider.WriteMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Write, "@@:@@?")
        .AddMethod("dealloc", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&Deallocate, "v@:")
        .Register();

    private readonly IDataPackage _package;
    private readonly List<string> _types = [];
    private readonly Dictionary<string, byte[]> _data = [];
    private readonly Dictionary<string, string> _promised = [];

    private IOSDraggedData(IDataPackage package)
    {
        _package = package;
        foreach (var format in package.GetFormats().Where(format => format != DataFormats.Files))
        {
            if (package.IsDeferred(format))
            {
                var type = PasteboardFormats.TypesOf(format)[0];
                _types.Add(type);
                _promised[type] = format;
            }
            else if (PasteboardFormats.Encode(format, package.Get(format)) is { } encoded)
            {
                Add(encoded.Type, encoded.Bytes);
            }
        }

        if (PasteboardFormats.EncodeBareText(package) is { } text)
        {
            Add(text.Type, text.Bytes);
        }
    }

    private void Add(string type, byte[] bytes)
    {
        _types.Add(type);
        _data[type] = bytes;
    }

    /// <summary>Has <paramref name="provider"/> give what <paramref name="package"/> has but files.</summary>
    internal static void Register(IntPtr provider, IDataPackage package)
    {
        var data = new IOSDraggedData(package);
        if (data._types.Count == 0)
        {
            return;
        }

        var source = NSObject.New(Class);
        ObjCManagedObject.Attach(source, data);
        NSItemProvider.RegisterObject(provider, source);
        NSObject.Release(source);
    }

    // On a thread of the system's.
    private byte[] Make(string type)
    {
        if (_data.TryGetValue(type, out var bytes))
        {
            return bytes;
        }

        if (!_promised.TryGetValue(type, out var format))
        {
            return null;
        }

        try
        {
            return PasteboardFormats.EncodeAs(type, format, _package.Get(format));
        }
        catch (Exception e)
        {
            Serilog.Log.Logger.Warning(e, "What a drag promised as {Format} could not be made", format);
            return null;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr GetNoTypes(IntPtr self, IntPtr selector) => NSArray.Create([]);

    [UnmanagedCallersOnly]
    private static IntPtr GetTypes(IntPtr self, IntPtr selector)
    {
        var types = ObjCManagedObject.Get<IOSDraggedData>(self)._types.ConvertAll(NSString.Create);
        var array = NSArray.Create(CollectionsMarshal.AsSpan(types));
        types.ForEach(NSObject.Release);
        return array;
    }

    // It is made at once: there is no progress to answer with.
    [UnmanagedCallersOnly]
    private static IntPtr Write(IntPtr self, IntPtr selector, IntPtr type, IntPtr completionHandler)
    {
        var bytes = ObjCManagedObject.Get<IOSDraggedData>(self).Make(NSString.ToManaged(type));
        NSItemProvider.Give(completionHandler, bytes == null ? IntPtr.Zero : NSData.Create(bytes));
        return IntPtr.Zero;
    }

    [UnmanagedCallersOnly]
    private static void Deallocate(IntPtr self, IntPtr selector)
    {
        ObjCManagedObject.Release(self);
        NSObject.PassOnDeallocate(self, selector);
    }
}
