using Adamantium.Core.Events;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Extensions;
using Adamantium.UI.Universes;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A universe in a panel is drawn in the monitor's own pixels, not in those of a desktop drawn larger than the
/// monitor and shrunk to it.</summary>
[TestFixture]
public class UniverseMonitorPixelsTests
{
    [TestCase(1, 600, 400)]
    [TestCase(0.75, 450, 300)]
    public void AUniverse_IsDrawnInTheMonitorsPixels(double pixelRatio, int width, int height)
    {
        var output = Output(pixelRatio, out _);

        Assert.That((output.Width, output.Height), Is.EqualTo(((uint)width, (uint)height)));
        Assert.That(output.PixelsPerPoint, Is.EqualTo((float)(2 * pixelRatio)));
    }

    [Test]
    public void TheMonitorsModeChanged_TheUniverseFollowsIt()
    {
        var output = Output(1, out var window);
        window.DisplayPixelRatio = 0.75;

        Assert.That(output.PixelsPerPoint, Is.EqualTo(1.5f));
        Assert.That(output.ResizeRequested, Is.True);
    }

    [Test]
    public void APanelsResolutionScale_IsOnTopOfTheMonitorsPixels()
    {
        var output = Output(0.75, out var window);
        ((RenderTargetPanel)window.Content).ResolutionScale = 2;

        Assert.That(output.PixelsPerPoint, Is.EqualTo(3f));
        Assert.That(output.ResizeRequested, Is.True);
    }

    [TestCase(0.5, 600u, 2f)]
    [TestCase(1, 600u, 2f)]
    [TestCase(2, 1200u, 4f)]
    public void AFrameDrawnInFewerPixels_IsShownInAllOfThePanels(double resolution, uint width, float pixelsPerPoint)
    {
        var output = Output(1, out var window);
        ((RenderTargetPanel)window.Content).ResolutionScale = resolution;
        output.ApplyRequestedSize();

        var shown = output.DisplaySize;

        Assert.That(shown.Width, Is.EqualTo(width));
        Assert.That(shown.PixelsPerPoint, Is.EqualTo(pixelsPerPoint));
    }

    [TestCase(0, 0.1)]
    [TestCase(100, 4)]
    [TestCase(double.NaN, 1)]
    public void AResolutionScale_OutOfReach_IsBroughtIn(double asked, double taken)
    {
        var panel = new RenderTargetPanel { ResolutionScale = asked };

        Assert.That(panel.ResolutionScale, Is.EqualTo(taken));
    }

    [Test]
    public void AFrame_FitsTheLargestTexture_ByThePanelsLongerSide()
    {
        Output(1, out var window);
        var panel = (RenderTargetPanel)window.Content;

        Assert.That(panel.MostPixelsPerUnit(1200), Is.EqualTo(4));
        Assert.That(new RenderTargetPanel().MostPixelsPerUnit(1200), Is.EqualTo(double.PositiveInfinity));
    }

    private static RenderTargetUniverseOutput Output(double pixelRatio, out Window window)
    {
        var panel = new RenderTargetPanel { Width = 300, Height = 200 };
        window = new Window
        {
            Width = 800, Height = 600, Content = panel, DpiScale = new Vector2<double>(2, 2),
            DisplayPixelRatio = pixelRatio
        };
        WindowExtension.UpdateTree(window);
        return new RenderTargetUniverseOutput(new EventAggregator(), new OutputContext(panel));
    }
}
