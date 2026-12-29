using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;

namespace Adamantium.UI.GraphicsTests;

/// <summary>The graphics service of a universe under test: the assembly's one main device, never made again.</summary>
public class SharedDeviceService : IGraphicsDeviceService
{
    public bool IsInDebugMode { get; set; }

    public IGraphicsDeviceFactory GraphicsDeviceFactory { get; set; }

    public bool IsReady => GpuFixture.Main != null;

    public bool DeviceUpdateNeeded { get; set; }

    public IMainGraphicsDevice MainGraphicsDevice => GpuFixture.Main;

    public IGraphicsDevice ResourceLoaderDevice => GpuFixture.Main.ResourceLoaderDevice;

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices => GpuFixture.Main.GraphicsDevices;

    public void CreateMainDevice(string name)
    {
    }

    public IGraphicsDevice CreateRenderDevice()
    {
        return GpuFixture.Main.CreateRenderDevice();
    }

    public void ChangeOrCreateMainDevice(string name, bool forceUpdate)
    {
    }

    public void RaiseFrameFinished()
    {
    }

    /// <summary>Tells everyone what a service that made its main device again tells: the render devices are made anew,
    /// on the one main device.</summary>
    public void RemakeDevices()
    {
        MainGraphicsDevice.WaitIdle();
        DeviceChangeBegin?.Invoke(this, EventArgs.Empty);
        DeviceChangeEnd?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler<EventArgs> DeviceCreated { add { } remove { } }

    public event EventHandler<EventArgs> DeviceChangeBegin;

    public event EventHandler<EventArgs> DeviceChangeEnd;

    public event EventHandler<EventArgs> DeviceLost { add { } remove { } }

    public event EventHandler<EventArgs> DeviceDisposing { add { } remove { } }
}
