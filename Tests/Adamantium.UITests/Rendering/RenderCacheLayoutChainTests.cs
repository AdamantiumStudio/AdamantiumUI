using System;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// Whatever a page goes through - hidden, collapsed, taken out, moved, parked, thrown away and taken back - every element
// drawn has the frozen layout of each element above it, as the frame verifier asks: a holder that draws nothing (a
// web view's Canvas over its surface) included.
[TestFixture]
public class RenderCacheLayoutChainTests
{
    private TestRoot _root;
    private RenderCache _cache;
    private TestControl _host;
    private TestControl _holder;
    private TestControl _surface;

    private static readonly Rect Box = new(0, 0, 10, 10);

    [SetUp]
    public void SetUp()
    {
        _root = new TestRoot();
        _cache = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        _cache.DrawsTreeOf(_root);
        _host = new TestControl();
        _holder = new TestControl();
        _surface = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, Box) };
        _holder.Add(_surface);
        _host.Add(_holder);
        _root.Add(_host);
        RenderFrame();
        AssertEveryDrawnChainHasItsLayout("at first");
    }

    private void RenderFrame()
    {
        _cache.BuildFromVisualTree(_root);
        TreeLoop.MarksOf(_root).Clear();
    }

    private void AssertEveryDrawnChainHasItsLayout(string because)
    {
        foreach (var group in _cache.DescribeGroups())
        {
            for (var link = group.Component; link != null; link = link.RenderParent)
            {
                Assert.That(_cache.AppliedSnapshot.TryGetValue(link, out var frozen), Is.True,
                    $"{because}: {link.GetType().Name} is above the drawn {group.Component.GetType().Name} but has no layout");
                Assert.That(frozen.RenderSize, Is.EqualTo(link.RenderSize),
                    $"{because}: {link.GetType().Name} above the drawn {group.Component.GetType().Name} has a stale layout");
            }
        }
    }

    [TearDown]
    public void TearDown() => TreeLoop.MarksOf(_root).Clear();

    private void Step(string because, Action change)
    {
        change();
        RenderFrame();
        AssertEveryDrawnChainHasItsLayout(because);
    }

    [Test]
    public void Hidden_AndShown()
    {
        Step("hidden", () => _host.Visibility = Visibility.Hidden);
        Step("shown again", () => _host.Visibility = Visibility.Visible);
    }

    [Test]
    public void Collapsed_AndShown()
    {
        Step("collapsed", () => _host.Visibility = Visibility.Collapsed);
        Step("shown again", () => _host.Visibility = Visibility.Visible);
    }

    [Test]
    public void TakenOut_AndPutBack_AFrameLater()
    {
        Step("taken out", () => _root.Remove(_host));
        Step("put back", () => _root.Add(_host));
    }

    [Test]
    public void TakenOut_AndPutBack_InOneFrame()
    {
        Step("taken out and put back", () =>
        {
            _root.Remove(_host);
            _root.Add(_host);
        });
    }

    [Test]
    public void MovedToAnotherHolder()
    {
        var other = new TestControl();
        Step("another holder shown", () => _root.Add(other));
        Step("moved", () =>
        {
            _host.Remove(_holder);
            other.Add(_holder);
        });
        Step("moved back", () =>
        {
            other.Remove(_holder);
            _host.Add(_holder);
        });
    }

    [Test]
    public void Parked_AndTakenBack()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host);
        });
    }

    [Test]
    public void Parked_RedrawnWhileAway_AndTakenBack()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("redrawn while away", () => _surface.InvalidateRender(false));
        Step("redrawn again while away", () => _surface.InvalidateRender(false));
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
        Step("redrawn after", () => _surface.InvalidateRender(false));
    }

    [Test]
    public void Parked_RedrawnWhileAway_AndTakenBackInTheSameFrame()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("redrawn and taken back", () =>
        {
            _surface.InvalidateRender(false);
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    // A web view's page keeps painting while its tab is parked: the redraw that lands in the frame of the park re-freezes
    // the holder's layout the park has just let go of.
    [Test]
    public void Parked_AndRedrawnInTheSameFrame_AndTakenBack()
    {
        Step("parked and redrawn", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
            _surface.InvalidateRender(false);
        });
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    // A web view's tab switched away: the surface's move re-freezes the chain in the very packet that undraws it, and the
    // applier dropped those layouts after taking them from the delta - the recorder never sent them again.
    [Test]
    public void Parked_AndMovedInTheSameFrame_AndTakenBack()
    {
        Step("parked and moved", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
            RenderDirty.MarkTransform(_surface);
        });
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    // A tab header's busy indicator: collapsed in the frame its spin moves it, then shown again.
    [Test]
    public void Collapsed_AndMovedInTheSameFrame_AndShown()
    {
        Step("collapsed and moved", () =>
        {
            _surface.Visibility = Visibility.Collapsed;
            RenderDirty.MarkTransform(_surface);
        });
        Step("shown again", () => _surface.Visibility = Visibility.Visible);
    }

    // ...and the holder resized while away comes back with its new layout, not the one that frame froze.
    [Test]
    public void Parked_AndMovedInTheSameFrame_ResizedWhileAway_AndTakenBack()
    {
        Step("parked and moved", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
            RenderDirty.MarkTransform(_surface);
        });
        Step("resized while away", () =>
        {
            _holder.RenderSize = new Size<double>(30, 30);
            RenderDirty.MarkGeometry(_holder);
        });
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    [Test]
    public void Parked_AndRevalidatedOnTheWayBack()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("redrawn while away", () => _surface.InvalidateRender(false));
        Step("revalidated and taken back", () =>
        {
            ParkedSubtree.Revalidate(_host);
            _root.Add(_host);
        });
    }

    [Test]
    public void Parked_AndTakenBack_ManyTimes_WithRedrawsBetween()
    {
        var other = new TestControl();
        var otherHolder = new TestControl();
        otherHolder.Add(new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Blue, Box) });
        other.Add(otherHolder);
        for (var i = 0; i < 6; i++)
        {
            Step($"swap {i} out", () =>
            {
                ParkedSubtree.Park(_host);
                _root.Remove(_host);
                if (other.VisualParent == null) _root.Add(other);
                if (other.IsParked) ParkedSubtree.Unpark(other, remeasure: false);
            });
            Step($"redrawn {i}", () => _surface.InvalidateRender(false));
            Step($"swap {i} back", () =>
            {
                ParkedSubtree.Park(other);
                _root.Remove(other);
                _root.Add(_host);
                ParkedSubtree.Unpark(_host, remeasure: false);
                _surface.InvalidateRender(false);
            });
        }
    }

    [Test]
    public void Parked_ThroughAnUnnamedStructuralChange_AndTakenBack()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("something unnamed changed while away", () => TreeLoop.MarksOf(_root).MarkStructural());
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    [Test]
    public void Parked_ThroughAnUnnamedMove_AndTakenBack()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("something unnamed moved while away", () => _cache.Dirty.MarkTransform(null));
        Step("taken back", () =>
        {
            _root.Add(_host);
            ParkedSubtree.Unpark(_host, remeasure: false);
        });
    }

    [Test]
    public void ParkedThenThrownAway_WhileRedrawn()
    {
        Step("parked", () =>
        {
            ParkedSubtree.Park(_host);
            _root.Remove(_host);
        });
        Step("thrown away and redrawn", () =>
        {
            ParkedSubtree.Discard(_host);
            _surface.InvalidateRender(false);
        });
        Step("redrawn after", () => _surface.InvalidateRender(false));
    }

    [Test]
    public void ThrownAway_AndTakenBack_BeforeItsRelease()
    {
        Step("thrown away", () =>
        {
            _root.Remove(_host);
            _host.MarkDiscarded();
            _holder.MarkDiscarded();
            _surface.MarkDiscarded();
        });
        Step("taken back", () => _root.Add(_host));
    }

    [Test]
    public void ThrownAway_WhileStillIn_AndRevived()
    {
        Step("thrown away while still in", () =>
        {
            _holder.MarkDiscarded();
        });
        Step("revived", () => _holder.Revive());
    }

    [Test]
    public void SurfaceRedrawn_WhileItsHostComesBack()
    {
        Step("hidden", () => _host.Visibility = Visibility.Hidden);
        Step("shown and redrawn at once", () =>
        {
            _host.Visibility = Visibility.Visible;
            _surface.Invalidate();
        });
        Step("taken out", () => _root.Remove(_host));
        Step("put back and redrawn at once", () =>
        {
            _root.Add(_host);
            _surface.Invalidate();
        });
    }
}
