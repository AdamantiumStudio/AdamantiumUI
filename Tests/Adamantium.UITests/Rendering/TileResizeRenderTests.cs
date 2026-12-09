using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests.Rendering;

// While tiles resize, the applier's frozen layout replica matches the live tree per component, on the in-flight frames.
[TestFixture]
public class TileResizeRenderTests
{
    private const double ViewportW = 1200;
    private const double ViewportH = 550;

    private sealed class TestWindowRoot : Grid, IRootVisualComponent
    {
        public Vector2<double> PointToClient(PixelPoint point) => new((float)point.X, (float)point.Y);
        public PixelPoint PointToScreen(Vector2<double> point) => new(point.X, point.Y);
        public PixelPoint Position { get; set; }
        public void AttachContextAndInitialize(IUIContext context) { }
        public double Left { get; set; }
        public double Top { get; set; }
        public string Title { get; set; }
        public double ClientWidth { get; set; }
        public double ClientHeight { get; set; }
        public IUIContext UIContext => null;
    }

    private static (TestWindowRoot root, ItemsControl ic, WrapPanel panel) BuildTiles(int count, double cell)
    {
        var items = Enumerable.Range(0, count).Cast<object>().ToList();
        var ic = new ItemsControl
        {
            ItemsSource = items,
            ItemTemplate = new DataTemplate(() => new TemplateResult
            {
                RootComponent = new Border { Margin = new Thickness(3), Background = Brushes.Red }   // a tile that DRAWS
            }),
            ItemsPanel = new ItemsPanelTemplate(() => new TemplateResult
            {
                RootComponent = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = cell, ItemHeight = cell }
            }),
            Template = new ControlTemplate(() =>
            {
                var presenter = new ItemsPresenter();
                var result = new TemplateResult { RootComponent = presenter };
                result.RegisterName("PART_ItemsPresenter", presenter);
                return result;
            })
        };
        var root = new TestWindowRoot { ClientWidth = ViewportW, ClientHeight = ViewportH };
        root.Children.Add(ic);
        WindowExtension.UpdateTree(root);
        return (root, ic, (WrapPanel)ic.ItemsHostPanel);
    }

    // Every component the draw pass will draw must be drawn with the geometry LAYOUT gave it. A mismatch is a tile rendered
    // at its previous size or previous slot - a gap or an overlap, exactly what the slider produces on screen.
    private static void AssertDrawnGeometryIsFresh(RenderCache cache, string when)
    {
        var stale = new List<string>();
        var snapshot = cache.AppliedSnapshot;

        foreach (var component in cache.DrawnComponents)
        {
            if (!snapshot.TryGetValue(component, out var frozen))
            {
                stale.Add($"{Name(component)}: DRAWN but the draw side has no layout for it at all");
                continue;
            }

            if (frozen.RenderSize != component.RenderSize)
                stale.Add($"{Name(component)}: drawn at size {frozen.RenderSize}, laid out at {component.RenderSize}");
            else if (frozen.LocalTransform != component.LocalTransform)
                stale.Add($"{Name(component)}: drawn at a stale position (transform differs from the laid-out one)");
            else if (!ReferenceEquals(frozen.RenderParent, component.RenderParent))
                stale.Add($"{Name(component)}: drawn under a stale parent - its whole composed position is wrong");
        }

        Assert.That(stale, Is.Empty,
            $"{when}: the draw side is drawing {stale.Count} component(s) from stale layout - that IS the gap/overlap:\n"
            + string.Join("\n", stale.Take(10)));
    }

    private static string Name(IUIComponent c) => $"{c.GetType().Name}#{c.RenderId.ToString()[..8]}";

    // The slider: the cell size changes and the layout is driven ONE pass at a time, with the frame RECORDED after each pass -
    // which is what the app does, and why the artifacts are visible mid-drag rather than only at the end.
    [Test]
    public void TileResize_DrawnGeometryNeverGoesStale()
    {
        var (root, ic, panel) = BuildTiles(6000, 24);
        var cache = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        cache.DrawsTreeOf(root);

        for (var i = 0; i < 40; i++) { WindowExtension.UpdateTree(root); cache.BuildFromVisualTree(root); }
        AssertDrawnGeometryIsFresh(cache, "after the initial fill");

        // Drag the slider: every step resizes the cells, re-lays out ONCE, and records ONE frame - no settling in between.
        double cell = 24;
        for (var step = 0; step < 25; step++)
        {
            cell += step % 2 == 0 ? 9 : -4;   // grow and shrink, like a hand on a slider
            panel.ItemWidth = cell;
            panel.ItemHeight = cell;


            WindowExtension.UpdateTree(root);
            cache.BuildFromVisualTree(root);

            AssertDrawnGeometryIsFresh(cache, $"mid-drag, step {step} (cell={cell})");
        }
    }

    // ...and the paint ORDER must still be the one a full walk derives, all the way through the drag: a resize realizes and
    // recycles containers, which is precisely when a spliced order can drift out of the tree's.
    [Test]
    public void TileResize_KeepsPaintOrder()
    {
        var (root, ic, panel) = BuildTiles(2000, 24);
        var cache = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        cache.DrawsTreeOf(root);

        for (var i = 0; i < 40; i++)
        {
            WindowExtension.UpdateTree(root);
            cache.BuildFromVisualTree(root);
            AssertOrderMatchesTree(cache, root, $"during the initial fill, frame {i} ({cache.LastBuildKind})");
        }

        double cell = 24;
        for (var step = 0; step < 15; step++)
        {
            cell += step % 2 == 0 ? 9 : -4;
            panel.ItemWidth = cell;
            panel.ItemHeight = cell;

            var marks0 = cache.Dirty.TotalStructuralMarks;
            WindowExtension.UpdateTree(root);
            var marks = cache.Dirty.TotalStructuralMarks - marks0;   // did the collapse NAME anyone?

            cache.BuildFromVisualTree(root);
            TestContext.WriteLine($"step {step,2} cell={cell,-4} kind={cache.LastBuildKind,-10} structuralMarks={marks,-5} drawn={cache.PaintOrder.Count}");
            AssertOrderMatchesTree(cache, root, $"mid-drag, step {step} (cell={cell}, {cache.LastBuildKind})");
        }
    }

    // A viewport resize splices rather than walking, and nothing is drawn from stale layout.
    [Test]
    public void ViewportResize_Splices_AndKeepsDrawnGeometryFresh()
    {
        var (root, ic, panel) = BuildTiles(6000, 24);
        var cache = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        cache.DrawsTreeOf(root);
        for (var i = 0; i < 40; i++) { TreeLoop.MarksOf(root).Clear(); WindowExtension.UpdateTree(root); cache.BuildFromVisualTree(root); }

        var fullWalks = 0;
        double w = ViewportW;
        for (var step = 0; step < 20; step++)
        {
            TreeLoop.MarksOf(root).Clear();   // mirror the app's post-frame clear; the reference-order assert below re-dirties the global set
            w += step % 2 == 0 ? 140 : -60;          // drag the window edge
            root.ClientWidth = w;
            root.Width = w;


            WindowExtension.UpdateTree(root);
            cache.BuildFromVisualTree(root);
            if (cache.LastBuildKind == RenderBuildKind.Full) fullWalks++;

            AssertDrawnGeometryIsFresh(cache, $"mid-resize, step {step} (width={w}, {cache.LastBuildKind})");
            AssertOrderMatchesTree(cache, root, $"mid-resize, step {step} (width={w}, {cache.LastBuildKind})");
        }

        Assert.That(fullWalks, Is.Zero,
            $"a resize re-recorded the WHOLE tree on {fullWalks} of 20 frames - the splice was refused exactly where it matters most");
    }

    // A slow machine binds only part of the window per frame, so tiles are still arriving while the edge is dragged. The
    // containers draw nothing of their own; a partial re-render once gave each an empty group in the paint order. The
    // number bound per frame varies as it does on a loaded machine - fixed by the seed, which picks a failing sequence.
    [TestCase(38), TestCase(146)]
    public void ViewportResize_WhileTilesStillBind_KeepsPaintOrder(int seed)
    {
        var random = new System.Random(seed);
        var (root, ic, panel) = BuildTiles(6000, 24);
        panel.FillBindBudget = 0.0001;   // the floor below decides how many bind
        panel.ScrollBindBudget = 0.0001;
        var cache = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        cache.DrawsTreeOf(root);

        var fillFrames = random.Next(1, 40);
        for (var i = 0; i < fillFrames; i++)
        {
            panel.MinBindsPerPass = random.Next(1, 400);
            TreeLoop.MarksOf(root).Clear();
            WindowExtension.UpdateTree(root);
            cache.BuildFromVisualTree(root);
        }

        double w = ViewportW;
        for (var step = 0; step < 20; step++)
        {
            TreeLoop.MarksOf(root).Clear();
            w += step % 2 == 0 ? 140 : -60;
            root.ClientWidth = w;
            root.Width = w;
            panel.MinBindsPerPass = random.Next(1, 400);


            WindowExtension.UpdateTree(root);
            cache.BuildFromVisualTree(root);
            AssertOrderMatchesTree(cache, root, $"after {fillFrames} fill frames, step {step} (width={w}, {cache.LastBuildKind})");
        }
    }

    // The spliced paint order, held against the one a full walk of the SAME tree derives.
    private static void AssertOrderMatchesTree(RenderCache cache, TestWindowRoot root, string when)
    {
        var actual = cache.PaintOrder;

        var reference = new RenderCache(new DrawingContext(), new FakeRenderUnitFactory());
        root.InvalidateRender(true);
        reference.BuildFromVisualTree(root);
        var expected = reference.PaintOrder;
        if (actual.SequenceEqual(expected)) return;

        var inTree = reference.DrawnComponents.Select(c => c.RenderId).ToHashSet();
        var gone = cache.DrawnComponents.Where(c => !inTree.Contains(c.RenderId)).ToList();
        var missing = expected.Except(actual).Count();
        // Where they part; when one is the other plus a tail, the end of the shorter.
        var common = System.Math.Min(actual.Count, expected.Count);
        var at = Enumerable.Range(0, common).Where(i => actual[i] != expected[i]).DefaultIfEmpty(common).First();

        // WHY is each one gone? That is the whole question - the splice frees a component only when a mark NAMED it.
        var why = gone.Take(6).Select(c =>
        {
            var hidden = "";
            for (var a = c.VisualParent; a != null; a = a.VisualParent)
                if (a.Visibility != Visibility.Visible) { hidden = $" (ancestor {a.GetType().Name} is {a.Visibility})"; break; }
            return $"    {c.GetType().Name}: visibility={c.Visibility} attached={c.IsAttachedToVisualTree}{hidden}";
        });

        // The two counts above see only groups that hold units. An extra entry can also be a group listed twice, or an
        // empty group the full walk does not list - so name both, by type.
        var byId = new Dictionary<System.Guid, IUIComponent>();
        var walk = new Stack<IUIComponent>();
        walk.Push(root);
        while (walk.Count > 0)
        {
            var c = walk.Pop();
            byId[c.RenderId] = c;
            foreach (var child in c.VisualChildren) walk.Push(child);
        }

        string TypeOf(System.Guid id) => byId.TryGetValue(id, out var c) ? c.GetType().Name : "(not in the tree)";
        string Tally(IEnumerable<System.Guid> ids) =>
            string.Join(", ", ids.GroupBy(TypeOf).Select(g => $"{g.Key} x{g.Count()}"));

        var listedTwice = actual.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        var expectedSet = expected.ToHashSet();
        var extra = actual.Distinct().Where(id => !expectedSet.Contains(id)).ToList();

        Assert.Fail($"{when}: the spliced paint order drifted from the tree's.\n" +
                    $"  counts: spliced={actual.Count} tree={expected.Count}\n" +
                    $"  drawn-but-gone={gone.Count}, in-tree-but-never-drawn={missing}\n" +
                    $"  listed more than once: {listedTwice.Count} ({Tally(listedTwice)})\n" +
                    $"  listed but not in the tree's order: {extra.Count} ({Tally(extra)})\n" +
                    $"  first divergence at rank {at}: spliced {(at < actual.Count ? TypeOf(actual[at]) : "(end)")}, " +
                    $"tree {(at < expected.Count ? TypeOf(expected[at]) : "(end)")}\n" +
                    $"  why they are gone:\n" + string.Join("\n", why));
    }
}
