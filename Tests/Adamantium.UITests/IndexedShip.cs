using System.Collections.Generic;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;

namespace Adamantium.UITests;

/// <summary>Every kind of thing a path can index: an array, lists that do and do not notify, dictionaries keyed by text and
/// by number, a dictionary that is only generic, a list of structs and a string.</summary>
internal sealed class IndexedShip
{
    public double[] Hours { get; } = [1, 2, 3];

    public TrackingCollection<double> Readings { get; } = [10, 20, 30];

    public List<double> Plain { get; } = [5, 6];

    public TrackingCollection<IndexedPart> Parts { get; } = [new IndexedPart { Mass = 100 }, new IndexedPart { Mass = 200 }];

    public Dictionary<string, double> Limits { get; } = new() { ["max"] = 90, ["min"] = 10 };

    public List<Vector2<double>> Points { get; } = [new(1, 2), new(3, 4)];

    public Dictionary<int, double> ByDeck { get; } = new() { [10] = 4, [-5] = 7 };

    public IReadOnlyDictionary<string, double> Fixed { get; } = new ReadOnlyLimits();

    public string Code { get; } = "abc";
}
