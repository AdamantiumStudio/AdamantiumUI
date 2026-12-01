using System.Collections;
using System.Collections.Generic;

namespace Adamantium.UITests;

/// <summary>A dictionary that is only generic: no non-generic <see cref="IDictionary"/> to ask whether it holds a key.</summary>
internal sealed class ReadOnlyLimits : IReadOnlyDictionary<string, double>
{
    private readonly Dictionary<string, double> _values = new() { ["top"] = 50 };

    public double this[string key] => _values[key];

    public IEnumerable<string> Keys => _values.Keys;

    public IEnumerable<double> Values => _values.Values;

    public int Count => _values.Count;

    public bool ContainsKey(string key) => _values.ContainsKey(key);

    public bool TryGetValue(string key, out double value) => _values.TryGetValue(key, out value);

    public IEnumerator<KeyValuePair<string, double>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
