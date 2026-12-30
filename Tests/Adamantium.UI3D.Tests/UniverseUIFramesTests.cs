using System.Threading.Tasks;
using Adamantium.UI.Core.Resources;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A universe drawing on demand sleeps until asked: what the scene's UI is told from elsewhere - a variant chosen
/// in the window - asks it for the frame that does it.</summary>
[TestFixture]
public class UniverseUIFramesTests
{
    [Test]
    public async Task AVariantChosenElsewhere_AsksTheUniverseForAFrame()
    {
        var universe = new QuietUniverse();
        var frames = universe.Frames;
        var ui = new UniverseUI { StartupThemeName = "Fluent", StartupThemeVariant = ThemeVariant.Dark };
        ui.RunIn(universe);
        ui.BeginFrame();
        ui.EndFrame();
        var before = frames.Asked;

        // From the window's thread, as the sandbox's selector does: posted to the instance's loop.
        await Task.Run(() => ui.ThemeManager.SetVariant(ThemeVariant.Light));

        Assert.That(frames.Asked, Is.GreaterThan(before));
    }

    // Work raised on the universe's own thread inside a frame asks it for nothing - that frame draws it - and must not
    // hold back what comes from the window's thread after: a language chosen there.
    [Test]
    public async Task WorkFromElsewhere_AfterAFrameThatWokeItself_AsksTheUniverseForAFrame()
    {
        var universe = new QuietUniverse();
        var frames = universe.Frames;
        var ui = new UniverseUI();
        ui.RunIn(universe);
        ui.BeginFrame();
        ui.Dispatcher.Post(() => { });
        ui.EndFrame();
        var before = frames.Asked;

        await Task.Run(() => ui.Dispatcher.Post(() => { }));

        Assert.That(frames.Asked, Is.GreaterThan(before));
    }

    // Work run between frames that posts again - an accessibility client's question answered - asks for the frame that
    // runs it, and what comes from the window's thread after still asks for its own.
    [Test]
    public async Task WorkPostedBetweenFrames_AsksForTheFrameThatRunsIt()
    {
        var universe = new QuietUniverse();
        var frames = universe.Frames;
        var ui = new UniverseUI();
        ui.RunIn(universe);
        ui.BeginFrame();
        var ran = false;
        ui.Dispatcher.PostBetweenFrames(() => ui.Dispatcher.Post(() => ran = true));
        var before = frames.Asked;
        ui.EndFrame();
        var askedByTheEnd = frames.Asked;
        ui.BeginFrame();
        ui.EndFrame();
        var afterTheNext = frames.Asked;

        await Task.Run(() => ui.Dispatcher.Post(() => { }));

        Assert.Multiple(() =>
        {
            Assert.That(askedByTheEnd, Is.GreaterThan(before), "the work posted between frames asked for its frame");
            Assert.That(ran, Is.True, "and ran in it");
            Assert.That(frames.Asked, Is.GreaterThan(afterTheNext), "the window's work still asks");
        });
    }
}
