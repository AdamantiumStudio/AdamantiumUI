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
        var frames = new CountingWatcher();
        var ui = new UniverseUI { StartupThemeName = "Fluent", StartupThemeVariant = ThemeVariant.Dark };
        ui.UseUniverseWatcher(frames);
        ui.BeginFrame();
        ui.EndFrame();
        var before = frames.Asked;

        // From the window's thread, as the sandbox's chooser does: posted to the instance's loop.
        await Task.Run(() => ui.ThemeManager.SetVariant(ThemeVariant.Light));

        Assert.That(frames.Asked, Is.GreaterThan(before));
    }
}
