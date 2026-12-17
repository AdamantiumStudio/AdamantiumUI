using Microsoft.CodeAnalysis;

namespace Adamantium.UI.LanguageServer;

/// <summary>A project compiled from source: the namespaces it and its dependencies declare, the folders to watch for
/// changes, and those of the dependencies compiled with it.</summary>
public sealed record SourceCompilation(Compilation Root, IReadOnlyList<XmlnsMapping> XmlnsMappings,
    IReadOnlyList<string> WatchedDirectories, IReadOnlyList<string> DependencyDirectories);
