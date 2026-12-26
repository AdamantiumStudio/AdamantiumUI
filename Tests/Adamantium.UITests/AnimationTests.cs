using System;
using Adamantium.Core.TypeParsing;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using Adamantium.UI.Core.Templates;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class AnimationTests
{
    // The heartbeat runs what is ON SCREEN: an element outside the tree is not animated, because there is nothing there to
    // move. So a host in these tests goes up the same way a real one does.
    private static Border OnScreen()
    {
        var border = new Border();
        new Rendering.TestRoot(100, 100).Add(border);
        return border;
    }

    // A transform nobody's RenderTransform - so the loop thread animates it, not the render thread - inheriting from an
    // element on screen: it animates in that element's instance.
    private static Transform OnScreenTransform()
    {
        var transform = new Transform();
        transform.InheritanceParent = OnScreen();
        return transform;
    }

    [Test]
    public void DoubleAnimation_InterpolatesAndCompletes()
    {
        var transform = OnScreenTransform();
        var completed = false;

        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() },
            () => completed = true);

        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "From is applied immediately");

        TreeLoop.Animations.Tick(0.5);
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(0.5), "halfway, linear");
        Assert.That(completed, Is.False);

        TreeLoop.Animations.Tick(0.6);   // total 1.1s -> finished
        Assert.That(transform.TranslateX, Is.EqualTo(100).Within(0.001), "final value held");
        Assert.That(completed, Is.True);
    }

    [Test]
    public void DoubleAnimation_RestartReplacesInFlight()
    {
        var transform = OnScreenTransform();
        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() });
        TreeLoop.Animations.Tick(0.5);   // ~50

        // Re-target the same property: the in-flight animation is dropped and a fresh one starts from its From.
        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 200, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() });
        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "restarted from the new From");

        TreeLoop.Animations.Tick(1.0);
        Assert.That(transform.TranslateX, Is.EqualTo(200).Within(0.001));
    }

    [Test]
    public void CancelAnimation_StopsAndRevertsToBaseValue()
    {
        var transform = OnScreenTransform();
        transform.TranslateX = 10;   // local base value

        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() });
        TreeLoop.Animations.Tick(0.5);
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(0.5), "animation overrides the local value while running");

        transform.CancelAnimation(Transform.TranslateXProperty);
        Assert.That(transform.TranslateX, Is.EqualTo(10).Within(0.001), "cancel releases the animation -> reverts to local base");

        TreeLoop.Animations.Tick(0.5);   // further ticks must not move it
        Assert.That(transform.TranslateX, Is.EqualTo(10).Within(0.001), "no longer animating after cancel");
    }

    [Test]
    public void Transition_AnimatesBaseValueChangeFromCurrentToNew()
    {
        var transform = new Transform
        {
            Transitions = new Transitions
            {
                new DoubleTransition { Property = "TranslateX", Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() }
            }
        };
        transform.InheritanceParent = OnScreen();

        transform.TranslateX = 100;   // base change 0 -> 100: the transition eases instead of snapping
        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "starts from the current value (0), not the target");

        TreeLoop.Animations.Tick(0.5);
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "halfway");

        TreeLoop.Animations.Tick(0.6);
        Assert.That(transform.TranslateX, Is.EqualTo(100).Within(0.001), "settles at the new base value");
    }

    [Test]
    public void DoubleAnimation_AutoReverse_PingPongsAndEndsAtFrom()
    {
        var transform = OnScreenTransform();
        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing(),
                                  IterationCount = 2, AutoReverse = true });

        TreeLoop.Animations.Tick(0.5);    // iteration 0 forward @0.5 -> 50
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "first iteration plays forward");

        TreeLoop.Animations.Tick(0.75);   // total 1.25 -> iteration 1 (reversed) @0.25 -> 75
        Assert.That(transform.TranslateX, Is.EqualTo(75).Within(1.0), "second iteration plays backwards");

        TreeLoop.Animations.Tick(1.0);    // total 2.25 >= 2 iterations -> finished at From (even ping-pong count)
        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "ends back at From");
    }

    [Test]
    public void DoubleAnimation_Delay_HoldsFromThenAnimates()
    {
        var transform = OnScreenTransform();
        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing(),
                                  Delay = TimeSpan.FromSeconds(0.5) });

        TreeLoop.Animations.Tick(0.4);    // within the delay -> holds From
        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "holds From during the delay");

        TreeLoop.Animations.Tick(0.6);    // total 1.0 -> active 0.5 -> 50
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "animates after the delay");
    }

    [Test]
    public void DoubleAnimation_InfiniteIteration_NeverCompletes()
    {
        var transform = OnScreenTransform();
        var completed = false;
        transform.BeginAnimation(Transform.TranslateXProperty,
            new DoubleAnimation { From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing(),
                                  IterationCount = double.PositiveInfinity },
            () => completed = true);

        TreeLoop.Animations.Tick(10.5);   // many iterations later
        Assert.That(completed, Is.False, "an infinite animation never fires completion");
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "still cycling (10.5 -> iteration 10 @0.5)");

        transform.CancelAnimation(Transform.TranslateXProperty);   // stop it so it doesn't advance in later tests
    }

    [Test]
    public void Animation_KeyFrames_InterpolateThroughStops()
    {
        var transform = OnScreenTransform();
        var anim = new Animation { Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        anim.KeyFrames.Add(KeyFrameAt(0.0, 0.0));     // 0%   -> 0
        anim.KeyFrames.Add(KeyFrameAt(0.5, 100.0));   // 50%  -> 100
        anim.KeyFrames.Add(KeyFrameAt(1.0, 0.0));     // 100% -> 0
        anim.Apply(transform);

        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "starts at the first keyframe");

        TreeLoop.Animations.Tick(0.25);   // between 0% and 50% -> 50
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "rises toward the middle keyframe");

        TreeLoop.Animations.Tick(0.25);   // 50% -> 100
        Assert.That(transform.TranslateX, Is.EqualTo(100).Within(1.0), "peaks at the middle keyframe");

        TreeLoop.Animations.Tick(0.25);   // between 50% and 100% -> 50
        Assert.That(transform.TranslateX, Is.EqualTo(50).Within(1.0), "falls back toward the last keyframe");

        TreeLoop.Animations.Tick(0.5);    // past the end -> last keyframe
        Assert.That(transform.TranslateX, Is.EqualTo(0).Within(0.001), "ends at the last keyframe");
    }

    private static KeyFrame KeyFrameAt(double cue, double translateX)
    {
        var keyFrame = new KeyFrame { Cue = cue };
        keyFrame.Setters.Add(new Setter("TranslateX", translateX));
        return keyFrame;
    }

    [Test]
    public void PropertyTrigger_EnterAction_RunsAnimation()
    {
        var border = OnScreen();

        var trigger = new PropertyTrigger { Property = "Width", Value = 200.0 };
        var anim = new Animation { Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        anim.KeyFrames.Add(KeyFrameWith("Height", 0.0, 0.0));
        anim.KeyFrames.Add(KeyFrameWith("Height", 1.0, 100.0));
        trigger.EnterActions.Add(new RunAnimationAction { Animation = anim });

        trigger.Apply(new SelfTriggerContext(border));   // condition not met yet (Width = NaN)

        border.Width = 200;   // condition becomes true -> EnterAction starts the animation
        TreeLoop.Animations.Tick(0.5);
        Assert.That(border.Height, Is.EqualTo(50).Within(1.0), "trigger enter action runs the animation");
    }

    [Test]
    public void CueParser_ParsesFractionAndPercent()
    {
        Assert.That(TypeParser.Parse<Cue>("0.5").Value, Is.EqualTo(0.5).Within(1e-9));
        Assert.That(TypeParser.Parse<Cue>("50%").Value, Is.EqualTo(0.5).Within(1e-9));
    }

    [Test]
    public void EasingParser_ParsesNamedEasings()
    {
        // Goes through TypeParser, so it also proves the [TypeParser] attribute on IEasingFunction is wired (same path
        // codegen + the runtime loader use for Easing="...").
        Assert.That(TypeParser.Parse<IEasingFunction>("Linear"), Is.InstanceOf<LinearEasing>());

        var cubicOut = TypeParser.Parse<IEasingFunction>("CubicOut");
        Assert.That(cubicOut, Is.InstanceOf<CubicEasing>());
        Assert.That(((CubicEasing)cubicOut).Mode, Is.EqualTo(EasingMode.Out));
    }

    [Test]
    public void SharedAnimationTarget_RunsOnce_AndStopsOnlyWhenTheLastHostReleases()
    {
        // The loading-skeleton pulse: EVERY loading list animates the SAME keyed theme brush (that is what makes a
        // screenful of cards cost one animation, not one per card). So two hosts running the same animation on it must
        // collapse to ONE, and the first host to stop must not kill the pulse the other still wants.
        TreeLoop.Animations.Reset();
        var sharedBrush = new SolidColorBrush(Colors.White);
        var run = new RunAnimationAction { TargetName = "SkeletonPulseFill", Animation = PulseOpacity() };
        var stop = new StopAnimationAction { TargetName = "SkeletonPulseFill" };
        var listA = new KeyedTargetContext(OnScreen(), sharedBrush);
        var listB = new KeyedTargetContext(OnScreen(), sharedBrush);

        run.Invoke(listA);
        run.Invoke(listB);
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(1), "one animation on the shared target, not one per host");

        stop.Invoke(listA);
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(1), "the other host still wants it - keep pulsing");

        stop.Invoke(listB);
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(0), "last host released -> the pulse stops");
    }

    [Test]
    public void TriggerDeactivatedWhileActive_StopsTheAnimationItStarted()
    {
        // A theme/template swap deactivates a trigger whose condition still HOLDS, so its exit edge never comes. A
        // LOOPING animation started by the enter action would then tick forever against a brush nobody paints with.
        TreeLoop.Animations.Reset();
        var sharedBrush = new SolidColorBrush(Colors.White);
        var host = OnScreen();

        var trigger = new PropertyTrigger { Property = "Width", Value = 200.0 };
        trigger.EnterActions.Add(new RunAnimationAction { TargetName = "SkeletonPulseFill", Animation = PulseOpacity() });
        var activator = trigger.Apply(new KeyedTargetContext(host, sharedBrush));

        host.Width = 200;   // condition met -> the looping pulse starts
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(1));

        activator.Deactivate();
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(0), "teardown must not leave a looping animation behind");
    }

    [Test]
    public void Pulse_TakesItsRangeFromBindingsOnTheElementItRuns()
    {
        TreeLoop.Animations.Reset();
        var border = OnScreen();
        border.DataContext = new Range { Low = 20, High = 80 };
        var pulse = new PulseAnimation { Property = "Height", Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        pulse.SetBinding(PulseAnimation.MinProperty, new Binding(nameof(Range.Low)));
        pulse.SetBinding(PulseAnimation.MaxProperty, new Binding(nameof(Range.High)));

        pulse.Apply(border);
        Assert.That(border.Height, Is.EqualTo(20).Within(0.001), "starts at the bound low end");

        TreeLoop.Animations.Tick(0.5);
        Assert.That(border.Height, Is.EqualTo(50).Within(1.0), "halfway to the bound high end");
    }

    [Test]
    public void ChangingABoundValueWhileItRuns_RestartsTheAnimationWhereItWas()
    {
        TreeLoop.Animations.Reset();
        var border = OnScreen();
        var range = new Range { Low = 0, High = 100 };
        border.DataContext = range;
        var pulse = new PulseAnimation { Property = "Height", Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        pulse.SetBinding(PulseAnimation.MinProperty, new Binding(nameof(Range.Low)));
        pulse.SetBinding(PulseAnimation.MaxProperty, new Binding(nameof(Range.High)));
        pulse.Apply(border);
        TreeLoop.Animations.Tick(0.25);
        Assert.That(border.Height, Is.EqualTo(25).Within(1.0));

        range.High = 200;
        TreeLoop.Flush(border);
        TreeLoop.Animations.Tick(0.0);
        Assert.That(border.Height, Is.EqualTo(50).Within(1.0), "the new range, at the same point of the cycle");
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(1), "restarted in place, not started a second time");

        TreeLoop.Animations.Tick(0.25);
        Assert.That(border.Height, Is.EqualTo(100).Within(1.0), "and it carries on from there");
    }

    [Test]
    public void APulseLoopsBackAndForthByDefault_AndATemplateCanSayOtherwise()
    {
        var pulse = new PulseAnimation();
        Assert.That(pulse.AutoReverse, Is.True);
        Assert.That(pulse.IterationCount, Is.EqualTo(double.PositiveInfinity));

        // What markup inside a template writes: below a local value, so a default set as one would mask it.
        pulse.SetValue(Animation.IterationCountProperty, 3.0, ValuePriority.Template);
        Assert.That(pulse.IterationCount, Is.EqualTo(3.0));
    }

    [Test]
    public void ADoubleAnimationInATrigger_AnimatesThePropertyItNames()
    {
        TreeLoop.Animations.Reset();
        var border = OnScreen();
        var trigger = new PropertyTrigger { Property = "Width", Value = 200.0 };
        trigger.EnterActions.Add(new RunAnimationAction
        {
            Animation = new DoubleAnimation
            {
                Property = "Height", From = 0, To = 100, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing()
            }
        });
        trigger.Apply(new SelfTriggerContext(border));

        border.Width = 200;
        TreeLoop.Animations.Tick(0.5);
        Assert.That(border.Height, Is.EqualTo(50).Within(1.0));
    }

    [Test]
    public void AStylesTrigger_GivesEveryElementAnAnimationOfItsOwn()
    {
        // One action for every element the style applies to: each runs a copy, so a binding reads that element's data.
        TreeLoop.Animations.Reset();
        var first = OnScreen();
        var second = OnScreen();
        first.DataContext = new Range { Low = 10, High = 20 };
        second.DataContext = new Range { Low = 70, High = 80 };
        var pulse = new PulseAnimation { Property = "Height", Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        pulse.SetBinding(PulseAnimation.MinProperty, new Binding(nameof(Range.Low)));
        pulse.SetBinding(PulseAnimation.MaxProperty, new Binding(nameof(Range.High)));
        var run = new RunAnimationAction { Animation = pulse };

        run.Invoke(new StyleTriggerExecutionContext(first, null));
        run.Invoke(new StyleTriggerExecutionContext(second, null));

        Assert.Multiple(() =>
        {
            Assert.That(first.Height, Is.EqualTo(10).Within(0.001), "the first element pulses from its own low end");
            Assert.That(second.Height, Is.EqualTo(70).Within(0.001), "and the second from its own");
            Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(2), "two animations, one per element");
            Assert.That(pulse.InheritanceParent, Is.Null, "the style's own animation runs on no element");
        });
    }

    [Test]
    public void AStylesTrigger_WithNothingBound_RunsTheOneAnimationOnEveryElement()
    {
        // Nothing to read from an element, so nothing to copy: one object, as many runs.
        TreeLoop.Animations.Reset();
        var first = OnScreen();
        var second = OnScreen();
        var grow = new DoubleAnimation { Property = "Height", From = 0, To = 100, Duration = TimeSpan.FromSeconds(1) };
        var run = new RunAnimationAction { Animation = grow };

        run.Invoke(new StyleTriggerExecutionContext(first, null));
        run.Invoke(new StyleTriggerExecutionContext(second, null));

        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(2));
        Assert.That(grow.InheritanceParent, Is.Null, "an animation with no bindings takes no element as its parent");
    }

    [Test]
    public void ChangingAFinishedAnimation_DoesNotRunItAgain()
    {
        // A completion handler that edits its own animation must not restart it - and so complete it - once more.
        TreeLoop.Animations.Reset();
        var border = OnScreen();
        var completions = 0;
        DoubleAnimation grow = null;
        grow = new DoubleAnimation { Property = "Height", From = 0, To = 100, Duration = TimeSpan.FromSeconds(1) };
        grow.Apply(border, () =>
        {
            completions++;
            grow.To = 200;
        });

        TreeLoop.Animations.Tick(1.5);
        Assert.That(completions, Is.EqualTo(1));
    }

    [Test]
    public void ACopy_HasTheSameValuesAndBindings()
    {
        var original = new DoubleAnimation { Property = "Opacity", From = 0.2, Duration = TimeSpan.FromSeconds(3) };
        original.SetBinding(DoubleAnimation.ToProperty, new Binding(nameof(Range.High)));

        var copy = (DoubleAnimation)original.Clone();

        Assert.Multiple(() =>
        {
            Assert.That(copy, Is.Not.SameAs(original));
            Assert.That(copy.Property, Is.EqualTo("Opacity"));
            Assert.That(copy.From, Is.EqualTo(0.2));
            Assert.That(copy.Duration, Is.EqualTo(TimeSpan.FromSeconds(3)));
            Assert.That(BindingEngine.GetBindingExpression(copy, DoubleAnimation.ToProperty), Is.Not.Null);
        });
    }

    [Test]
    public void ABoundDoubleAnimation_ChangedWhileItRuns_RestartsWhereItWas()
    {
        TreeLoop.Animations.Reset();
        var border = OnScreen();
        var range = new Range { Low = 0, High = 100 };
        border.DataContext = range;
        var grow = new DoubleAnimation { Property = "Height", From = 0, Duration = TimeSpan.FromSeconds(1), Easing = new LinearEasing() };
        grow.SetBinding(DoubleAnimation.ToProperty, new Binding(nameof(Range.High)));
        grow.Apply(border);
        TreeLoop.Animations.Tick(0.25);
        Assert.That(border.Height, Is.EqualTo(25).Within(1.0));

        range.High = 200;
        TreeLoop.Flush(border);
        TreeLoop.Animations.Tick(0.0);
        Assert.That(border.Height, Is.EqualTo(50).Within(1.0), "the new end, at the same point");
        Assert.That(TreeLoop.Animations.ActiveCount, Is.EqualTo(1));
    }

    private sealed class Range : System.ComponentModel.INotifyPropertyChanged
    {
        private double _high;

        public double Low { get; set; }

        public double High
        {
            get => _high;
            set
            {
                _high = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(High)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    }

    private static PulseAnimation PulseOpacity() =>
        new() { Property = "Opacity", Min = 0.05, Max = 0.15, Duration = TimeSpan.FromSeconds(1) };

    private static KeyFrame KeyFrameWith(string property, double cue, double value)
    {
        var keyFrame = new KeyFrame { Cue = cue };
        keyFrame.Setters.Add(new Setter(property, value));
        return keyFrame;
    }

    // Minimal style/logical execution context (StyleTriggerExecutionContext is internal): the host is the only target.
    private sealed class SelfTriggerContext : ITriggerExecutionContext
    {
        private readonly IFundamentalUIComponent _host;
        public SelfTriggerContext(IFundamentalUIComponent host) => _host = host;
        public IFundamentalUIComponent HostComponent => _host;
        public ITheme Theme => null;
        public IAdamantiumComponent FindTarget(string targetName) => _host;
    }

    // A named target that is NOT a part of the host - what the real context resolves from the theme's keyed resources
    // (a shared brush). Each context is one HOST animating that same shared target.
    private sealed class KeyedTargetContext : ITriggerExecutionContext
    {
        private readonly IAdamantiumComponent _target;
        public KeyedTargetContext(IFundamentalUIComponent host, IAdamantiumComponent target)
        {
            HostComponent = host;
            _target = target;
        }
        public IFundamentalUIComponent HostComponent { get; }
        public ITheme Theme => null;
        public IAdamantiumComponent FindTarget(string targetName) =>
            string.IsNullOrEmpty(targetName) ? HostComponent : _target;
    }

    [Test]
    public void WorldTransform_HonorsRenderTransform()
    {
        var element = new Border();
        var baseline = element.WorldTransform;

        element.RenderTransform = new Transform { TranslateX = 30, TranslateY = 12 };
        var moved = element.WorldTransform;

        // Translation lives in M41/M42; comparing the delta isolates the RenderTransform contribution from any bounds.
        Assert.That(moved.M41 - baseline.M41, Is.EqualTo(30).Within(0.001), "RenderTransform.TranslateX feeds WorldTransform");
        Assert.That(moved.M42 - baseline.M42, Is.EqualTo(12).Within(0.001), "RenderTransform.TranslateY feeds WorldTransform");
    }

    [Test]
    public void ContentTransition_KeepsOutgoingThenRemovesOnCompletion()
    {
        var presenter = new ContentPresenter
        {
            UIContext = TreeLoop.Context,
            ContentTransition = ContentTransition.SlideLeft,
            TransitionDuration = 0.2,
        };

        var first = new Border();
        presenter.Content = first;
        presenter.Measure(new Size<double>(200, 100), force: true);
        presenter.Arrange(new Rect(0, 0, 200, 100));

        var second = new Border();
        presenter.Content = second;
        presenter.Measure(new Size<double>(200, 100), force: true);
        presenter.Arrange(new Rect(0, 0, 200, 100));

        Assert.That(presenter.GetVisualDescendants(), Does.Contain(first), "outgoing content stays during the slide");
        Assert.That(presenter.GetVisualDescendants(), Does.Contain(second), "incoming content added");
        Assert.That(second.RenderTransform, Is.Not.Null);
        Assert.That(second.RenderTransform.TranslateX, Is.EqualTo(200).Within(0.5), "incoming starts off-screen at +width");

        AnimationTime.Pass(0.25);   // past the 0.2s duration

        Assert.That(second.RenderTransform.TranslateX, Is.EqualTo(0).Within(0.01), "incoming settles at 0");
        Assert.That(presenter.GetVisualDescendants(), Does.Not.Contain(first), "outgoing removed once its slide-out completes");
    }
}
