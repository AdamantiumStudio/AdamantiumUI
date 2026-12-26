using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

// ContentPresenter.DeferContent: the requested content arrives, a superseded build never replaces newer content, and a
// render with no next frame builds inline.
[TestFixture]
public class DeferredContentTests
{
    private static readonly Size<double> Host = new(100, 100);

    // A view that asks to be cached - what x:KeepAlive states in markup, which generated code-behind overrides the same way.
    private sealed class CachedBorder : Border
    {
        public override NavigationCacheMode KeepAlive => NavigationCacheMode.Required;
    }

    // Drains the loop queue (what UIApplication.Update does at the top of a frame) until the presenter has adopted its
    // content or the wait runs out. Time is a ceiling for the harness, not a target.
    private static bool PumpUntil(Func<bool> done, ContentPresenter presenter, double seconds = 5, double tick = 0)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            presenter.Dispatcher.Drain();
            presenter.Measure(Host);
            presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));
            if (tick > 0) TreeLoop.Animations.Tick(tick);
            TreeLoop.Compositor.StartPending();   // the frame is over
            if (done()) return true;
            Thread.Sleep(1);
        }

        return false;
    }

    private static Size<double>? SizeOfChild(ContentPresenter presenter) =>
        presenter.VisualChildren.FirstOrDefault() is IMeasurableComponent child ? child.DesiredSize : null;

    // While a swap plays there are TWO children - the one leaving and the one arriving - so "what is on screen" is a
    // question about the whole set, not about the first of them.
    private static bool HasChild(ContentPresenter presenter, Size<double> size) =>
        presenter.VisualChildren.OfType<IMeasurableComponent>().Any(c => c.DesiredSize == size);

    [SetUp]
    public void Reset() => TreeLoop.Parked.Clear();

    // The content asked for asynchronously still arrives, and it is the content that was asked for - not the loading
    // stand-in it replaces. The FIRST frame is allowed to show the spinner; that is the whole point, so what is pinned is
    // that it CONVERGES.
    [Test]
    public void DeferredContent_Arrives_AndReplacesTheLoadingVisual()
    {
        var content = new object();
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } }),
            Content = content
        };

        presenter.Measure(Host);
        Assert.That(SizeOfChild(presenter), Is.EqualTo(new Size<double>(8, 8)),
            "the LOADING visual stands in the content's place from the first measure");

        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True,
            "the real content has to appear once it has been built");
    }

    // A user who leaves before the content is ready must not be shown it when it lands - the tab they LEFT would take the
    // place of the one they chose. The work is not thrown away either: a view asking to be cached waits by reference,
    // so coming back is a return rather than a rebuild.
    [Test]
    public void LeavingBeforeItLands_ParksTheFinishedContent_InsteadOfShowingIt()
    {
        var first = new object();
        var second = new object();
        var firstBuilds = 0;

        var firstTemplate = new DataTemplate(() =>
        {
            firstBuilds++;
            return new TemplateResult { RootComponent = new CachedBorder { Width = 40, Height = 30 } };
        });

        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = firstTemplate,
            Content = first
        };

        presenter.Measure(Host);

        // Left before it landed.
        presenter.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 12, Height = 12 } });
        presenter.Content = second;

        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(12, 12), presenter), Is.True,
            "the content the user actually chose has to be the one that shows");

        // Give the superseded build every chance to land on top of it.
        PumpUntil(() => false, presenter, seconds: 0.3);
        Assert.That(SizeOfChild(presenter), Is.EqualTo(new Size<double>(12, 12)),
            "a build the user walked away from must never replace the content they chose");

        // ...and it was preserved, not destroyed: coming back takes it out of the park instead of building it again.
        presenter.ContentTemplate = firstTemplate;
        presenter.Content = first;
        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True,
            "returning to the tab has to show the content that was built while it was away");
        Assert.That(firstBuilds, Is.EqualTo(1), "the finished build was parked, so the return must not build it again");
    }

    // Flicking through tabs faster than they build: whatever the user lands on is what must end up on screen, and the
    // spinner must not be where the content should be. Every earlier build is superseded on its way - some before they
    // start, some mid-flight - and none of them may take the place of the one that was actually chosen.
    [Test]
    public void FlickingThroughContent_EndsOnTheOneTheUserStoppedAt()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } })
        };

        for (var i = 1; i <= 6; i++)
        {
            var size = 20 + i * 10;
            presenter.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = size, Height = size } });
            presenter.Content = new object();
            presenter.Measure(Host);   // the frame the switch lands in
        }

        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(80, 80), presenter), Is.True,
            "the content the user stopped at has to be the one that shows - and it has to show at all");
    }

    // Content adopted after a deferred build that STRETCHES fills the presenter. The layout pass can find it dirty before
    // the presenter has arranged it, and arranges it on its own into its desired size; the presenter then arranges at the
    // size it had for the spinner, and that same size is not "nothing changed" - the child was arranged into another slot.
    [Test]
    public void AdoptedContentThatStretches_FillsThePresenter()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult
            {
                RootComponent = new Border { Child = new Border { Width = 40, Height = 30 } }
            }),
            Content = new object()
        };

        presenter.Measure(Host);
        presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));
        var spinner = presenter.VisualChildren.First();

        var sw = Stopwatch.StartNew();
        IMeasurableComponent adopted = null;
        while (adopted == null && sw.Elapsed.TotalSeconds < 5)
        {
            presenter.Dispatcher.Drain();
            if (presenter.VisualChildren.FirstOrDefault(c => !ReferenceEquals(c, spinner)) is IMeasurableComponent child)
            {
                adopted = child;
                break;
            }

            presenter.Measure(Host);
            presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));
            TreeLoop.Compositor.StartPending();
            Thread.Sleep(1);
        }

        Assert.That(adopted, Is.Not.Null, "precondition: the content arrives");

        presenter.Measure(Host);
        adopted.Arrange(new Rect(adopted.DesiredSize));
        presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));

        Assert.That(adopted.RenderSize, Is.EqualTo(Host));
    }

    // A background build that fails leaves the presenter holding a spinner forever, which is worse than the pause it was
    // meant to hide. It falls back to building the ordinary way instead - the case that showed up as a tab that never
    // arrived when two views were being built at once.
    [Test]
    public void AFailedBackgroundBuild_FallsBackToBuildingItHere()
    {
        var attempts = 0;
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() =>
            {
                // Fails exactly once, the way a registry written for one builder at a time fails the second one.
                if (System.Threading.Interlocked.Increment(ref attempts) == 1) throw new InvalidOperationException("busy");
                return new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } };
            }),
            Content = new object()
        };

        presenter.Measure(Host);

        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True,
            "a failed background build must not leave the spinner standing - the content is built here instead");
    }

    // The loading visual stands in for the tab being ENTERED: it comes in with the swap, in that tab's place, and content
    // that lands during the swap waits for it to finish before it takes the spinner's place.
    [Test]
    public void ContentThatArrivesMidTransition_WaitsForTheSwapToFinish()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } }),
            Content = new object()
        };

        // Animations run for what is on screen, so the presenter goes up like a real one - under a surface that is NOT
        // one-shot, or there would be nothing to defer.
        var window = new Window { UIContext = TreeLoop.Context, Width = 100, Height = 100, Content = presenter };
        ((IMeasurableComponent)window).Measure(Host);
        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True, "first content arrives");

        presenter.ContentTransition = ContentTransition.SlideLeft;
        presenter.TransitionDuration = 0.5;
        presenter.LoadingDelay = 0;
        presenter.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 60, Height = 50 } });
        presenter.Content = new object();

        presenter.Measure(Host);
        presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));   // the swap starts here

        // The build lands well inside the half-second the swap takes; until it is over, nothing new may appear.
        PumpUntil(() => false, presenter, seconds: 0.25);
        Assert.That(HasChild(presenter, new Size<double>(60, 50)), Is.False,
            "while the tab that is leaving is still sliding, the content it would slide over must not be swapped in");
        Assert.That(HasChild(presenter, new Size<double>(8, 8)), Is.True,
            "...the spinner comes in with the swap, in the place of the tab being entered");
        Assert.That(HasChild(presenter, new Size<double>(40, 30)), Is.True, "what is on screen is the tab on its way out");

        // ...and once the swap is over, it takes its place.
        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(60, 50), presenter, seconds: 5, tick: 0.1), Is.True,
            "the content takes its place as soon as the swap it belongs to is done");
    }

    // Content built during the swap still has to be put up, and on a large view that holds the loop thread for a second
    // (the DataGrid page: 1.8 s). The spinner goes up first, for a frame of its own, so it turns through that second.
    [Test]
    public void ContentThatArrivesMidTransition_PutsTheSpinnerUpBeforeItself()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } }),
            Content = new object()
        };

        var window = new Window { UIContext = TreeLoop.Context, Width = 100, Height = 100, Content = presenter };
        ((IMeasurableComponent)window).Measure(Host);
        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True, "first content arrives");

        presenter.ContentTransition = ContentTransition.SlideLeft;
        presenter.TransitionDuration = 0.5;
        presenter.LoadingDelay = 0;
        presenter.ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 60, Height = 50 } });
        presenter.Content = new object();
        presenter.Measure(Host);
        presenter.Arrange(new Rect(0, 0, Host.Width, Host.Height));
        PumpUntil(() => false, presenter, seconds: 0.25);

        var spinnerFirst = false;
        Assert.That(PumpUntil(() =>
        {
            if (HasChild(presenter, new Size<double>(60, 50))) return true;
            spinnerFirst |= presenter.VisualChildren.Count == 1 && HasChild(presenter, new Size<double>(8, 8));
            return false;
        }, presenter, seconds: 5, tick: 0.1), Is.True, "the content arrives");
        Assert.That(spinnerFirst, Is.True,
            "the spinner is up alone - the tab that left gone - for a frame before the content is put up");
    }

    // A swap waits a moment for content built in the background: ready by then, it comes in itself, with no spinner.
    [Test]
    public void ContentReadyWithinTheLoadingDelay_ComesInWithTheSwap()
    {
        var presenter = SwapReadyPresenter(new DataTemplate(() =>
            new TemplateResult { RootComponent = new Border { Width = 60, Height = 50 } }), loadingDelay: 2);

        var spinner = false;
        var together = PumpUntil(() =>
        {
            spinner |= HasChild(presenter, new Size<double>(8, 8));
            return HasChild(presenter, new Size<double>(60, 50)) && HasChild(presenter, new Size<double>(40, 30));
        }, presenter, seconds: 5);

        var arriving = presenter.VisualChildren.OfType<IMeasurableComponent>()
            .First(c => c.DesiredSize == new Size<double>(60, 50));
        PumpUntil(() => false, presenter, seconds: 0.1, tick: 0.05);

        Assert.Multiple(() =>
        {
            Assert.That(together, Is.True, "the new content comes in beside the old one, as the swap starts");
            Assert.That(spinner, Is.False, "no spinner for content ready in time");
            Assert.That(((IUIComponent)arriving).RenderTransform?.Matrix.M41 ?? 0, Is.Not.EqualTo(0),
                "and slides in: the swap plays");
        });
    }

    // Content not ready within the delay: the spinner comes in with the swap, and the content follows it.
    [Test]
    public void ContentLateForTheLoadingDelay_SendsTheSpinnerIn()
    {
        var presenter = SwapReadyPresenter(new DataTemplate(() =>
        {
            Thread.Sleep(600);
            return new TemplateResult { RootComponent = new Border { Width = 60, Height = 50 } };
        }), loadingDelay: 0.1);

        var spinnerWithTheOld = PumpUntil(() =>
            HasChild(presenter, new Size<double>(8, 8)) && HasChild(presenter, new Size<double>(40, 30)), presenter,
            seconds: 0.5, tick: 0.016);

        Assert.Multiple(() =>
        {
            Assert.That(spinnerWithTheOld, Is.True, "after the delay the spinner swaps in for the tab being entered");
            Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(60, 50), presenter, seconds: 5,
                tick: 0.1), Is.True, "and the content follows");
        });
    }

    // A presenter showing its first content (40x30), then swapping by a slide to content built by template.
    private static ContentPresenter SwapReadyPresenter(DataTemplate next, double loadingDelay)
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } }),
            Content = new object()
        };
        var window = new Window { UIContext = TreeLoop.Context, Width = 100, Height = 100, Content = presenter };
        ((IMeasurableComponent)window).Measure(Host);
        Assert.That(PumpUntil(() => SizeOfChild(presenter) == new Size<double>(40, 30), presenter), Is.True, "first content arrives");

        presenter.ContentTransition = ContentTransition.SlideLeft;
        presenter.TransitionDuration = 0.5;
        presenter.LoadingDelay = loadingDelay;
        presenter.ContentTemplate = next;
        presenter.Content = new object();
        return presenter;
    }

    // A one-shot render has no "next frame", so it must not hand back a picture with a spinner where the content belongs:
    // the synchronous switch is what every bake path (RenderTargetBitmap, the designer preview, the test harness) turns on.
    [Test]
    public void AOneShotRender_BuildsItsContentInline()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            DeferContent = true,
            LoadingTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 8, Height = 8 } }),
            ContentTemplate = new DataTemplate(() => new TemplateResult { RootComponent = new Border { Width = 40, Height = 30 } }),
            Content = new object()
        };

        // A surface that is drawn once - the harness, a bitmap bake, the designer preview. It says so itself; nothing is
        // switched on around the render.
        new Rendering.TestRoot(100, 100).Add(presenter);
        presenter.Measure(Host);

        Assert.That(SizeOfChild(presenter), Is.EqualTo(new Size<double>(40, 30)),
            "a bake has only the frame it was asked for - its content cannot be left for later");
    }
}
