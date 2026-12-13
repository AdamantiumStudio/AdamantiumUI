using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A universe drawing on demand draws its scene controls' animations: one settling has the next frame; a caret
/// blinking alone wakes it at its step, not every frame, and that step is ticked whole, not as a stall.</summary>
[TestFixture]
public class UniverseUIAnimationFramesTests
{
    [Test]
    public void ASettlingAnimation_AsksForTheNextFrame()
    {
        var universe = new QuietUniverse();
        var ui = new UniverseUI();
        ui.RunIn(universe);
        ui.BeginFrame();
        ui.EndFrame();
        var before = universe.Frames.Asked;

        ui.BeginFrame();
        ui.UIContext.Animations.AddTicker(_ => false);
        ui.EndFrame();

        Assert.That(universe.Frames.Asked, Is.GreaterThan(before));
    }

    [Test]
    public async Task ATickerWithAStep_WakesTheUniverseAtItsStep_AndIsTickedThatStep()
    {
        var universe = new QuietUniverse();
        var ui = new UniverseUI();
        ui.RunIn(universe);
        ui.BeginFrame();
        ui.EndFrame();
        var ticked = 0.0;
        ui.BeginFrame();
        ui.UIContext.Animations.AddEndlessTicker(delta =>
        {
            ticked = delta;
            return false;
        }, 0.15);
        ui.EndFrame();
        var atOnce = universe.Frames.Asked;

        await Task.Delay(400);
        var afterTheStep = universe.Frames.Asked;
        ui.BeginFrame();
        ui.EndFrame();

        Assert.Multiple(() =>
        {
            Assert.That(afterTheStep, Is.GreaterThan(atOnce), "woken at its step");
            Assert.That(ticked, Is.GreaterThan(0.1), "ticked the time since, not a stall's sliver");
        });
    }

    [Test]
    public void ATickerWithNoStep_AsksForEveryFrame()
    {
        var universe = new QuietUniverse();
        var ui = new UniverseUI();
        ui.RunIn(universe);
        ui.BeginFrame();
        ui.EndFrame();
        var before = universe.Frames.Asked;

        ui.BeginFrame();
        ui.UIContext.Animations.AddEndlessTicker(_ => false);
        ui.EndFrame();

        Assert.That(universe.Frames.Asked, Is.GreaterThan(before));
    }
}
