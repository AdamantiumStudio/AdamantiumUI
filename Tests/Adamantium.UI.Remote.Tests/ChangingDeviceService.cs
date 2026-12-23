using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;

namespace Adamantium.UI.Remote.Tests;

/// <summary>A device service with no device, for a test to say that the main device was made again.</summary>
internal sealed class ChangingDeviceService : IGraphicsDeviceService
{
    public bool IsInDebugMode { get; set; }

    public IGraphicsDeviceFactory GraphicsDeviceFactory { get; set; }

    public bool IsReady => false;

    public bool DeviceUpdateNeeded { get; set; }

    public IMainGraphicsDevice MainGraphicsDevice => null;

    public IGraphicsDevice ResourceLoaderDevice => null;

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices => [];

    public event EventHandler<EventArgs> DeviceCreated { add { } remove { } }

    public event EventHandler<EventArgs> DeviceChangeBegin;

    public event EventHandler<EventArgs> DeviceChangeEnd;

    public event EventHandler<EventArgs> DeviceLost { add { } remove { } }

    public event EventHandler<EventArgs> DeviceDisposing { add { } remove { } }

    /// <summary>Whether anything still waits to hear that the device was made again.</summary>
    public bool IsWatched => DeviceChangeEnd != null;

    public void ChangeDevice()
    {
        DeviceChangeBegin?.Invoke(this, EventArgs.Empty);
        DeviceChangeEnd?.Invoke(this, EventArgs.Empty);
    }

    public void CreateMainDevice(string name)
    {
    }

    public IGraphicsDevice CreateRenderDevice() => null;

    public void ChangeOrCreateMainDevice(string name, bool forceUpdate)
    {
    }

    public void RaiseFrameFinished()
    {
    }
}
