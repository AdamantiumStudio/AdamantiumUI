using System.Runtime.Loader;
using Adamantium.UI.Markup;
using Serilog;
using Adamantium.UI.Core.Markup.HotReload;

namespace Adamantium.UI.Core.Markup;

/// <summary>
/// Applies a saved markup file to the running application: every view, window and control built from it takes the
/// change in place at the loop's next frame, keeping what did not change. Only what generated code reports through
/// <see cref="Track"/> takes part - a debug build with AdamantiumAumlHotReload. A version that does not build is
/// reported and the running one stays. Do not wait for <see cref="ApplyAsync"/> on the loop thread: the loop applies it.
/// </summary>
public static class MarkupHotReload
{
    private const int SaveAttempts = 20;
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan LoopPatience = TimeSpan.FromSeconds(10);

    private static readonly object Sync = new();
    // By path, one for each load of the code built from the file: while a build replaces another, both are there.
    private static readonly Dictionary<string, List<TrackedMarkup>> Files = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, FileSystemWatcher> Watchers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Changed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Timer SettleTimer = new(_ => ApplyChanged(), null, Timeout.Infinite, Timeout.Infinite);
    private static volatile MarkupReloadMode _mode;

    /// <summary>Raised on the loop thread once a saved file is in place in its live instances.</summary>
    public static event Action<MarkupReloadReport> Reloaded;

    /// <summary>Raised when a saved file is not applied - it does not build, or applying it failed - with why.</summary>
    public static event Action<MarkupReloadReport> Failed;

    /// <summary>When a saved change is applied. Switching back to OnSave applies what Manual gathered.</summary>
    public static MarkupReloadMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            if (value == MarkupReloadMode.OnSave)
            {
                SettleTimer.Change(Settle, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Tracked files changed on disk and not applied yet; in Manual mode, everything saved since the last apply.</summary>
    public static IReadOnlyList<string> ChangedFiles
    {
        get
        {
            lock (Sync)
            {
                DropApplied();
                return Changed.ToList();
            }
        }
    }

    /// <summary>Where a reload is carried to the trees' thread: the application's loop, set by it as it starts; at once
    /// with none.</summary>
    internal static Action<Action> Dispatch { get; set; } = static action => action();

    /// <summary>Called by generated code once <paramref name="instance"/> is built from the markup file at
    /// <paramref name="path"/>, whose text had the <see cref="MarkupHash"/> <paramref name="hash"/>. An instance made after
    /// an edit was built from the compiled markup, so it takes the edits at once. Never throws: a failure here is logged
    /// and the instance simply does not take part.</summary>
    public static void Track(object instance, string path, string hash)
    {
        if (Design.IsDesignMode || instance == null || string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(path);
            var code = AssemblyLoadContext.GetLoadContext(instance.GetType().Assembly);
            TrackedMarkup file;
            lock (Sync)
            {
                file = FilesOf(fullPath).FirstOrDefault(each => each.Code == code) ?? Follow(fullPath, hash, code);
            }

            var diagnostics = new List<string>();
            file.Track(instance, hash, diagnostics);
            LogProblems(fullPath, diagnostics);
        }
        catch (Exception exception)
        {
            Log.Logger.Warning(exception, "Markup hot reload: {File} is not followed", path);
        }
    }

    /// <summary>Treats <paramref name="path"/> as saved, as the watcher would; a save already applied is skipped.</summary>
    public static void NotifyChanged(string path)
    {
        var fullPath = Path.GetFullPath(path);
        lock (Sync)
        {
            if (!Files.ContainsKey(fullPath))
            {
                return;
            }
        }

        // Read outside the lock, compared inside it; and what looks new is read again inside it, since the first read may
        // be older than a save taken to apply meanwhile - a write reports itself as soon as it empties the file. Unread
        // counts as new: a file the save still holds is looked at again once it settles.
        var content = HashOf(ReadText(fullPath, 1));
        lock (Sync)
        {
            if (!Files.ContainsKey(fullPath))
            {
                return;
            }

            if (FilesOf(fullPath).All(file => file.TakenHash != null && file.TakenHash == content)
                || !HasNewSave(fullPath))
            {
                return;
            }

            Changed.Add(fullPath);
        }

        if (_mode == MarkupReloadMode.OnSave)
        {
            SettleTimer.Change(Settle, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// Applies the gathered changes and <paramref name="files"/>, in either mode. Pass the files just saved: the watcher
    /// may not have reported them yet.
    /// </summary>
    /// <returns>One report per tracked file applied - one for each load of its code, while one replaces another.</returns>
    public static async Task<IReadOnlyList<MarkupReloadReport>> ApplyAsync(IEnumerable<string> files = null)
    {
        var due = TakeChanged(files ?? []);
        return await Task.WhenAll(due.Select(file => Task.Run(() => ApplyFileAsync(file)))).ConfigureAwait(false);
    }

    internal static Task CodeUpdatedAsync()
    {
        if (Design.IsDesignMode)
        {
            return Task.CompletedTask;
        }

        List<TrackedMarkup> tracked;
        lock (Sync)
        {
            tracked = Files.Values.SelectMany(files => files).ToList();
        }

        var saved = tracked.Where(IsNewSave).Select(file => file.Path).ToList();

        Log.Logger.Information("Markup hot reload: the application's code was updated; {Count} saved file(s) to apply", saved.Count);
        Dispatcher.ProcessWideChanges.TellEveryContext(RefreshRoots);
        return ApplyAsync(saved);
    }

    internal static void Reset()
    {
        lock (Sync)
        {
            foreach (var watcher in Watchers.Values)
            {
                watcher.Dispose();
            }

            Watchers.Clear();
            Files.Clear();
            Changed.Clear();
        }
    }

    private static List<TrackedMarkup> FilesOf(string path) => Files.TryGetValue(path, out var files) ? files : [];

    // The file as the code loaded in the context was built from it, followed until that code is unloaded.
    private static TrackedMarkup Follow(string path, string hash, AssemblyLoadContext code)
    {
        if (code is { IsCollectible: true } && !Files.Values.Any(files => files.Any(each => each.Code == code)))
        {
            code.Unloading += Forget;
        }

        var onDisk = File.Exists(path) ? ReadText(path, 1) : null;
        var file = new TrackedMarkup(path, BuiltText(path, onDisk, hash), hash, code) { TakenHash = HashOf(onDisk) ?? hash };
        if (!Files.TryGetValue(path, out var loads))
        {
            loads = [];
            Files[path] = loads;
        }

        loads.Add(file);
        Watch(Path.GetDirectoryName(path));
        return file;
    }

    // What is held of the code's files holds its types: let go of, or the code never unloads.
    private static void Forget(AssemblyLoadContext code)
    {
        code.Unloading -= Forget;
        lock (Sync)
        {
            foreach (var (path, files) in Files.ToList())
            {
                files.RemoveAll(file => file.Code == code);
                if (files.Count == 0)
                {
                    Files.Remove(path);
                    Changed.Remove(path);
                }
            }

            foreach (var (directory, watcher) in Watchers.ToList())
            {
                if (!Files.Keys.Any(path => string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase)))
                {
                    watcher.Dispose();
                    Watchers.Remove(directory);
                }
            }
        }
    }

    // Unread is new too: a file the save still holds is looked at again once it settles.
    private static bool IsNewSave(TrackedMarkup file) =>
        file.TakenHash == null || HashOf(ReadText(file.Path, 1)) != file.TakenHash;

    private static bool HasNewSave(string path) => FilesOf(path).Any(IsNewSave);

    private static string HashOf(string text) => text == null ? null : MarkupHash.Of(text);

    private static void DropApplied() => Changed.RemoveWhere(path => !HasNewSave(path));

    // On the context's loop: its trees are measured again, as the code that lays them out may have changed.
    private static void RefreshRoots(IUIContext context)
    {
        foreach (var root in context.LayoutManagers.Select(entry => entry.Key).ToList())
        {
            if (root.VisualParent != null)
            {
                continue;
            }

            (root as IMeasurableComponent)?.InvalidateMeasure();
            foreach (var element in root.GetVisualDescendants())
            {
                (element as IMeasurableComponent)?.InvalidateMeasure();
            }

            VisualTreeNotifications.RaiseStateSwapStarted(root);
        }
    }

    private static string BuiltText(string path, string text, string hash)
    {
        if (!File.Exists(path))
        {
            Log.Logger.Information("Markup hot reload: {File} is not on this machine; it is not followed", path);
            return null;
        }

        if (text != null && MarkupHash.Of(text) == hash)
        {
            return text;
        }

        Log.Logger.Warning("Markup hot reload: {File} is not what the application was built from; rebuild to edit it live", path);
        return null;
    }

    private static void Watch(string directory)
    {
        if (string.IsNullOrEmpty(directory) || Watchers.ContainsKey(directory) || !Directory.Exists(directory))
        {
            return;
        }

        var watcher = new FileSystemWatcher(directory, "*.auml")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
        };
        watcher.Changed += (_, e) => NotifyChanged(e.FullPath);
        watcher.Created += (_, e) => NotifyChanged(e.FullPath);
        watcher.Renamed += (_, e) => NotifyChanged(e.FullPath);
        watcher.EnableRaisingEvents = true;
        Watchers[directory] = watcher;
    }

    private static List<TrackedMarkup> TakeChanged(IEnumerable<string> alsoChanged)
    {
        lock (Sync)
        {
            DropApplied();
            var asked = alsoChanged.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Of one only reported, the code built from the save itself has it already.
            var due = Changed.Union(asked, StringComparer.OrdinalIgnoreCase).SelectMany(FilesOf)
                .Where(file => asked.Contains(file.Path) || IsNewSave(file)).ToList();
            Changed.Clear();
            foreach (var file in due)
            {
                file.TakenHash = HashOf(ReadText(file.Path, 1));
            }

            return due;
        }
    }

    private static void ApplyChanged()
    {
        if (_mode == MarkupReloadMode.Manual)
        {
            return;
        }

        foreach (var file in TakeChanged([]))
        {
            _ = Task.Run(() => ApplyFileAsync(file));
        }
    }

    private static async Task<MarkupReloadReport> ApplyFileAsync(TrackedMarkup file)
    {
        await file.Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var diagnostics = new List<string>();
            if (!IsFollowed(file))
            {
                return Forgotten(file, diagnostics);
            }

            var text = ReadText(file.Path, SaveAttempts);
            var edited = text == null ? null : file.Lower(text, diagnostics);
            if (text == null)
            {
                diagnostics.Add("the file could not be read");
            }
            else if (!file.KnowsWhatWasBuilt)
            {
                diagnostics.Add("it is not what the application was built from; rebuild to edit it live");
            }

            if (edited?.Plan == null || !file.KnowsWhatWasBuilt || diagnostics.Any(ListDiagnosticSink.IsError) || !file.EnsureBuiltPlan())
            {
                return Fail(file, diagnostics);
            }

            // Each instance takes it on the loop of the UI instance it is in.
            var hash = MarkupHash.Of(text);
            if (!IsFollowed(file))
            {
                return Forgotten(file, diagnostics);
            }

            var applying = file.CommitAndTakeByContext(edited, hash)
                .Select(group => ApplyInItsContext(file, group.Context, group.Instances, edited)).ToList();
            try
            {
                var applied = await Task.WhenAll(applying).WaitAsync(LoopPatience).ConfigureAwait(false);
                return Report(file, applied, diagnostics);
            }
            catch (TimeoutException)
            {
                diagnostics.Add("a loop did not take the change");
                return Fail(file, diagnostics);
            }
        }
        finally
        {
            file.Gate.Release();
        }
    }

    // On the context's loop: its instances take the edit, and a style or resource edit restyles that context's theme.
    // Those built in no context are applied where the application applies them.
    private static Task<EditApplied> ApplyInItsContext(TrackedMarkup file, IUIContext context, List<object> instances,
        LoweredDocument edited)
    {
        var done = new TaskCompletionSource<EditApplied>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Apply()
        {
            var diagnostics = new List<string>();
            if (!IsFollowed(file))
            {
                done.SetResult(new EditApplied(0, diagnostics, null));
                return;
            }

            try
            {
                var count = file.Apply(instances, edited, diagnostics);
                if (count > 0 && edited.EntityType is EntityType.StyleSet or EntityType.ResourceDictionary or EntityType.ThemeVariant)
                {
                    var themes = context != null ? context.ThemeManager : UIAppContext.Current?.ThemeManager;
                    (themes as Resources.ThemeManager)?.RefreshFromMarkup();
                }

                done.SetResult(new EditApplied(count, diagnostics, null));
            }
            catch (Exception exception)
            {
                done.SetResult(new EditApplied(0, diagnostics, exception));
            }
        }

        if (context != null)
        {
            context.Dispatcher.Invoke(Apply);
        }
        else
        {
            Dispatch(Apply);
        }

        return done.Task;
    }

    private static MarkupReloadReport Report(TrackedMarkup file, EditApplied[] applied, List<string> diagnostics)
    {
        if (!IsFollowed(file))
        {
            return Forgotten(file, diagnostics);
        }

        foreach (var one in applied)
        {
            diagnostics.AddRange(one.Diagnostics);
            if (one.Failure != null)
                diagnostics.Add(one.Failure.Message);
        }

        if (applied.Any(one => one.Failure != null))
        {
            return Fail(file, diagnostics);
        }

        var count = applied.Sum(one => one.Count);
        var report = new MarkupReloadReport(file.Path, true, count, diagnostics) { IsWhole = !file.MissedEdits };
        Log.Logger.Information("Markup hot reload: {File} applied to {Count} instance(s)", file.Path, count);
        LogProblems(file.Path, diagnostics);

        // Told on the application's loop, as ever.
        Dispatch(() =>
        {
            if (IsFollowed(file))
                Raise(Reloaded, report);
        });
        return report;
    }

    private static MarkupReloadReport Fail(TrackedMarkup file, List<string> diagnostics)
    {
        if (!IsFollowed(file))
        {
            return Forgotten(file, diagnostics);
        }

        Log.Logger.Error("Markup hot reload: {File} was not applied{NewLine}{Messages}", file.Path, Environment.NewLine,
            string.Join(Environment.NewLine, diagnostics));
        var report = new MarkupReloadReport(file.Path, false, 0, diagnostics);
        Raise(Failed, report);
        return report;
    }

    private static bool IsFollowed(TrackedMarkup file)
    {
        lock (Sync)
        {
            return FilesOf(file.Path).Contains(file);
        }
    }

    private static MarkupReloadReport Forgotten(TrackedMarkup file, List<string> diagnostics)
    {
        diagnostics.Add("the file is no longer followed");
        return new MarkupReloadReport(file.Path, false, 0, diagnostics);
    }

    private static void Raise(Action<MarkupReloadReport> handlers, MarkupReloadReport report)
    {
        try
        {
            handlers?.Invoke(report);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Markup hot reload: a handler of its report failed");
        }
    }

    private static void LogProblems(string path, List<string> diagnostics)
    {
        foreach (var message in diagnostics.Where(ListDiagnosticSink.IsError))
        {
            Log.Logger.Warning("Markup hot reload: {File}: {Message}", path, message);
        }
    }

    private static string ReadText(string path, int attempts)
    {
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt < attempts)
                {
                    Thread.Sleep(Settle);
                }
            }
        }

        return null;
    }
}
