using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Adamantium.MacOS.AppKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The system's open and save dialogs, run modal on the window system's thread - at once when asked there; the
/// frames go on from the modal loop's ticks while the panel is up.</summary>
internal sealed class MacOSFileDialog(IWindowSystem windowSystem) : IFileDialogPlatform
{
    private const string IdentifierPrefix = "Adamantium.FileDialog.";

    public async Task<string> SaveAsync(SaveFileRequest request)
    {
        var path = await AskAsync(() =>
        {
            var panel = NSSavePanel.CreateSave();
            if (request?.FileName is { Length: > 0 } name)
                NSSavePanel.SetName(panel, name);
            if (Directory.Exists(request?.Folder))
                NSSavePanel.SetFolder(panel, Path.GetFullPath(request.Folder));
            return Run(panel, request?.Title, request?.Key, request?.FileTypes);
        });
        return path != null && request?.DefaultExtension is { Length: > 0 } extension && Path.GetExtension(path).Length == 0
            ? path + "." + extension
            : path;
    }

    public Task<string> OpenAsync(OpenFileRequest request) => AskAsync(() =>
        Run(NSSavePanel.CreateOpen(folders: false), request?.Title, request?.Key, request?.FileTypes));

    public async Task<IReadOnlyList<string>> OpenManyAsync(OpenFileRequest request) => await AskAsync(() =>
    {
        var panel = NSSavePanel.CreateOpen(folders: false);
        NSSavePanel.SetAllowsMany(panel, true);
        return Run(panel, request?.Title, request?.Key, request?.FileTypes, NSSavePanel.RunForMany);
    }) ?? [];

    public Task<string> OpenFolderAsync(OpenFolderRequest request) => AskAsync(() =>
        Run(NSSavePanel.CreateOpen(folders: true), request?.Title, request?.Key, null));

    private static string Run(IntPtr panel, string title, string key, IReadOnlyList<FileType> fileTypes) =>
        Run(panel, title, key, fileTypes, NSSavePanel.Run);

    private static T Run<T>(IntPtr panel, string title, string key, IReadOnlyList<FileType> fileTypes,
        Func<IntPtr, T> run)
    {
        if (!string.IsNullOrEmpty(title))
            NSSavePanel.SetMessage(panel, title);
        if (!string.IsNullOrEmpty(key))
            NSSavePanel.SetIdentifier(panel, IdentifierPrefix + key);
        using var types = new MacOSFileTypeList(panel, fileTypes);
        return run(panel);
    }

    private Task<T> AskAsync<T>(Func<T> ask) => windowSystem.AskAsync(ask);
}
