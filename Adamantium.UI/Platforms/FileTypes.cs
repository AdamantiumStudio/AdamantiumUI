using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms;

/// <summary>What a platform's file dialog asks of the kinds of file it offers.</summary>
internal static class FileTypes
{
    /// <summary>A name to save under with the extension of another kind in place of its own kind's.</summary>
    public static string Renamed(string name, FileType from, FileType to)
    {
        var extension = Path.GetExtension(name);
        return extension is { Length: > 1 } && ExtensionsOf(to) is [var first, ..] &&
            !ExtensionsOf(to).Contains(extension[1..], StringComparer.OrdinalIgnoreCase) &&
            ExtensionsOf(from).Contains(extension[1..], StringComparer.OrdinalIgnoreCase)
            ? Path.ChangeExtension(name, first)
            : name;
    }

    /// <summary>The kinds that say which files they are.</summary>
    public static IReadOnlyList<FileType> Offered(IReadOnlyList<FileType> types) =>
        (types ?? []).Where(type => type?.Extensions.Count > 0).ToArray();

    /// <summary>The extensions of a kind; none when it is of any file.</summary>
    public static IReadOnlyList<string> ExtensionsOf(FileType type) =>
        type.Extensions.Any(extension => extension is "*" or "*.*") ? [] : type.Extensions;

    /// <summary>What a kind is called: by its extensions when it is not named.</summary>
    public static string NameOf(FileType type) => string.IsNullOrEmpty(type.Name)
        ? string.Join(", ", type.Extensions.Select(extension => "*." + extension))
        : type.Name;
}
