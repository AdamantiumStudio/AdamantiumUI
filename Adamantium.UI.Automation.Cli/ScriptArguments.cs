using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Adamantium.UI.Automation.Cli;

internal sealed class ScriptArguments
{
    private static readonly string[] Flags = ["allow-errors", "add", "before", "after", "barrel", "eraser", "middle", "os", "themes", "memory", "virtual", "visible"];

    private readonly List<string> _positional = [];
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _flags = new(StringComparer.OrdinalIgnoreCase);

    public ScriptArguments(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i].StartsWith("--") ? args[i][2..] : null;
            if (name != null && Flags.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                _flags.Add(name);
            }
            else if (name != null && i + 1 < args.Count)
            {
                _options[name] = args[++i];
            }
            else
            {
                _positional.Add(args[i]);
            }
        }
    }

    public string Command => _positional.Count > 0 ? _positional[0].ToLowerInvariant() : null;

    public string At(int index) => index + 1 < _positional.Count ? _positional[index + 1] : null;

    public IEnumerable<string> From(int index) => _positional.Skip(index + 1);

    public string Option(string name) => _options.GetValueOrDefault(name);

    public bool Flag(string name) => _flags.Contains(name);

    public int IntOption(string name) => int.TryParse(Option(name), out var value) ? value : 0;

    public TimeSpan? TimeOption(string name)
    {
        var text = Option(name);
        if (text == null)
        {
            return null;
        }

        if (text.EndsWith("ms"))
        {
            return Milliseconds(text[..^2], 1);
        }

        return text.EndsWith('s') ? Milliseconds(text[..^1], 1000) : Milliseconds(text, 1);
    }

    // 1.5s whatever the culture the tool runs in; NaN, a negative or a time longer than a wait takes is no time.
    private static TimeSpan? Milliseconds(string number, double scale)
    {
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        var ms = value * scale;
        return ms is >= 0 and <= int.MaxValue ? TimeSpan.FromMilliseconds(ms) : null;
    }
}
