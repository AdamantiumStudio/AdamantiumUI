using System;
using System.Linq;

namespace Adamantium.UI.Controls;

/// <summary>Finds a row by the letters typed at a list: the start of its text, or one letter again for the next such row.</summary>
internal sealed class TypedSearch
{
    private const long PauseMilliseconds = 1000;

    private string _typed = string.Empty;
    private long _typedAt;

    public bool IsGoing => _typed.Length > 0 && Environment.TickCount64 - _typedAt <= PauseMilliseconds;

    /// <summary>The row the text, after what was typed just before it, leads to from a row; -1 when none starts so.</summary>
    public int Find(string text, int from, int count, Func<int, string> textOf, Func<int, bool> canLandOn)
    {
        var goes = IsGoing;
        if (string.IsNullOrEmpty(text) || text.Any(char.IsControl) || (!goes && string.IsNullOrWhiteSpace(text)))
        {
            return -1;
        }

        _typed = goes ? _typed + text : text;
        _typedAt = Environment.TickCount64;

        var found = From(goes ? from : from + 1, _typed);
        var isOneLetter = _typed.All(letter => char.ToUpperInvariant(letter) == char.ToUpperInvariant(_typed[0]));
        return found < 0 && goes && isOneLetter ? From(from + 1, _typed[..1]) : found;

        int From(int start, string prefix)
        {
            for (var step = 0; step < count; step++)
            {
                var row = (Math.Max(0, start) + step) % count;
                if (textOf(row).StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase) && canLandOn(row))
                {
                    return row;
                }
            }

            return -1;
        }
    }
}
