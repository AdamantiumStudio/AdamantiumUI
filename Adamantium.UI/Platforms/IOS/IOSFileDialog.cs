using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.UniformTypeIdentifiers;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The system's sheets to open and to save files, over the windows of a scene. What the user chose there, and
/// nothing beside it, the application has access to until the process ends.</summary>
internal sealed class IOSFileDialog : IFileDialogPlatform
{
    private const string UsualName = "Untitled";

    private readonly IOSPlatform _platform;
    private readonly IntPtr _observer;
    private readonly IntPtr _onGone;
    private readonly List<IOSFilePicker> _pickers = [];

    // The URLs that hold access to the user's files, by path; choosing a file again replaces its URL.
    private readonly Dictionary<string, IntPtr> _accessed = [];

    internal IOSFileDialog(IOSPlatform platform)
    {
        _platform = platform;
        _observer = IOSFilePickerObserver.Create(this);
        _onGone = IOSFilePickerObserver.CreateGone(_observer);
    }

    // UIKit asks where to put a file there is: an empty one goes there, for the application to write.
    public async Task<string> SaveAsync(SaveFileRequest request)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, NameOf(request));
            File.WriteAllBytes(path, []);
            return (await AskAsync(request?.Owner ?? IntPtr.Zero, () =>
            {
                var picker = UIDocumentPickerViewController.CreateForExporting(NSArray.Create([NSURL.Create(path)]));
                if (Directory.Exists(request?.Folder))
                {
                    UIDocumentPickerViewController.SetFolder(picker, Path.GetFullPath(request.Folder));
                }

                return picker;
            })).FirstOrDefault();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    public async Task<string> OpenAsync(OpenFileRequest request) => (await OpenAsync(request, false)).FirstOrDefault();

    public Task<IReadOnlyList<string>> OpenManyAsync(OpenFileRequest request) => OpenAsync(request, true);

    public async Task<string> OpenFolderAsync(OpenFolderRequest request) =>
        (await AskAsync(request?.Owner ?? IntPtr.Zero, () => UIDocumentPickerViewController.CreateForOpening(
            NSArray.Create([UTType.FromIdentifier(UTType.Folder)])))).FirstOrDefault();

    /// <summary>The user answered <paramref name="handle"/>, UIKit's picker, by <paramref name="urls"/>, an NSArray of
    /// NSURLs; null for nothing.</summary>
    internal void TakeAnswer(IntPtr handle, IntPtr urls)
    {
        if (_pickers.Find(picker => picker.IsAsking && picker.Handle == handle) is not { } answered)
        {
            return;
        }

        var paths = new string[NSArray.CountOf(urls)];
        for (var index = 0; index < paths.Length; index++)
        {
            paths[index] = Access(NSArray.ObjectAt(urls, index));
        }

        answered.Finish(paths, _onGone);
        if (_pickers.FindLast(picker => picker.IsAsking && picker.Scene == answered.Scene) is { } under)
        {
            under.TakeKeyboard();
        }
        else
        {
            _platform.ActivateFront(answered.Scene);
        }
    }

    /// <summary>Lets go of the pickers that are answered, and gone from the user's sight.</summary>
    internal void CloseAnswered() => Close(picker => !picker.IsAsking);

    /// <summary>UIKit let go of <paramref name="scene"/>: nothing is chosen in it any more.</summary>
    internal void LeaveScene(IOSScene scene) => Close(picker => picker.Scene == scene);

    /// <summary>What a file is saved under to begin with: with an extension if any is known, for the sheet asks for
    /// none.</summary>
    internal static string NameOf(SaveFileRequest request)
    {
        // The one letter a name cannot have here.
        var name = string.IsNullOrWhiteSpace(request?.FileName) ? UsualName : request.FileName.Replace('/', '_');
        if (Path.HasExtension(name))
        {
            return name;
        }

        var extension = string.IsNullOrEmpty(request?.DefaultExtension)
            ? FileTypes.Offered(request?.FileTypes).SelectMany(FileTypes.ExtensionsOf).FirstOrDefault()
            : request.DefaultExtension;
        return string.IsNullOrEmpty(extension) ? name : name + "." + extension;
    }

    /// <summary>The extensions of all kinds of file on offer, for the sheet has no list of them to pick one from; none
    /// when any file will do.</summary>
    internal static IReadOnlyList<string> ExtensionsOf(IReadOnlyList<FileType> fileTypes)
    {
        var kinds = FileTypes.Offered(fileTypes).Select(FileTypes.ExtensionsOf).ToArray();
        return kinds.Any(extensions => extensions.Count == 0)
            ? []
            : kinds.SelectMany(extensions => extensions).ToArray();
    }

    private Task<IReadOnlyList<string>> OpenAsync(OpenFileRequest request, bool many)
    {
        var extensions = ExtensionsOf(request?.FileTypes);
        return AskAsync(request?.Owner ?? IntPtr.Zero, () =>
        {
            var types = UTType.FromExtensions(extensions);
            var picker = UIDocumentPickerViewController.CreateForOpening(NSArray.CountOf(types) == 0
                ? NSArray.Create([UTType.FromIdentifier(UTType.Item)])
                : types);
            UIDocumentPickerViewController.SetAllowsMany(picker, many);
            return picker;
        });
    }

    private Task<IReadOnlyList<string>> AskAsync(IntPtr owner, Func<IntPtr> create)
    {
        var picker = new IOSFilePicker();
        _platform.RunOnMainThread(() =>
        {
            var scene = _platform.FindWindow(owner)?.Scene ?? _platform.ActiveScene;
            if (scene.Handle == IntPtr.Zero)
            {
                picker.Close();
                return;
            }

            // Keys that come up from now on are told to the sheet.
            _platform.ReleaseKeys();
            var handle = create();
            UIDocumentPickerViewController.SetDelegate(handle, _observer);
            _pickers.Add(picker);
            picker.Show(handle, scene);
            NSObject.Release(handle);
        });
        return picker.Answer;
    }

    private string Access(IntPtr url)
    {
        var path = NSURL.PathOf(url);
        if (!NSURL.StartAccess(url))
        {
            // The application's own.
            return path;
        }

        if (_accessed.Remove(path, out var previous))
        {
            NSURL.StopAccess(previous);
            NSObject.Release(previous);
        }

        _accessed[path] = NSObject.Retain(url);
        return path;
    }

    private void Close(Predicate<IOSFilePicker> isDone)
    {
        foreach (var picker in _pickers.FindAll(isDone))
        {
            _pickers.Remove(picker);
            picker.Close();
        }
    }
}
