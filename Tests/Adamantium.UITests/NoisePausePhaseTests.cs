using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>The phase a noise brush flows at across a pause. The clock is the instance's, SHARED by its brushes, and keeps
/// advancing while ANY brush it draws animates, so these hold a second brush animating throughout - which is the case the
/// sandbox hits (a wall of animated swatches sits on the same tab as the one being paused).</summary>
[TestFixture]
public class NoisePausePhaseTests
{
    /// <summary>What the shader computes: animating rides the clock minus the brush's own offset, paused holds the frozen one.</summary>
    private static double ShaderPhase(NoiseBrush brush)
    {
        Assert.That(PatternBrushRecord.TryDescribe(brush, out var record), Is.True);
        if (!brush.Animate) return record.FrozenPhase;
        return TreeLoop.Animations.NoiseClock.Time - record.PhaseOffset;
    }

    // A flowing noise brush an element in the tests' instance paints with: that element holds the instance's clock.
    private static NoiseBrush Painted()
    {
        var element = new Border();
        new Rendering.TestRoot(10, 10).Add(element);
        var brush = new NoiseBrush { Animate = true };
        element.Background = brush;
        return brush;
    }

    [Test]
    public void PausedNoise_HoldsItsPhase_WhileTheSharedClockKeepsRunning()
    {
        var other = Painted();   // holds the clock alive
        var brush = Painted();

        TreeLoop.Animations.Tick(0.5);
        var running = ShaderPhase(brush);
        brush.Animate = false;

        // The frame it stops on is the frame it was showing - pausing must not jump the field either.
        Assert.That(ShaderPhase(brush), Is.EqualTo(running).Within(1e-9));

        TreeLoop.Animations.Tick(2.0);

        Assert.That(ShaderPhase(brush), Is.EqualTo(running).Within(1e-9));
        other.Animate = false;
    }

    [Test]
    public void ResumingNoise_ContinuesFromWhereItStopped_NotFromTheSharedClock()
    {
        var other = Painted();
        var brush = Painted();

        TreeLoop.Animations.Tick(0.5);
        brush.Animate = false;
        var stopped = ShaderPhase(brush);

        TreeLoop.Animations.Tick(2.0);   // the pause the shared clock runs straight through
        brush.Animate = true;

        Assert.That(ShaderPhase(brush), Is.EqualTo(stopped).Within(1e-9));
        other.Animate = false;
    }

    [Test]
    public void RepeatedPauses_DoNotAccumulateDrift()
    {
        var other = Painted();
        var brush = Painted();

        TreeLoop.Animations.Tick(0.25);
        var flowed = 0.25;

        for (var i = 0; i < 4; i++)
        {
            brush.Animate = false;
            TreeLoop.Animations.Tick(1.0);   // pause: must not add to the brush's own phase
            brush.Animate = true;
            TreeLoop.Animations.Tick(0.25);  // running: must
            flowed += 0.25;
        }

        Assert.That(ShaderPhase(brush), Is.EqualTo(flowed).Within(1e-9));
        other.Animate = false;
    }

    [Test]
    public void RunningNoise_StillAdvances()
    {
        var brush = Painted();

        var before = ShaderPhase(brush);
        TreeLoop.Animations.Tick(0.5);

        Assert.That(ShaderPhase(brush), Is.EqualTo(before + 0.5).Within(1e-9));
        brush.Animate = false;
    }
}
