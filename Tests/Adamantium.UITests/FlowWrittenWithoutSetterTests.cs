using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A fill that flows - a living aura, an animated noise or fractal - flows however it was brought to life: a
/// style, a binding or an inspector writes its properties without the setters, and its clock must run all the same.</summary>
[TestFixture]
public class FlowWrittenWithoutSetterTests
{
    private static Border Shown()
    {
        var element = new Border();
        new Rendering.TestRoot(10, 10).Add(element);
        return element;
    }

    [Test]
    public void TurbulenceWrittenWithoutTheSetter_SetsTheAuraFlowing()
    {
        var clock = TreeLoop.Animations.NoiseClock;
        Assume.That(clock.Advancing, Is.False, "precondition: nothing else holds the clock");
        var aura = new Aura { Radius = 8, Color = Colors.Red };
        Shown().Aura = aura;

        aura.SetCurrentValue(Aura.TurbulenceProperty, 1.0);
        var flowing = clock.Advancing;
        // A clock let go stops at its next tick.
        aura.SetCurrentValue(Aura.IsEnabledProperty, false);
        TreeLoop.Animations.Tick(0.1);
        var stopped = !clock.Advancing;
        aura.SetCurrentValue(Aura.IsEnabledProperty, true);
        var again = clock.Advancing;
        aura.SetCurrentValue(Aura.TurbulenceProperty, 0.0);
        TreeLoop.Animations.Tick(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(flowing, Is.True, "brought to life as an inspector does");
            Assert.That(stopped, Is.True, "switched off, it lets the clock go");
            Assert.That(again, Is.True, "switched on again, it flows again");
            Assert.That(clock.Advancing, Is.False, "still again, it lets the clock go");
        });
    }

    [Test]
    public void AnimateWrittenWithoutTheSetter_SetsTheNoiseFlowing_AtItsSpeed()
    {
        var clock = TreeLoop.Animations.NoiseClock;
        Assume.That(clock.Advancing, Is.False, "precondition: nothing else holds the clock");
        var noise = new NoiseBrush();
        Shown().Background = noise;

        noise.SetCurrentValue(NoiseBrush.FlowSpeedProperty, 2.0);
        noise.SetCurrentValue(NoiseBrush.AnimateProperty, true);
        var flowing = clock.Advancing;
        var speed = clock.Speed;
        noise.SetCurrentValue(NoiseBrush.FlowSpeedProperty, 3.0);
        var faster = clock.Speed;
        TreeLoop.Animations.Tick(0.5);
        var phase = TreeLoop.Animations.NoiseClock.Time - noise.PhaseOffset;
        noise.SetCurrentValue(NoiseBrush.AnimateProperty, false);
        TreeLoop.Animations.Tick(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(flowing, Is.True, "brought to life as an inspector does");
            Assert.That(speed, Is.EqualTo(2.0), "at the speed it was given");
            Assert.That(faster, Is.EqualTo(3.0), "a speed written while it flows reaches the clock");
            Assert.That(noise.FrozenPhase, Is.EqualTo(phase).Within(1e-9), "paused, it holds where it stood");
            Assert.That(clock.Advancing, Is.False, "paused, it lets the clock go");
        });
    }

    // An inspector edits a brush by putting a changed copy in its place: the noise must not stop or jump for that.
    [Test]
    public void ACopyPutInPlaceOfAFlowingNoise_FlowsOnFromTheSamePhase()
    {
        var clock = TreeLoop.Animations.NoiseClock;
        Assume.That(clock.Advancing, Is.False, "precondition: nothing else holds the clock");
        var element = Shown();
        var noise = new NoiseBrush { Animate = true, FlowSpeed = 2 };
        element.Background = noise;
        TreeLoop.Animations.Tick(0.5);

        var copy = (NoiseBrush)noise.Copy();
        element.Background = copy;
        TreeLoop.Animations.Tick(0.1);
        var flowing = clock.Advancing;
        var speed = clock.Speed;
        copy.Animate = false;
        TreeLoop.Animations.Tick(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(flowing, Is.True);
            Assert.That(speed, Is.EqualTo(2.0));
            Assert.That(copy.PhaseOffset, Is.EqualTo(noise.PhaseOffset), "the same phase");
            Assert.That(clock.Advancing, Is.False, "stopped, the copy lets the clock go");
        });
    }

    [Test]
    public void AnotherDrawingGivenToACopy_IsNotShownByTheBrushCopied()
    {
        var drawing = new Adamantium.UI.Core.Media.Drawings.DrawingGroup();
        var brush = new DrawingBrush(drawing);

        var copy = (DrawingBrush)brush.Copy();
        copy.Drawing = new Adamantium.UI.Core.Media.Drawings.DrawingGroup();

        Assert.That(((Adamantium.UI.Core.Media.Imaging.DrawingImage)brush.ContentSource).Drawing, Is.SameAs(drawing));
    }

    [Test]
    public void AFrozenBrush_RefusesAValueWrittenWithoutTheSetter()
    {
        var red = Brushes.Red;

        Assert.Multiple(() =>
        {
            Assert.That(() => red.SetCurrentValue(SolidColorBrush.ColorProperty, Colors.Blue),
                Throws.InvalidOperationException, "as an inspector writes it");
            Assert.That(() => red.Opacity = 0.5, Throws.InvalidOperationException, "nor through the setter");
            Assert.That(red.Color, Is.EqualTo(Colors.Red), "kept as it was");
        });
    }

    [Test]
    public void AFillRuleGivenInMarkup_ReachesThePathsGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        var path = new Adamantium.UI.Controls.Shapes.Path { Data = group };

        path.SetValue(nameof(Adamantium.UI.Controls.Shapes.Path.FillRule), FillRule.NonZero);

        Assert.That(group.FillRule, Is.EqualTo(FillRule.NonZero), "as markup writes it, by name");
    }

    [Test]
    public void AStyleBasedOnItself_IsRefused_HoweverWritten()
    {
        var style = new Adamantium.UI.Controls.Text.ParagraphStyle();
        var based = new Adamantium.UI.Controls.Text.ParagraphStyle { BasedOn = style };

        Assert.That(() => style.SetCurrentValue(Adamantium.UI.Controls.Text.ParagraphStyle.BasedOnProperty, based),
            Throws.ArgumentException);
    }

    [Test]
    public void AnimateWrittenWithoutTheSetter_SetsTheFractalMorphing_AtItsSpeed()
    {
        var clock = TreeLoop.Animations.FractalClock;
        Assume.That(clock.Advancing, Is.False, "precondition: nothing else holds the clock");
        var fractal = new FractalBrush();
        Shown().Background = fractal;

        fractal.SetCurrentValue(FractalBrush.MorphSpeedProperty, 2.0);
        fractal.SetCurrentValue(FractalBrush.AnimateProperty, true);
        var morphing = clock.Advancing;
        var speed = clock.Speed;
        fractal.SetCurrentValue(FractalBrush.AnimateProperty, false);
        TreeLoop.Animations.Tick(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(morphing, Is.True, "brought to life as an inspector does");
            Assert.That(speed, Is.EqualTo(2.0), "at the speed it was given");
            Assert.That(clock.Advancing, Is.False, "stopped, it lets the clock go");
        });
    }
}
