using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.DBus;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.Linux;

/// <summary>The desktop's own open and save dialogs, through the FileChooser portal: the answer comes as the portal's
/// signal, and the windows go on meanwhile.</summary>
internal sealed class PortalFileDialog : IFileDialogPlatform
{
    private const string Portal = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string FileChooser = "org.freedesktop.portal.FileChooser";
    private const string Request = "org.freedesktop.portal.Request";
    private const string BusName = "org.freedesktop.DBus";
    private const string BusPath = "/org/freedesktop/DBus";

    private readonly Func<IntPtr, string> parentOf;
    private int requests;

    /// <param name="parentOf">The portal's name of the window a dialog belongs to, from its handle; empty for none.</param>
    public PortalFileDialog(Func<IntPtr, string> parentOf)
    {
        this.parentOf = parentOf;
    }

    public async Task<string> SaveAsync(SaveFileRequest request)
    {
        var path = (await AskAsync("SaveFile", request?.Owner ?? IntPtr.Zero, request?.Title ?? "Save",
            SaveOptions(request), response => Saved(response, request?.FileTypes))).FirstOrDefault();
        if (path != null && request?.DefaultExtension is { Length: > 0 } extension && Path.GetExtension(path).Length == 0)
        {
            path += "." + extension;
        }

        return path;
    }

    public async Task<string> OpenAsync(OpenFileRequest request) =>
        (await AskAsync("OpenFile", request?.Owner ?? IntPtr.Zero, request?.Title ?? "Open", Options(request?.FileTypes)))
            .FirstOrDefault();

    public Task<IReadOnlyList<string>> OpenManyAsync(OpenFileRequest request) =>
        AskAsync("OpenFile", request?.Owner ?? IntPtr.Zero, request?.Title ?? "Open", ManyOptions(request?.FileTypes));

    // A portal older than FileChooser 3 does not know "directory" and lets a file be chosen: that is no answer here.
    public async Task<string> OpenFolderAsync(OpenFolderRequest request) =>
        (await AskAsync("OpenFile", request?.Owner ?? IntPtr.Zero, request?.Title ?? "Choose a folder", FolderOptions()))
            .FirstOrDefault() is { } path
        && Directory.Exists(path)
            ? path
            : null;

    /// <summary>The options of an open dialog that lets several files be chosen at once.</summary>
    public static Dictionary<string, DBusVariant> ManyOptions(IReadOnlyList<FileType> fileTypes)
    {
        var options = Options(fileTypes);
        options["multiple"] = DBusVariant.Boolean(true);
        return options;
    }

    /// <summary>The options of a save dialog: the filters, the name, and the folder - as bytes ending in a zero.</summary>
    public static Dictionary<string, DBusVariant> SaveOptions(SaveFileRequest request)
    {
        var options = Options(request?.FileTypes);
        if (request?.FileName is { Length: > 0 } name)
        {
            options["current_name"] = DBusVariant.String(name);
        }

        if (Directory.Exists(request?.Folder))
        {
            var folder = Path.GetFullPath(request.Folder);
            options["current_folder"] = new DBusVariant("ay", System.Text.Encoding.UTF8.GetBytes(folder + "\0"));
        }

        return options;
    }

    /// <summary>The options of an open dialog that chooses a folder.</summary>
    public static Dictionary<string, DBusVariant> FolderOptions() => new() { ["directory"] = DBusVariant.Boolean(true) };

    /// <summary>The filters for these file types, as the portal takes them: glob patterns, the first one selected.</summary>
    public static Dictionary<string, DBusVariant> Options(IReadOnlyList<FileType> fileTypes)
    {
        var options = new Dictionary<string, DBusVariant>();
        var filters = (fileTypes ?? []).Where(type => type.Extensions.Count > 0)
            .Select(type => (object)new object[]
            {
                type.Name,
                type.Extensions.SelectMany(extension => new[] { extension.ToLowerInvariant(), extension.ToUpperInvariant() })
                    .Distinct().Select(extension => (object)new object[] { 0u, "*." + extension }).ToList(),
            })
            .ToList();
        if (filters.Count > 0)
        {
            options["filters"] = new DBusVariant("a(sa(us))", filters);
            options["current_filter"] = new DBusVariant("(sa(us))", filters[0]);
        }

        return options;
    }

    // The local files chosen; none when nothing was, or the portal could not be asked.
    private async Task<IReadOnlyList<string>> AskAsync(string method, IntPtr owner, string title,
        Dictionary<string, DBusVariant> options, Func<DBusMessage, IReadOnlyList<string>> read = null)
    {
        try
        {
            using var bus = DBusConnection.ConnectSession();
            var token = $"adamantium{Interlocked.Increment(ref requests)}";
            options["handle_token"] = DBusVariant.String(token);
            var requestPath = $"{PortalPath}/request/{bus.UniqueName.TrimStart(':').Replace('.', '_')}/{token}";
            var answered = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (bus.Subscribe(Portal, requestPath, Request, "Response", response =>
                   {
                       try
                       {
                           answered.TrySetResult((read ?? AllChosen)(response));
                       }
                       finally
                       {
                           answered.TrySetResult([]);
                       }
                   }))
            using (bus.Subscribe(BusName, BusPath, BusName, "NameOwnerChanged", change =>
                   {
                       var reader = change.Reader();
                       var name = reader.ReadString();
                       reader.ReadString();
                       var newOwner = reader.ReadString();
                       if (name == Portal && newOwner.Length == 0)
                       {
                           answered.TrySetResult([]);
                       }
                   }))
            {
                bus.Call(DBusMessage.MethodCall(Portal, PortalPath, FileChooser, method, "ssa{sv}", writer =>
                {
                    writer.WriteString(parentOf?.Invoke(owner) ?? string.Empty);
                    writer.WriteString(title);
                    writer.WriteDictionary(options);
                }));
                return await answered.Task;
            }
        }
        catch (Exception e) when (e is DBusException or SocketException or IOException)
        {
            return [];
        }
    }

    /// <summary>The path a Response signal carries; null when the user chose nothing, or something that is not a local
    /// file.</summary>
    internal static string Chosen(DBusMessage response) => AllChosen(response).FirstOrDefault();

    /// <summary>The path a Response signal of a save dialog carries, as <see cref="AllChosen"/> reads it, with the
    /// extension of the kind chosen there: a portal may leave the name with that of the kind it was offered with.</summary>
    internal static IReadOnlyList<string> Saved(DBusMessage response, IReadOnlyList<FileType> types)
    {
        var chosen = AllChosen(response);
        var offered = FileTypes.Offered(types);
        var reader = response.Reader();
        reader.ReadUInt32();
        var results = (Dictionary<object, object>)reader.ReadValue("a{sv}");
        if (chosen.Count == 0 || !results.TryGetValue("current_filter", out var filter)
            || (((DBusVariant)filter).Value as IReadOnlyList<object>)?[0] is not string name
            || offered.FirstOrDefault(type => type.Name == name) is not { } kind)
        {
            return chosen;
        }

        return [offered.Aggregate(chosen[0], (path, other) => FileTypes.Renamed(path, other, kind))];
    }

    /// <summary>The local files a Response signal carries, in its order; what is not a local file is passed by.</summary>
    internal static IReadOnlyList<string> AllChosen(DBusMessage response)
    {
        var reader = response.Reader();
        var code = reader.ReadUInt32();
        var results = (Dictionary<object, object>)reader.ReadValue("a{sv}");
        if (code != 0 || !results.TryGetValue("uris", out var uris) || ((DBusVariant)uris).Value is not List<object> list)
        {
            return [];
        }

        return list.Select(item => Uri.TryCreate(item as string, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : null)
            .Where(path => path != null)
            .ToArray();
    }
}
