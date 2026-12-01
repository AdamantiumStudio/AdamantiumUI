using Adamantium.UI.Sandbox.ViewModels;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>The audio page's playback, which outlives its view: let go when its tab is closed.</summary>
[TestFixture]
public class AudioPlayerPageTests
{
    [Test]
    public void ItsTabClosed_ThePlaybackIsLetGo_AndMadeAnewWhenShownAgain()
    {
        var page = new AudioPlayerViewModel(new NoRadioDirectory());
        try
        {
            var first = page.Playback;
            Assume.That(first, Is.Not.Null, "this system has no device output");

            page.OnTabClosed();

            Assert.That(page.Playback, Is.Not.Null.And.Not.SameAs(first));
        }
        finally
        {
            page.Dispose();
        }
    }
}
