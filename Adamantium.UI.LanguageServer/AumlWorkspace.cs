using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace Adamantium.UI.LanguageServer;

/// <summary>Caches an <see cref="AumlTypeModel"/> per project from its build output, dropped when the output changes.
/// Unbuilt projects are not cached, so completion appears after the first build.</summary>
public sealed class AumlWorkspace : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AumlTypeModel> _byProject = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Timer> _debounce = new(StringComparer.OrdinalIgnoreCase);
    private readonly SyntaxTreeCache _syntaxCache = new();
    private readonly MetadataReferenceCache _metadataCache = MetadataReferenceCache.Shared;
    private IReadOnlyList<string> _references = [];

    // A build writes/copies many dlls in a burst; collapse the burst into one refresh once it goes quiet.
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(800);

    /// <summary>Raised (off the message-loop thread) after a project's build output changed and its cached type
    /// model was dropped, so the server can re-validate open documents and stale diagnostics clear without an edit.</summary>
    public event Action ModelsChanged;

    /// <summary>Type model for the project that contains <paramref name="filePath"/>, or null.</summary>
    public AumlTypeModel GetModelForFile(string filePath)
    {
        var project = FindProjectFile(filePath);
        if (project is null)
        {
            Console.Error.WriteLine($"[auml] no .csproj found above {filePath}");
            return null;
        }

        lock (_gate)
        {
            if (_byProject.TryGetValue(project, out var cached))
                return cached;

            if (_references.Count > 0)
            {
                return TakeModel(project, SourceProjectGraph.BuildAgainst(_references, project, _syntaxCache, _metadataCache));
            }

            var binDir = FindProjectBinDir(project);
            if (binDir is null)
            {
                // Deliberately NOT cached: the next request retries, so completion enables itself once the
                // project is built — no language-server restart needed.
                Console.Error.WriteLine($"[auml] no build output for {Path.GetFileName(project)} — build it once; completion enables itself after the build (no restart needed)");
                WatchFirstBuild(project);
                return null;
            }

            // In-repo dependency projects are compiled from source (CompilationReference), so edits to control
            // types/properties anywhere in the engine show up on save without a build; the rest stay as dlls.
            var model = TakeModel(project, SourceProjectGraph.Build(project, binDir, _syntaxCache, _metadataCache));
            WatchBin(project, binDir);
            return model;
        }
    }

    /// <summary>Takes the assemblies the host compiles the files' project against, the runtime's among them: types are
    /// read from them and the project's source, not from a build output. Said before the first file is asked about.</summary>
    public void UseReferences(IReadOnlyList<string> references)
    {
        lock (_gate)
        {
            _references = references;
        }
    }

    private AumlTypeModel TakeModel(string project, SourceCompilation compiled)
    {
        var model = AumlTypeModel.FromCompilation(compiled.Root, compiled.XmlnsMappings);
        foreach (var dependencyDir in compiled.DependencyDirectories)
        {
            model.TrackMarkupIn(dependencyDir);
        }

        model.RegisterResourceKeys(compiled.DependencyDirectories.SelectMany(MarkupFiles));

        // Pre-register the project's own AUML views so an embedded <ControlsView/> is recognized and its inherited
        // properties complete - the source generator does the same when it builds. Parsed from the .auml files
        // directly (obj/bin copies excluded), so it needs no build.
        var projectDir = Path.GetDirectoryName(project);
        var aumlFiles = MarkupFiles(projectDir).ToList();
        model.TrackMarkupIn(projectDir);
        model.RegisterViews(aumlFiles, compiled.Root.AssemblyName, projectDir);
        model.RegisterResourceKeys(aumlFiles);
        _byProject[project] = model;
        foreach (var directory in compiled.WatchedDirectories)
        {
            WatchSources(project, directory);
        }

        return model;
    }

    private static IEnumerable<string> MarkupFiles(string projectDir) =>
        Directory.EnumerateFiles(projectDir, "*.auml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    /// <summary>
    /// Builds an assembly-only type model from every managed dll in <paramref name="binDir"/> plus the runtime
    /// (used by the console --demo). The per-project path uses <see cref="SourceProjectGraph"/> for live source.
    /// </summary>
    public static AumlTypeModel BuildFromBin(string binDir)
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dll in Directory.GetFiles(binDir, "*.dll"))
            byName[Path.GetFileName(dll)] = dll;
        foreach (var dll in Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"))
            byName.TryAdd(Path.GetFileName(dll), dll);
        return AumlTypeModel.Build(byName.Values);
    }

    // Watch the resolved output dir: when a rebuild copies new dlls there, drop the cached model so the next
    // request rebuilds it from the fresh assemblies. One watcher per project, alive for the session.
    private void WatchBin(string project, string binDir)
    {
        if (_watchers.ContainsKey(project)) return;
        try
        {
            var watcher = new FileSystemWatcher(binDir, "*.dll")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                IncludeSubdirectories = false,
            };
            FileSystemEventHandler onChange = (_, _) => ScheduleInvalidate(project);
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Deleted += onChange;
            watcher.Renamed += (_, _) => ScheduleInvalidate(project);
            watcher.EnableRaisingEvents = true;
            _watchers[project] = watcher;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[auml] could not watch {binDir} ({ex.Message}); completion won't auto-refresh for {Path.GetFileName(project)}");
        }
    }

    // Watch the project's C# source and language files so a save (no build needed) refreshes the type model — edits to
    // properties/types/classes and string tables show up in completion. One watcher per project, alive for the session.
    private void WatchSources(string project, string projectDir)
    {
        var key = project + "|src|" + projectDir;
        if (_watchers.ContainsKey(key)) return;
        try
        {
            var watcher = new FileSystemWatcher(projectDir)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                IncludeSubdirectories = true,
            };
            watcher.Filters.Add("*.cs");
            watcher.Filters.Add("*" + Adamantium.Localization.LanguageFileParser.Extension);
            watcher.Filters.Add("*.auml");
            FileSystemEventHandler onChange = (_, e) =>
            {
                if (IsInObjOrBin(e.FullPath, projectDir))
                {
                    return;
                }

                if (IsMarkup(e.FullPath))
                {
                    MarkupChangedOnDisk(e.FullPath);
                }
                else
                {
                    ScheduleInvalidate(project);
                }
            };
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Deleted += onChange;
            watcher.Renamed += (_, e) =>
            {
                if (IsInObjOrBin(e.FullPath, projectDir))
                {
                    return;
                }

                if (IsMarkup(e.FullPath))
                {
                    MarkupChangedOnDisk(e.OldFullPath);
                    MarkupChangedOnDisk(e.FullPath);
                }
                else
                {
                    ScheduleInvalidate(project);
                }
            };
            watcher.EnableRaisingEvents = true;
            _watchers[key] = watcher;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[auml] could not watch {projectDir} (*.cs) ({ex.Message}); source edits won't auto-refresh completion for {Path.GetFileName(project)}");
        }
    }

    /// <summary>Takes the text of a markup file as the editor holds it, so every model that reads the file knows its keys
    /// as typed - before it is saved, and long before a build.</summary>
    public void UpdateMarkup(string file, string text)
    {
        foreach (var model in ModelsReading(file))
        {
            model.UpdateMarkup(file, text);
        }
    }

    private void MarkupChangedOnDisk(string file)
    {
        var models = ModelsReading(file);
        if (models.Count == 0)
        {
            return;
        }

        if (!File.Exists(file))
        {
            foreach (var model in models)
            {
                model.RemoveMarkup(file);
            }

            return;
        }

        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (IOException)
        {
            return;
        }

        foreach (var model in models)
        {
            model.UpdateMarkup(file, text);
        }
    }

    private List<AumlTypeModel> ModelsReading(string file)
    {
        lock (_gate)
        {
            return _byProject.Values.Where(m => m.TracksMarkup(file)).ToList();
        }
    }

    private static bool IsMarkup(string file) => file.EndsWith(".auml", StringComparison.OrdinalIgnoreCase);

    private static bool IsInObjOrBin(string file, string projectDir)
    {
        var relative = file.Substring(projectDir.Length).TrimStart('/', '\\').Replace('\\', '/');
        return relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Why <paramref name="filePath"/> has no type model - what the editor tells its author instead of offering
    /// nothing in silence; null when it has one.</summary>
    public string WhyNoModel(string filePath)
    {
        var project = FindProjectFile(filePath);
        if (project is null)
        {
            return ServerMessages.NoProject();
        }

        lock (_gate)
        {
            if (_references.Count > 0)
            {
                return null;
            }
        }

        return FindProjectBinDir(project) is null
            ? ServerMessages.NotBuilt(Path.GetFileNameWithoutExtension(project))
            : null;
    }

    private void WatchFirstBuild(string project)
    {
        var key = project + "|first-build";
        if (_watchers.ContainsKey(key))
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(project);
            var watcher = new FileSystemWatcher(directory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                IncludeSubdirectories = true,
            };
            watcher.Created += (_, e) =>
            {
                var inOutput = Path.GetRelativePath(directory, e.FullPath).StartsWith("bin", StringComparison.OrdinalIgnoreCase);
                if (inOutput && (Directory.Exists(e.FullPath) || e.FullPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                {
                    ScheduleInvalidate(project);
                }
            };
            watcher.EnableRaisingEvents = true;
            _watchers[key] = watcher;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[auml] could not watch {Path.GetFileName(project)} for its first build ({ex.Message})");
        }
    }

    private void ScheduleInvalidate(string project)
    {
        lock (_gate)
        {
            if (_debounce.TryGetValue(project, out var timer))
                timer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
            else
                _debounce[project] = new Timer(_ => Invalidate(project), null, DebounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Invalidate(string project)
    {
        lock (_gate)
        {
            _byProject.Remove(project);
            if (_debounce.Remove(project, out var timer)) timer.Dispose();
        }
        Console.Error.WriteLine($"[auml] build output changed — type model refreshed for {Path.GetFileName(project)}");
        ModelsChanged?.Invoke();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var watcher in _watchers.Values) watcher.Dispose();
            _watchers.Clear();
            foreach (var timer in _debounce.Values) timer.Dispose();
            _debounce.Clear();
        }
    }

    private static string FindProjectFile(string filePath)
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(filePath)));
        for (; dir is not null; dir = dir.Parent)
        {
            var csproj = dir.GetFiles("*.csproj").FirstOrDefault();
            if (csproj is not null) return csproj.FullName;
        }
        return null;
    }

    private static string FindProjectBinDir(string csprojPath)
    {
        var projectDir = Path.GetDirectoryName(csprojPath);
        var ownDll = Path.GetFileNameWithoutExtension(csprojPath) + ".dll";

        // Candidate output roots: <projectDir>\bin, a <BaseOutputPath> redirect, and an artifacts\bin found by walking up.
        List<string> roots = [Path.Combine(projectDir, "bin")];
        var baseOutput = ReadBaseOutputPath(csprojPath);
        if (baseOutput is not null)
            roots.Add(Path.GetFullPath(Path.Combine(projectDir, baseOutput)));
        var artifactsBin = FindAncestorArtifactsBin(projectDir);
        if (artifactsBin is not null)
            roots.Add(artifactsBin);

        var existing = roots.Where(Directory.Exists).ToList();
        if (existing.Count == 0) return null;

        // Prefer the leaf holding the freshest build of the project's own assembly, so a stale leftover (an
        // old scheme, or an old target-framework leaf with a fuller dll closure) can't shadow the current
        // build and serve months-old types that then show up as unknown/red.
        var ownFolder = Path.DirectorySeparatorChar + Path.Combine("artifacts", "bin", Path.GetFileNameWithoutExtension(csprojPath)) + Path.DirectorySeparatorChar;
        var byOwnDll = existing
            .SelectMany(root => Directory.EnumerateFiles(root, ownDll, SearchOption.AllDirectories))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ThenByDescending(dll => dll.Contains(ownFolder, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();
        if (byOwnDll is not null) return Path.GetDirectoryName(byOwnDll);

        // Fallback (e.g. a custom AssemblyName != project name): the dir with the most dlls, newest first.
        return existing
            .SelectMany(root => Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Prepend(root))
            .Where(d => Directory.EnumerateFiles(d, "*.dll").Any())
            .OrderByDescending(d => Directory.GetFiles(d, "*.dll").Length)
            .ThenByDescending(Directory.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    // Walk up from the project looking for a solution-wide artifacts\bin, which holds a folder per project.
    private static string FindAncestorArtifactsBin(string startDir)
    {
        for (var dir = new DirectoryInfo(startDir); dir is not null; dir = dir.Parent)
        {
            var artifactsBin = Path.Combine(dir.FullName, "artifacts", "bin");
            if (Directory.Exists(artifactsBin)) return artifactsBin;
        }

        return null;
    }

    private static string ReadBaseOutputPath(string csprojPath)
    {
        try
        {
            return XDocument.Load(csprojPath).Descendants("BaseOutputPath").FirstOrDefault()?.Value?.Trim();
        }
        catch
        {
            return null;
        }
    }
}
