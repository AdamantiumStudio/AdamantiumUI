using System;
using System.Collections.Generic;
using System.Linq;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The user's languages on a Mac: those of Language &amp; Region, then those of the keyboard layouts they switch
/// between - the ABC layout types English where the system speaks only Russian.</summary>
internal static class MacOSUserLanguages
{
    /// <summary>The languages of <paramref name="preferred"/>, then each of <paramref name="layouts"/> none of them
    /// names: en is named by en-US, sr is not by sr-Latn-RS, a script of its own.</summary>
    public static IReadOnlyList<string> Of(IReadOnlyList<string> preferred, IReadOnlyList<string> layouts)
    {
        List<string> languages = [.. preferred];
        foreach (var layout in layouts)
        {
            if (!languages.Any(language => Names(language, layout)))
                languages.Add(layout);
        }

        return languages;
    }

    private static bool Names(string tag, string language)
    {
        if (string.Equals(tag, language, StringComparison.OrdinalIgnoreCase))
            return true;

        if (tag.Length <= language.Length || tag[language.Length] != '-' ||
            !tag.StartsWith(language, StringComparison.OrdinalIgnoreCase))
            return false;

        // What follows is a region or a variant, not a script: four letters are a script (ISO 15924).
        var next = tag.AsSpan(language.Length + 1);
        var end = next.IndexOf('-');
        var subtag = end < 0 ? next : next[..end];
        return !(subtag.Length == 4 && char.IsLetter(subtag[0]));
    }
}
