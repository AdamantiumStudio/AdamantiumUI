using System.Collections.Generic;
using System.ComponentModel;
using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Diagnostics;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A step of a path may be an index: <c>Hours[0]</c>, <c>Crew[1].Mass</c>, <c>Limits[max]</c>. It is read and
/// written like a member, follows the collection's changes, and a cell, a tree's children or a column's type read the same
/// paths a binding does.</summary>
[TestFixture]
public class IndexedPathBindingTests
{
    private sealed class Part : INotifyPropertyChanged
    {
        private double _mass;

        public event PropertyChangedEventHandler PropertyChanged;

        public double Mass
        {
            get => _mass;
            set
            {
                _mass = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Mass)));
            }
        }
    }

    private sealed class Ship
    {
        public double[] Hours { get; } = [1, 2, 3];

        public TrackingCollection<double> Readings { get; } = [10, 20, 30];

        public List<double> Plain { get; } = [5, 6];

        public TrackingCollection<Part> Parts { get; } = [new Part { Mass = 100 }, new Part { Mass = 200 }];

        public Dictionary<string, double> Limits { get; } = new() { ["max"] = 90, ["min"] = 10 };

        public List<Vector2<double>> Points { get; } = [new(1, 2), new(3, 4)];

        public Dictionary<int, double> ByDeck { get; } = new() { [10] = 4, [-5] = 7 };

        public IReadOnlyDictionary<string, double> Fixed { get; } = new ReadOnlyLimits();

        public string Code { get; } = "abc";
    }

    // A dictionary that is only generic: no IDictionary to ask whether it holds a key.
    private sealed class ReadOnlyLimits : IReadOnlyDictionary<string, double>
    {
        private readonly Dictionary<string, double> _values = new() { ["top"] = 50 };

        public double this[string key] => _values[key];
        public IEnumerable<string> Keys => _values.Keys;
        public IEnumerable<double> Values => _values.Values;
        public int Count => _values.Count;
        public bool ContainsKey(string key) => _values.ContainsKey(key);
        public bool TryGetValue(string key, out double value) => _values.TryGetValue(key, out value);
        public IEnumerator<KeyValuePair<string, double>> GetEnumerator() => _values.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static Border Bound(Ship ship, string path, BindingMode mode = BindingMode.OneWay)
    {
        var target = new Border();
        target.SetBinding("Width", new Binding(path) { Source = ship, Mode = mode });
        BindingUpdateQueue.Flush();
        return target;
    }

    [TestCase("Hours[0]", new[] { "Hours", "[0]" })]
    [TestCase("Parts[1].Mass", new[] { "Parts", "[1]", "Mass" })]
    [TestCase("[2]", new[] { "[2]" })]
    [TestCase("Grid[3][4].Cell", new[] { "Grid", "[3]", "[4]", "Cell" })]
    [TestCase("Limits[max]", new[] { "Limits", "[max]" })]
    [TestCase("Plain.Name", new[] { "Plain", "Name" })]
    public void APath_SplitsIntoItsSteps(string path, string[] steps)
    {
        Assert.That(PathSegments.Split(path), Is.EqualTo(steps));
    }

    [TestCase("Hours[1]", 2)]
    [TestCase("Readings[2]", 30)]
    [TestCase("Plain[0]", 5)]
    [TestCase("Parts[1].Mass", 200)]
    [TestCase("Limits[max]", 90)]
    [TestCase("Points[1].X", 3)]
    [TestCase("ByDeck[10]", 4)]
    [TestCase("ByDeck[-5]", 7)]
    [TestCase("Fixed[top]", 50)]
    public void AnIndex_IsRead(string path, double expected)
    {
        Assert.That(Bound(new Ship(), path).Width, Is.EqualTo(expected));
    }

    [Test]
    public void AReplacedItem_IsFollowed()
    {
        var ship = new Ship();
        var target = Bound(ship, "Readings[1]");

        ship.Readings[1] = 25;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(25), "the collection said it changed and the binding did not look again");
    }

    [Test]
    public void AReplacedItemOnTheWay_MovesTheBindingToTheNewOne()
    {
        var ship = new Ship();
        var old = ship.Parts[0];
        var target = Bound(ship, "Parts[0].Mass");

        ship.Parts[0] = new Part { Mass = 150 };
        BindingUpdateQueue.Flush();
        old.Mass = 999;
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(150), "the binding stayed on the part that was replaced");
    }

    [Test]
    public void AnItemsChange_ThatMovesTheIndex_IsFollowed()
    {
        var ship = new Ship();
        var target = Bound(ship, "Readings[0]");

        ship.Readings.Insert(0, 5);
        BindingUpdateQueue.Flush();

        Assert.That(target.Width, Is.EqualTo(5));
    }

    [TestCase("Hours[2]")]
    [TestCase("Readings[0]")]
    [TestCase("Plain[1]")]
    [TestCase("Limits[min]")]
    [TestCase("Parts[0].Mass")]
    public void ATwoWayWrite_LandsInTheItem(string path)
    {
        var ship = new Ship();
        var target = Bound(ship, path, BindingMode.TwoWay);

        target.Width = 77;
        BindingUpdateQueue.Flush();

        Assert.That(TreeChildResolver.ForValuePath(path)(ship), Is.EqualTo(77.0), "the write went nowhere");
    }

    [Test]
    public void ATwoWayWrite_IntoAStructInAList_IsPutBack()
    {
        var ship = new Ship();
        var target = Bound(ship, "Points[0].Y", BindingMode.TwoWay);

        target.Width = 40;
        BindingUpdateQueue.Flush();

        Assert.That(ship.Points[0].Y, Is.EqualTo(40), "the write landed in a copy of the point");
    }

    // Past the end, or a key not there: nothing to show yet, as with a member not set - not a crash out of the binding.
    [TestCase("Hours[7]")]
    [TestCase("Readings[3]")]
    [TestCase("Plain[-1]")]
    [TestCase("Limits[mid]")]
    [TestCase("ByDeck[3]")]
    [TestCase("Fixed[bottom]")]
    public void AnIndexWithNothingThere_ReadsAsNothing(string path)
    {
        var target = Bound(new Ship(), path);

        Assert.That(target.Width, Is.NaN);
    }

    [TestCase("Code[1]", 'b')]
    [TestCase("Code[5]", null)]
    public void AStringIndex_ReadsACharacterOrNothing(string path, char? expected)
    {
        Assert.That(TreeChildResolver.ForValuePath(path)(new Ship()), Is.EqualTo(expected));
    }

    [TestCase("Hours[first]", "'[first]'")]
    [TestCase("Hours[1", "'[1'")]
    public void AnIndexTheTypeCannotTake_IsReported(string path, string broken)
    {
        var messages = new List<string>();
        BindingTrace.Sink = messages.Add;
        try
        {
            Bound(new Ship(), path);

            Assert.That(messages, Has.Some.Contains(broken), "nothing said where the path broke");
        }
        finally
        {
            BindingTrace.Sink = null;
        }
    }

    [Test]
    public void AColumnPath_WithAnIndex_KnowsItsType()
    {
        var setter = TreeChildResolver.SetterForPath("Hours[1]");
        var ship = new Ship();

        Assert.Multiple(() =>
        {
            Assert.That(setter(ship, "12"), Is.True, "a cell edit typed as text could not be written");
            Assert.That(ship.Hours[1], Is.EqualTo(12));
        });
    }
}
