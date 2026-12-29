using System.Threading;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Input;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UI.GraphicsTests;

/// <summary>Pictures of controls taken off screen go on being made after the devices are made again.</summary>
[TestFixture]
public class VisualRendererDeviceChangeTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void APictureIsMade_OnADeviceMadeAfterTheChange()
    {
        var devices = new SharedDeviceService();
        using var renderer = new VisualRenderer(devices, new ResourceFactory(devices));

        Assert.That(renderer.Render(Plate(), new Size<double>(8, 8)), Is.Not.Null);
        var device = devices.GraphicsDevices[^1];
        devices.RemakeDevices();

        Assert.That(renderer.Render(Plate(), new Size<double>(8, 8)), Is.Not.Null);
        Assert.That(devices.GraphicsDevices[^1], Is.Not.SameAs(device));
    }

    // Whoever asked waits for an answer: a picture recorded before the change is drawn while its device is still there.
    [Test]
    public void APictureAskedForBeforeTheChange_IsAnswered()
    {
        var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
        var threadsOwn = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context.SynchronizationContext);
        try
        {
            var devices = new SharedDeviceService();
            using var renderer = new VisualRenderer(devices, new ResourceFactory(devices));
            ImageSource answer = null;
            renderer.RequestRender(Plate(), new Size<double>(8, 8), 1.0, Colors.Transparent, image => answer = image);
            renderer.RecordPendingSnapshots();
            Assert.That(renderer.HasPendingDraws, Is.True, "precondition: recorded, not yet drawn");

            devices.RemakeDevices();
            context.Dispatcher.Drain();

            Assert.That(answer, Is.Not.Null);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(threadsOwn);
        }
    }

    private static Border Plate() => new() { Width = 8, Height = 8, Background = Brushes.Red };
}
