using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Adamantium.UI.LanguageServer;

/// <summary>A Roslyn compilation with in-repo dependencies compiled from source as <see cref="CompilationReference"/>s
/// (identities preserved) and the rest from <c>binDir</c>; reparses only changed files.</summary>
public static class SourceProjectGraph
{
    // allowUnsafe so the engine's unsafe members (Vulkan interop) compile; without it their declarations fail
    // and the types that contain them resolve incompletely.
    private static readonly CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);

    // The engine projects build with <ImplicitUsings>enable</ImplicitUsings>; the SDK normally emits these as a
    // generated obj/**/GlobalUsings.g.cs (excluded here with the rest of obj). Synthesizing them instead keeps
    // the source compile working with System types unqualified — without them even "Attribute" / "Double" don't
    // resolve, attributes don't bind, and nothing materializes. This is the default Microsoft.NET.Sdk set.
    private static readonly SyntaxTree ImplicitUsingsTree = CSharpSyntaxTree.ParseText(
        """
        global using global::System;
        global using global::System.Collections.Generic;
        global using global::System.IO;
        global using global::System.Linq;
        global using global::System.Net.Http;
        global using global::System.Threading;
        global using global::System.Threading.Tasks;
        """);

    /// <summary>Builds the root project's compilation: projects in the repository of <paramref name="binDir"/> - the
    /// folder holding its <c>artifacts</c> - are compiled from source, the rest are taken as dlls.</summary>
    public static SourceCompilation Build(
        string rootCsproj, string binDir, SyntaxTreeCache syntaxCache, MetadataReferenceCache metadataCache)
    {
        var repoRoot = FindRepoRoot(binDir) ?? Path.GetDirectoryName(Path.GetFullPath(rootCsproj));

        var nodes = new Dictionary<string, ProjectNode>(StringComparer.OrdinalIgnoreCase);
        var root = ResolveNode(Path.GetFullPath(rootCsproj), path => IsUnder(path, repoRoot), nodes);

        // Framework references: the running runtime's trusted platform assemblies — the canonical managed-only
        // reference set. Enumerating every *.dll in the runtime directory instead drags in native images
        // (msquic, hostpolicy, *.Native.dll, …) that carry no managed metadata (CS0009) and a facade soup that
        // leaves even System.Object/Attribute unbound — so attribute constructor arguments never materialize.
        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        // After them the project's third-party / cross-repo dependencies this process didn't itself load (e.g. the
        // Vulkan bindings, NuGet packages), taken from the real build output dir.
        return Compile(root, nodes.Values, tpa.Concat(Directory.GetFiles(binDir, "*.dll")), syntaxCache, metadataCache)
            with { WatchedDirectories = [repoRoot] };
    }

    /// <summary>Builds the root project's compilation against <paramref name="references"/>, the runtime's among them:
    /// a project it references is compiled from source unless its assembly is given.</summary>
    public static SourceCompilation BuildAgainst(
        IReadOnlyList<string> references, string rootCsproj, SyntaxTreeCache syntaxCache, MetadataReferenceCache metadataCache)
    {
        var given = references.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nodes = new Dictionary<string, ProjectNode>(StringComparer.OrdinalIgnoreCase);
        var root = ResolveNode(Path.GetFullPath(rootCsproj),
            path => !given.Contains(Path.GetFileNameWithoutExtension(path)), nodes);
        return Compile(root, nodes.Values, references, syntaxCache, metadataCache);
    }

    private static SourceCompilation Compile(ProjectNode root, IReadOnlyCollection<ProjectNode> nodes,
        IEnumerable<string> assemblies, SyntaxTreeCache syntaxCache, MetadataReferenceCache metadataCache)
    {
        // External references: every assembly that isn't one of the projects provided live from source, the first of
        // each name. Shared by every sub-compilation.
        var fromSource = new HashSet<string>(nodes.Select(n => n.AssemblyName + ".dll"), StringComparer.OrdinalIgnoreCase);
        var externalRefs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dll in assemblies)
        {
            var name = Path.GetFileName(dll);
            if (fromSource.Contains(name) || !seen.Add(name)) continue;
            if (metadataCache.Get(dll) is { } reference) externalRefs.Add(reference);
        }

        // Build each project's compilation deps-first, referencing the CompilationReferences of its transitive
        // in-repo dependencies so cross-project inheritance resolves live too.
        var compilations = new Dictionary<string, Compilation>(StringComparer.OrdinalIgnoreCase);
        var xmlnsMappings = new List<XmlnsMapping>();
        foreach (var node in TopologicalOrder(root))
        {
            var trees = EnumerateSources(node.Directory)
                .Select(syntaxCache.Get)
                .Where(tree => tree is not null)
                .ToList();
            trees.Add(ImplicitUsingsTree);

            var references = new List<MetadataReference>(externalRefs);
            foreach (var dependency in TransitiveDependencies(node))
                references.Add(compilations[dependency.CsprojPath].ToMetadataReference());

            Compilation compilation = CSharpCompilation.Create(node.AssemblyName, trees, references, Options);
            var project = LanguageProject.Load(node.CsprojPath);
            var languageFiles = LanguageTableRun.Texts(project, _ => null);
            if (languageFiles.Count > 0)
            {
                // The string tables are generated from the language files: the build's generator makes them here too.
                compilation = LanguageTableRun.Run(compilation, project, languageFiles, out _);
            }

            compilations[node.CsprojPath] = compilation;
            CollectXmlnsMappings(compilation, xmlnsMappings);
        }

        var dependencyDirs = nodes.Where(node => node != root).Select(node => node.Directory).ToList();
        return new SourceCompilation(compilations[root.CsprojPath], xmlnsMappings,
            [root.Directory, .. dependencyDirs], dependencyDirs);
    }

    // [XmlnsDefinition] attributes are read from each project's own compilation, where the constructor
    // arguments are materialized — surfaced through a CompilationReference into the root they are not — then
    // injected into the resolver (see RoslynTypeResolver.AddXmlnsMapping).
    private static void CollectXmlnsMappings(Compilation compilation, List<XmlnsMapping> into)
    {
        const string xmlnsAttrFqn = "Adamantium.UI.Core.Markup.XmlnsDefinitionAttribute";
        foreach (var attr in compilation.Assembly.GetAttributes())
        {
            if (attr.AttributeClass?.ToDisplayString() != xmlnsAttrFqn) continue;
            if (attr.ConstructorArguments.Length < 2) continue;
            var xmlNamespace = attr.ConstructorArguments[0].Value?.ToString();
            var clrSpec = attr.ConstructorArguments[1].Value?.ToString();
            if (xmlNamespace != null && clrSpec != null) into.Add(new XmlnsMapping(xmlNamespace, clrSpec));
        }
    }

    private static ProjectNode ResolveNode(string csprojPath, Func<string, bool> isFromSource, Dictionary<string, ProjectNode> nodes)
    {
        if (nodes.TryGetValue(csprojPath, out var existing)) return existing;

        var directory = Path.GetDirectoryName(csprojPath);
        XDocument doc;
        try { doc = XDocument.Load(csprojPath); }
        catch { doc = null; }

        var assemblyName = doc?.Descendants().FirstOrDefault(e => e.Name.LocalName == "AssemblyName")?.Value?.Trim();
        if (string.IsNullOrEmpty(assemblyName)) assemblyName = Path.GetFileNameWithoutExtension(csprojPath);

        var node = new ProjectNode(csprojPath, assemblyName, directory);
        nodes[csprojPath] = node;   // add before recursing so a diamond doesn't re-resolve

        var references = doc?.Descendants().Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => !string.IsNullOrEmpty(v)) ?? [];

        foreach (var include in references)
        {
            var depPath = Path.GetFullPath(Path.Combine(directory, include.Replace('\\', '/')));
            // The rest - cross-repo references, e.g. the Vulkan bindings - keep using their dll.
            if (File.Exists(depPath) && isFromSource(depPath))
                node.Dependencies.Add(ResolveNode(depPath, isFromSource, nodes));
        }

        return node;
    }

    private static IEnumerable<ProjectNode> TopologicalOrder(ProjectNode root)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<ProjectNode>();

        void Visit(ProjectNode node)
        {
            if (!visited.Add(node.CsprojPath)) return;
            foreach (var dependency in node.Dependencies) Visit(dependency);
            order.Add(node);   // post-order: dependencies precede the node that needs them
        }

        Visit(root);
        return order;
    }

    private static IEnumerable<ProjectNode> TransitiveDependencies(ProjectNode node)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ProjectNode>();

        void Collect(ProjectNode current)
        {
            foreach (var dependency in current.Dependencies)
                if (seen.Add(dependency.CsprojPath))
                {
                    result.Add(dependency);
                    Collect(dependency);
                }
        }

        Collect(node);
        return result;
    }

    private static IEnumerable<string> EnumerateSources(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var relative = file.Substring(directory.Length).TrimStart('/', '\\').Replace('\\', '/');
            if (!relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase) &&
                !relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase))
                yield return file;
        }
    }

    // The repo/solution directory is the parent of the "artifacts" output folder that binDir lives under.
    private static string FindRepoRoot(string binDir)
    {
        for (var dir = new DirectoryInfo(binDir); dir is not null; dir = dir.Parent)
            if (dir.Name.Equals("artifacts", StringComparison.OrdinalIgnoreCase))
                return dir.Parent?.FullName;
        return null;
    }

    private static bool IsUnder(string path, string root) =>
        path.StartsWith(root.TrimEnd('/', '\\') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
