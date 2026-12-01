using System;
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

    public double[,] Table { get; } = { { 1, 2 }, { 3, 4 } };

    public CellGrid Cells { get; } = new();

    public TwoWayKeyed Keyed { get; } = new();

    public ExplicitReadings Hidden { get; } = new();

    public Dictionary<DayOfWeek, double> ByDay { get; } = new() { [DayOfWeek.Friday] = 5 };

    public Dictionary<Guid, double> ById { get; } = new() { [Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff")] = 11 };

    public Dictionary<TimeSpan, double> ByTime { get; } = new() { [TimeSpan.FromMinutes(90)] = 15 };

    public Dictionary<string, double> Names { get; } = new() { ["Smith, John"] = 3 };

    public System.Collections.Specialized.OrderedDictionary Settings { get; } = new() { ["Theme"] = 8.0 };

    public KeyedShips Fleet { get; } = [new IndexedPart { Mass = 100 }, new IndexedPart { Mass = 200 }];

    // Starts at 1, as a sheet's cells do.
    public Array FromOne { get; } = OneBased();

    public TrackingCollection<TrackingCollection<double>> Rows { get; } = [[1, 2], [3, 4]];

    private static Array OneBased()
    {
        var cells = Array.CreateInstance(typeof(double), [2, 2], [1, 1]);
        cells.SetValue(21.0, 1, 1);
        cells.SetValue(22.0, 2, 2);
        return cells;
    }
}
