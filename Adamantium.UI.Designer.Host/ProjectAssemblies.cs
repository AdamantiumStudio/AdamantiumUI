using System.Reflection;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Adamantium.UI.Designer.Host;

/// <summary>The assemblies of the previewed project, loaded into the host: its own and those it needs. A loaded one cannot
/// be replaced in the process, so only a fresh host previews another build.</summary>
public sealed class ProjectAssemblies : IDisposable
{
#if DEBUG
    private const string HostConfiguration = "Debug";
#else
    private const string HostConfiguration = "Release";
#endif

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Assembly> _loadedByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Path, DateTime Written)> _loadedFrom = new(StringComparer.OrdinalIgnoreCase);

    // The folder of the last previewed project's assembly, where its dependencies (e.g. Adamantium.MVVM) sit, and the
    // files its client says it loads.
    private string _outputFolder = string.Empty;
    private IReadOnlyList<string> _references = [];

    public ProjectAssemblies()
    {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveOfProject;
    }

    /// <summary>Whether <paramref name="project"/> can be previewed only by a fresh host: an assembly loaded has been
    /// rebuilt since, or its own is loaded from another place.</summary>
    public bool NeedFreshHost(PreviewProject project)
    {
        // A build the host finds itself may still be being written: a file of the last second does not count yet.
        var settled = project.IsKnown ? DateTime.MaxValue : DateTime.UtcNow - TimeSpan.FromSeconds(1);
        lock (_gate)
        {
            if (project.IsKnown && _loadedFrom.TryGetValue(Path.GetFileNameWithoutExtension(project.AssemblyPath), out var own)
                                && !string.Equals(own.Path, project.AssemblyPath, StringComparison.Ordinal))
            {
                return true;
            }

            foreach (var (path, written) in _loadedFrom.Values)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                var now = File.GetLastWriteTimeUtc(path);
                if (now > written && now < settled)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Loads the previewed file's own project assembly, so its types (<c>clr-namespace:</c> controls, behaviors)
    /// resolve. Null for a file of no project, an unbuilt project or an unloadable assembly.</summary>
    public Assembly LoadProject(PreviewProject project, string aumlSourcePath)
    {
        var path = project.IsKnown ? project.AssemblyPath : FindBuiltFor(aumlSourcePath);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        lock (_gate)
        {
            _outputFolder = Path.GetDirectoryName(path);
            _references = project.References;
        }

        return LoadOnce(path);
    }

    /// <summary>The folder relative asset paths of a file - a path or a file URI - start from: its project's, else its
    /// own. Null for a text of no file.</summary>
    public static string FindProjectFolder(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return null;
        }

        var path = Uri.TryCreate(sourcePath, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : sourcePath;
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!Directory.Exists(folder))
        {
            return null;
        }

        for (var above = new DirectoryInfo(folder); above != null; above = above.Parent)
        {
            if (above.GetFiles("*.csproj").Length > 0)
            {
                return above.FullName;
            }
        }

        return folder;
    }

    public void Dispose()
    {
        AppDomain.CurrentDomain.AssemblyResolve -= ResolveOfProject;
    }

    private static string FindBuiltFor(string aumlSourcePath)
    {
        var projectDir = FindProjectFolder(aumlSourcePath);
        if (projectDir == null) return null;
        var csproj = Directory.GetFiles(projectDir, "*.csproj").FirstOrDefault();
        return csproj == null ? null : FindProjectAssembly(csproj);   // null: a folder of no project
    }

    // Load from a byte copy, not Assembly.LoadFrom: LoadFrom keeps the .dll file locked, which would stop the user
    // rebuilding their project while this warm preview host has it open.
    private Assembly LoadOnce(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        lock (_gate)
        {
            if (_loadedByName.TryGetValue(name, out var loaded))
            {
                return loaded;
            }
        }

        var written = File.GetLastWriteTimeUtc(path);
        Assembly assembly;
        try
        {
            assembly = Assembly.Load(File.ReadAllBytes(path));
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException or FileLoadException)
        {
            // The preview goes on with the types it has; what it lacks, its diagnostics name.
            Console.Error.WriteLine($"[assemblies] {path} could not be loaded: {exception.Message}");
            return null;
        }

        lock (_gate)
        {
            if (_loadedByName.TryGetValue(name, out var first))
            {
                return first;
            }

            _loadedByName[name] = assembly;
            _loadedFrom[name] = (path, written);
        }

        return assembly;
    }

    // An assembly the host can't find on its own probing path: one the client named, else one in the project's output.
    // Left unresolved, reflection silently drops the view-model types that need it.
    private Assembly ResolveOfProject(object sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        string beside;
        string named;
        lock (_gate)
        {
            beside = _outputFolder.Length == 0 ? string.Empty : Path.Combine(_outputFolder, name + ".dll");
            named = _references.FirstOrDefault(reference =>
                string.Equals(Path.GetFileNameWithoutExtension(reference), name, StringComparison.OrdinalIgnoreCase));
        }

        var path = File.Exists(named) ? named : beside;
        return File.Exists(path) ? LoadOnce(path) : null;
    }

    // The one the last build named in obj (the package's targets write it), else found in the output folders: a build in
    // the host's own configuration first - a Release copy from days ago is not what is worked on -, then the newest.
    private static string FindProjectAssembly(string csprojPath)
    {
        var built = LastBuiltAssembly(csprojPath);
        if (built != null)
        {
            return built;
        }

        var dllName = Path.GetFileNameWithoutExtension(csprojPath) + ".dll";
        var ownFolder = Path.DirectorySeparatorChar + Path.Combine("artifacts", "bin", Path.GetFileNameWithoutExtension(csprojPath)) + Path.DirectorySeparatorChar;

        foreach (var binBase in CandidateOutputRoots(csprojPath))
        {
            if (!Directory.Exists(binBase)) continue;
            var dll = Directory.EnumerateFiles(binBase, dllName, SearchOption.AllDirectories)
                .OrderByDescending(IsHostConfiguration)
                .ThenByDescending(File.GetLastWriteTimeUtc)
                .ThenByDescending(found => found.Contains(ownFolder, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault();
            if (dll != null) return dll;
        }
        return null;
    }

    private static string LastBuiltAssembly(string csprojPath)
    {
        var manifest = Path.Combine(Path.GetDirectoryName(csprojPath), "obj", "adamantium.designer.json");
        if (!File.Exists(manifest))
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            var assembly = json.RootElement.GetProperty("assembly").GetString();
            return File.Exists(assembly) ? assembly : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"[assemblies] {manifest} could not be read: {exception.Message}");
            return null;
        }
    }

    private static bool IsHostConfiguration(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Contains(HostConfiguration, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> CandidateOutputRoots(string csprojPath)
    {
        var projectDir = Path.GetDirectoryName(csprojPath);

        // 1. An explicit <BaseOutputPath> in the csproj.
        var baseOutput = ReadBaseOutputPath(csprojPath);
        if (!string.IsNullOrEmpty(baseOutput))
            yield return Path.GetFullPath(Path.Combine(projectDir, baseOutput));

        // 2. The conventional per-project bin.
        yield return Path.Combine(projectDir, "bin");

        // 3. An artifacts/bin above the project, as in this repository: a folder per project in one place.
        for (var dir = new DirectoryInfo(projectDir); dir != null; dir = dir.Parent)
        {
            var artifactsBin = Path.Combine(dir.FullName, "artifacts", "bin");
            if (Directory.Exists(artifactsBin)) { yield return artifactsBin; break; }
        }
    }

    private static string ReadBaseOutputPath(string csprojPath)
    {
        try
        {
            return XDocument.Load(csprojPath).Descendants("BaseOutputPath").FirstOrDefault()?.Value.Trim();
        }
        catch (Exception exception) when (exception is IOException or XmlException)
        {
            Console.Error.WriteLine($"[assemblies] {csprojPath} could not be read: {exception.Message}");
            return null;
        }
    }
}
