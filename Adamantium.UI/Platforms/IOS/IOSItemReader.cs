using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Reads what another application dropped (<see cref="NSItemProvider"/>): asked for within the drop, it comes
/// later, on threads of the system's. What cannot be read is logged, and comes as nothing.</summary>
internal static unsafe class IOSItemReader
{
    /// <summary>The bytes of <paramref name="type"/>; null for nothing.</summary>
    internal static Task<byte[]> ReadDataAsync(IntPtr provider, string type)
    {
        var read = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var onLoaded = ObjCBlock.CreateOwned((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnData, read);
        NSItemProvider.LoadData(provider, type, onLoaded);
        NSObject.Release(onLoaded);
        return read.Task;
    }

    /// <summary>The address of a link, as text in UTF-8; null for nothing.</summary>
    internal static Task<byte[]> ReadLinkAsync(IntPtr provider)
    {
        var read = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var onLoaded = ObjCBlock.CreateOwned((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnLink, read);
        NSItemProvider.LoadLink(provider, onLoaded);
        NSObject.Release(onLoaded);
        return read.Task;
    }

    /// <summary>A file of <paramref name="type"/>: the user's own where it may be opened, else a copy of the
    /// application's; an NSURL, owned by the caller; null for nothing.</summary>
    internal static Task<IntPtr> ReadFileAsync(IntPtr provider, string type)
    {
        var read = new TaskCompletionSource<IntPtr>(TaskCreationOptions.RunContinuationsAsynchronously);
        var onLoaded =
            ObjCBlock.CreateOwned((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte, IntPtr, void>)&OnFile, read);
        NSItemProvider.LoadFileInPlace(provider, type, onLoaded);
        NSObject.Release(onLoaded);
        return read.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnData(IntPtr block, IntPtr data, IntPtr error)
    {
        LogFailure(data);
        ObjCBlock.TargetOf<TaskCompletionSource<byte[]>>(block).SetResult(NSData.ToManaged(data));
    }

    [UnmanagedCallersOnly]
    private static void OnLink(IntPtr block, IntPtr url, IntPtr error)
    {
        LogFailure(url);
        ObjCBlock.TargetOf<TaskCompletionSource<byte[]>>(block)
            .SetResult(url == IntPtr.Zero ? null : Encoding.UTF8.GetBytes(NSURL.AddressOf(url)));
    }

    [UnmanagedCallersOnly]
    private static void OnFile(IntPtr block, IntPtr url, byte isInPlace, IntPtr error)
    {
        LogFailure(url);
        ObjCBlock.TargetOf<TaskCompletionSource<IntPtr>>(block)
            .SetResult(NSObject.Retain(isInPlace != 0 || url == IntPtr.Zero ? url : Copy(url)));
    }

    // The system's own copy is gone as soon as it has told of it.
    private static IntPtr Copy(IntPtr url)
    {
        var path = NSURL.PathOf(url);
        try
        {
            var copy = Path.Combine(Directory.CreateTempSubdirectory().FullName, Path.GetFileName(path));
            if (NSFileManager.Copy(path, copy))
            {
                return NSURL.Create(copy);
            }
        }
        catch (IOException)
        {
            // Said below, as of a copy that fails.
        }

        LogFailure(IntPtr.Zero);
        return IntPtr.Zero;
    }

    private static void LogFailure(IntPtr answer)
    {
        if (answer == IntPtr.Zero)
        {
            Serilog.Log.Logger.Warning("A piece of what was dropped could not be read");
        }
    }
}
