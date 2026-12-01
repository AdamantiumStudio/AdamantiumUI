using System.Collections;
using System.Collections.Generic;

namespace Adamantium.UITests;

/// <summary>A list whose indexer is only its interface's: nothing public on the type itself to index.</summary>
internal sealed class ExplicitReadings : IReadOnlyList<double>
{
    private readonly double[] _values = [7, 8, 9];

    double IReadOnlyList<double>.this[int index] => _values[index];

    int IReadOnlyCollection<double>.Count => _values.Length;

    IEnumerator<double> IEnumerable<double>.GetEnumerator() => ((IEnumerable<double>)_values).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _values.GetEnumerator();
}
