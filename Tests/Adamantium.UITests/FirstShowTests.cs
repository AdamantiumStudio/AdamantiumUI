using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A window is shown by the frames it waited for: several may ask before its thread answers the
/// first.</summary>
[TestFixture]
public class FirstShowTests
{
    [Test]
    public void SeveralFramesAskingToShowTheWindow_ShowItOnce()
    {
        var windowSystem = new QueuedWindowSystem();
        var window = new WaitingWindow { WindowSystem = windowSystem };

        WindowRendererBase.AskToShow(window);
        WindowRendererBase.AskToShow(window);
        WindowRendererBase.AskToShow(window);
        windowSystem.RunQueued();

        Assert.That(window.Shows, Is.EqualTo(1), "a second show brings a window opened maximized back to its size");
    }

    [Test]
    public void AWindowHiddenBeforeItsThreadAnswers_IsNotShown()
    {
        var windowSystem = new QueuedWindowSystem();
        var window = new WaitingWindow { WindowSystem = windowSystem };

        WindowRendererBase.AskToShow(window);
        window.StopWaiting();
        windowSystem.RunQueued();

        Assert.That(window.Shows, Is.Zero);
    }
}
