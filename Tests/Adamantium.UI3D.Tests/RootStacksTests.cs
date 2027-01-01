using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Roots that stack gather where they overlap on the screen, under the one of the highest rank; and a nearer
/// root seen through walls covers a farther one.</summary>
[TestFixture]
public class RootStacksTests
{
    private RootStacks _stacks;
    private List<UIRoot3D> _hidden;

    [SetUp]
    public void Start()
    {
        _stacks = new RootStacks();
        _hidden = [];
    }

    [Test]
    public void OverlappingRoots_AreOneStack_UnderTheHighestRank()
    {
        var moon = new RankedRoot(1, 50);
        var planet = new RankedRoot(10, 100);
        var far = new RankedRoot(5, 10);

        var shown = Gather(true, At(moon, 0), At(planet, 60), At(far, 400));

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EquivalentTo(new[] { planet, far }));
            Assert.That(planet.StackedRoots, Is.EqualTo(new[] { moon }));
            Assert.That(far.StackedRoots, Is.Empty);
            Assert.That(_hidden, Is.EqualTo(new[] { moon }));
        });
    }

    [Test]
    public void OfEqualRanks_TheNearestLeads_AndGoesOnLeading_WhenAnotherComesNearer()
    {
        var one = new RankedRoot(0, 50);
        var other = new RankedRoot(0, 100);
        Gather(true, At(one, 0), At(other, 20));
        one.CameraDistance = 200;

        var shown = Gather(true, At(one, 0), At(other, 20));

        Assert.That(shown, Is.EqualTo(new[] { one }));
    }

    // A hair apart, they would part and gather again every frame.
    [Test]
    public void StackedRoots_PartOnlyOnceWellApart()
    {
        var one = new RankedRoot(1, 50);
        var other = new RankedRoot(0, 50);
        var apartBefore = Gather(true, At(one, 0), At(other, 101)).Length;
        Gather(true, At(one, 0), At(other, 99));
        var justApart = Gather(true, At(one, 0), At(other, 101)).Length;
        var wellApart = Gather(true, At(one, 0), At(other, 101 + RootStacks.PartingGap)).Length;

        Assert.Multiple(() =>
        {
            Assert.That(apartBefore, Is.EqualTo(2), "never stacked");
            Assert.That(justApart, Is.EqualTo(1), "stacked still");
            Assert.That(wellApart, Is.EqualTo(2), "parted");
            Assert.That(one.StackedRoots, Is.Empty);
        });
    }

    [Test]
    public void SwitchedOff_OrNotAskedTo_RootsDoNotStack()
    {
        var one = new RankedRoot(1, 50);
        var other = new RankedRoot(0, 50);
        var plain = new RankedRoot(0, 50) { CanStack = false };
        var on = Gather(true, At(one, 0), At(other, 0), At(plain, 0));

        var off = Gather(false, At(one, 0), At(other, 0), At(plain, 0));

        Assert.Multiple(() =>
        {
            Assert.That(on, Is.EqualTo(new[] { one, plain }));
            Assert.That(off, Is.EqualTo(new[] { one, other, plain }));
            Assert.That(one.StackedRoots, Is.Empty);
        });
    }

    // One of another kind hidden under it would be missing from what it opens.
    [Test]
    public void RootsOfAnotherType_DoNotStack()
    {
        var label = new RankedRoot(1, 50);
        var other = new UIRoot3D { CanStack = true };

        Assert.That(Gather(true, At(label, 0), At(other, 0)), Is.EqualTo(new[] { label, other }));
    }

    // In another view it may stand alone: the count of this one's stack must not go with it.
    [Test]
    public void ARootForgotten_HasNothingStackedUnderIt()
    {
        var one = new RankedRoot(1, 50);
        Gather(true, At(one, 0), At(new RankedRoot(0, 50), 0));

        _stacks.Forget(one);

        Assert.That(one.StackedRoots, Is.Empty);
    }

    // What changed is laid out in the next frame: a universe drawing on demand is asked for it, and only then.
    [Test]
    public void Gathering_SaysWhetherAnyStackChanged()
    {
        var one = At(new RankedRoot(1, 50), 0);
        var other = At(new RankedRoot(0, 50), 0);

        var gathered = _stacks.Gather([one, other], _hidden, true);
        var still = _stacks.Gather([one, other], _hidden, true);
        var parted = _stacks.Gather([one, other], _hidden, false);

        Assert.That(new[] { gathered, still, parted }, Is.EqualTo(new[] { true, false, true }));
    }

    [Test]
    public void ANearerRootSeenThroughWalls_IsDrawnOverAFartherOne()
    {
        var near = new ShownRoot(new RankedRoot(0, 50), true, 1, default, 0);
        var far = new ShownRoot(new RankedRoot(0, 100), true, 1, default, 1);

        Assert.Multiple(() =>
        {
            Assert.That(ShownRoot.Compare(far, near, true), Is.Negative, "the farther first");
            Assert.That(ShownRoot.Compare(far, near, false), Is.Positive, "switched off, as they came");
        });
    }

    private UIRoot3D[] Gather(bool stacks, params ShownRoot[] roots)
    {
        _hidden.Clear();
        var shown = roots.Select((root, index) => root with { Index = index }).ToList();
        _stacks.Gather(shown, _hidden, stacks);
        return [.. shown.Select(root => root.Root)];
    }

    private static ShownRoot At(UIRoot3D root, double x) => new(root, true, 1, new Rect(x, 0, 100, 30), 0);
}
