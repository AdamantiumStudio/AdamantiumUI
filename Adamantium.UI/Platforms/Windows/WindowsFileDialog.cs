using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.Win32;
using Adamantium.Win32.Shell;

namespace Adamantium.UI.Platforms.Windows;

/// <summary>The shell's open and save dialogs, registered on <see cref="FileDialog.Platform"/> by the Windows platform.
/// Each runs modal on a thread of its own: the shell takes seconds to bring one up, and the window system's thread
/// goes on drawing frames meanwhile.</summary>
internal sealed class WindowsFileDialog(IWindowSystem windowSystem) : IFileDialogPlatform
{
    public Task<string> SaveAsync(SaveFileRequest request) =>
        ShowAsync(request?.Owner, owner => Save(request, owner));

    public Task<string> OpenAsync(OpenFileRequest request) =>
        ShowAsync(request?.Owner, owner => Open(request, owner));

    public Task<IReadOnlyList<string>> OpenManyAsync(OpenFileRequest request) =>
        ShowAsync(request?.Owner, owner => OpenMany(request, owner));

    public Task<string> OpenFolderAsync(OpenFolderRequest request) =>
        ShowAsync(request?.Owner, owner => OpenFolder(request, owner));

    private async Task<T> ShowAsync<T>(IntPtr? asked, Func<IntPtr, T> show)
    {
        // Found on the window system's thread: the active window is a thread's own.
        var owner = await windowSystem.AskAsync(() => WindowsDialogOwner.Of(asked ?? IntPtr.Zero));
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                answer.SetResult(show(owner));
            }
            catch (Exception exception)
            {
                answer.SetException(exception);
            }
        }) { IsBackground = true, Name = "File dialog" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return await answer.Task;
    }

    [SupportedOSPlatform("windows")]
    private static string Save(SaveFileRequest request, IntPtr owner)
    {
        var clsid = ShellDialog.ClsidFileSaveDialog;
        var iid = ShellDialog.IidFileSaveDialog;

        if (Win32Interop.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Interop.ClsCtxInprocServer, ref iid,
                out var instance) != 0 || instance is not IFileSaveDialog dialog)
            return null;

        try
        {
            Prepare(dialog, request);

            // Every non-zero answer means no file, and canceling is the usual one. Nothing to report either way: the
            // user closing a dialog is not a failure, and neither is a shell that refused to open one.
            if (dialog.Show(owner) != 0) return null;
            if (dialog.GetResult(out var item) != 0) return null;

            return PathOf(item);
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    [SupportedOSPlatform("windows")]
    private static string Open(OpenFileRequest request, IntPtr owner)
    {
        var clsid = ShellDialog.ClsidFileOpenDialog;
        var iid = ShellDialog.IidFileOpenDialog;

        if (Win32Interop.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Interop.ClsCtxInprocServer, ref iid,
                out var instance) != 0 || instance is not IFileOpenDialog dialog)
            return null;

        try
        {
            Prepare(dialog, request);

            if (dialog.Show(owner) != 0) return null;
            if (dialog.GetResult(out var item) != 0) return null;

            return PathOf(item);
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<string> OpenMany(OpenFileRequest request, IntPtr owner)
    {
        var clsid = ShellDialog.ClsidFileOpenDialog;
        var iid = ShellDialog.IidFileOpenDialog;

        if (Win32Interop.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Interop.ClsCtxInprocServer, ref iid,
                out var instance) != 0 || instance is not IFileOpenDialog dialog)
            return [];

        try
        {
            Prepare(dialog, request);
            if (dialog.GetOptions(out var options) == 0) dialog.SetOptions(options | ShellDialog.AllowMultiSelect);

            if (dialog.Show(owner) != 0) return [];
            if (dialog.GetResults(out var items) != 0 || items == null) return [];

            try
            {
                if (items.GetCount(out var count) != 0) return [];

                var paths = new List<string>((int)count);
                for (var index = 0u; index < count; index++)
                {
                    // An item with no path on disk - a phone, a library - is not a file to open.
                    if (items.GetItemAt(index, out var item) == 0 && PathOf(item) is { } path) paths.Add(path);
                }

                return paths;
            }
            finally
            {
                Marshal.ReleaseComObject(items);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    [SupportedOSPlatform("windows")]
    private static string OpenFolder(OpenFolderRequest request, IntPtr owner)
    {
        var clsid = ShellDialog.ClsidFileOpenDialog;
        var iid = ShellDialog.IidFileOpenDialog;

        if (Win32Interop.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Interop.ClsCtxInprocServer, ref iid,
                out var instance) != 0 || instance is not IFileOpenDialog dialog)
            return null;

        try
        {
            if (dialog.GetOptions(out var options) == 0)
            {
                dialog.SetOptions(options | ShellDialog.PickFolders | ShellDialog.ForceFileSystem |
                                  ShellDialog.PathMustExist);
            }

            if (!string.IsNullOrEmpty(request?.Title)) dialog.SetTitle(request.Title);

            if (Named(request?.Key) is { } id) dialog.SetClientGuid(ref id);

            if (dialog.Show(owner) != 0) return null;
            if (dialog.GetResult(out var item) != 0) return null;

            return PathOf(item);
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    private static void Prepare(IFileOpenDialog dialog, OpenFileRequest request)
    {
        // A file being OPENED has to be there - both the file and the folder it is named in. Added to the dialog's own
        // flags for the same reason the save side adds to them.
        if (dialog.GetOptions(out var options) == 0)
        {
            dialog.SetOptions(options | ShellDialog.ForceFileSystem | ShellDialog.FileMustExist |
                              ShellDialog.PathMustExist);
        }

        if (request == null) return;

        if (!string.IsNullOrEmpty(request.Title)) dialog.SetTitle(request.Title);

        if (Named(request.Key) is { } id) dialog.SetClientGuid(ref id);

        var types = Filters(request.FileTypes);
        if (types.Length > 0) dialog.SetFileTypes((uint)types.Length, types);
    }

    [SupportedOSPlatform("windows")]
    private static void Prepare(IFileSaveDialog dialog, SaveFileRequest request)
    {
        // Read the flags and ADD to them. Setting them outright would drop the ones a save dialog carries by default -
        // among them the prompt before replacing an existing file.
        if (dialog.GetOptions(out var options) == 0)
            dialog.SetOptions(options | ShellDialog.OverwritePrompt | ShellDialog.ForceFileSystem);

        if (request == null) return;

        if (!string.IsNullOrEmpty(request.Title)) dialog.SetTitle(request.Title);
        if (!string.IsNullOrEmpty(request.FileName)) dialog.SetFileName(request.FileName);
        if (!string.IsNullOrEmpty(request.DefaultExtension)) dialog.SetDefaultExtension(request.DefaultExtension);

        if (Named(request.Key) is { } id) dialog.SetClientGuid(ref id);

        var types = Filters(request.FileTypes);
        if (types.Length > 0) dialog.SetFileTypes((uint)types.Length, types);

        // After the client GUID: set before it, the folder remembered under the key wins.
        if (System.IO.Directory.Exists(request.Folder) && ItemOf(System.IO.Path.GetFullPath(request.Folder)) is { } folder)
        {
            try { dialog.SetFolder(folder); }
            finally { Marshal.ReleaseComObject(folder); }
        }
    }

    [SupportedOSPlatform("windows")]
    private static IShellItem ItemOf(string path)
    {
        var iid = typeof(IShellItem).GUID;
        return Win32Interop.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item) == 0 ? item : null;
    }

    // A NAME TURNED INTO THE IDENTIFIER THE SHELL WANTS, and the same name always gives the same one - which is the
    // whole point: the size and place a person dragged a dialog into come back because it is recognized as the same
    // dialog. Built from the name's own bytes rather than read from a table, so a name coined in an application nobody
    // here knows about works exactly as well as one of ours.
    private static Guid? Named(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;

        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key.Trim()));
        var bytes = new byte[16];

        Array.Copy(hash, bytes, 16);

        return new Guid(bytes);
    }

    private static FilterSpec[] Filters(IReadOnlyList<FileType> types)
    {
        if (types == null || types.Count == 0) return Array.Empty<FilterSpec>();

        var specs = new List<FilterSpec>(types.Count);
        foreach (var type in types)
        {
            if (type == null || type.Extensions.Count == 0) continue;

            var patterns = new string[type.Extensions.Count];
            for (var i = 0; i < patterns.Length; i++) patterns[i] = "*." + type.Extensions[i];

            // An unnamed type is called by its patterns: an empty line in the list is a choice nobody can read.
            var joined = string.Join(";", patterns);
            specs.Add(new FilterSpec { Name = string.IsNullOrEmpty(type.Name) ? joined : type.Name, Patterns = joined });
        }

        return specs.ToArray();
    }

    [SupportedOSPlatform("windows")]
    private static string PathOf(IShellItem item)
    {
        if (item == null) return null;

        try
        {
            if (item.GetDisplayName(ShellDialog.SigdnFileSysPath, out var name) != 0) return null;

            try { return Marshal.PtrToStringUni(name); }
            finally { Marshal.FreeCoTaskMem(name); }
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }
}
