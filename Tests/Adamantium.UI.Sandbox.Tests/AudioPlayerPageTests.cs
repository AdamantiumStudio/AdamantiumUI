using Adamantium.UI.Sandbox.ViewModels;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The audio page's player, which outlives its view: closed when its tab is closed, its list stays.</summary>
[TestFixture]
public class AudioPlayerPageTests
{
    [Test]
    public void ItsTabClosed_TheDeviceIsLetGo_AndTheListStays()
    {
        var page = new AudioPlayerViewModel(new NoRadioDirectory());
        try
        {
            var player = page.Player;
            Assume.That(player.Playback, Is.Not.Null, "this system has no device output");

            page.OnTabClosed();

            Assert.That(page.Player, Is.SameAs(player));
            Assert.That(player.Playback, Is.Null);
            Assert.That(player.Tracks, Is.SameAs(page.Tracks).And.Not.Empty);
        }
        finally
        {
            page.Dispose();
        }
    }
}
