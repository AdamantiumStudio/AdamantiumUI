using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Multiverse;

namespace Adamantium.UI3D.Tests;

/// <summary>A universe that runs no frames: its watcher counts the frames it is asked for.</summary>
internal sealed class QuietUniverse : IUniverse
{
    public QuietUniverse()
    {
        Satellites = new Satellites();
        Container = new AdamantiumDependencyContainer();
        EntityWorld = new EntityWorld(Container, Satellites);
        Satellites.Add<IUniverseWatcher>(Frames);
    }

    /// <summary>The universe's watcher.</summary>
    public CountingWatcher Frames { get; } = new();

    public EntityWorld EntityWorld { get; }

    public Satellites Satellites { get; }

    public IDependencyContainer Container { get; }

    public IReadOnlyList<UniverseOutput> Outputs => [];

    public UniverseOutput MainOutput => null;

    public AssetService Assets => null;

    public IGraphicsDeviceService GraphicsDeviceService => null;

    public IAssetService CreateAssetService() => new AssetService(Container, Satellites);

    public bool IsSimulationPaused { get; set; }

    public bool IsFixedTimeStep { get; set; }

    public double TimeStep => 0;

    public uint DesiredFPS { get; set; }

    public float Fps => 0;

    public float RenderFps => 0;

    public double DrawTimeMs => 0;

    public double GpuTimeMs => 0;

    public ShutDownMode ShutDownMode { get; set; }

    public UniverseMode Mode => UniverseMode.Slave;

    public string Title { get; set; }

    public bool IsRunning => false;

    public bool IsInitialized => true;

    public bool IsPaused => false;

    public bool RunsOwnLoop => false;

    public FrameMode FrameMode { get; set; }

    public uint FrameLimit { get; set; }

    public void InitializeUniverse()
    {
    }

    public void Submit()
    {
    }

    public void StartHostedLoop()
    {
    }

    public void SuspendHostedLoop()
    {
    }

    public void ResumeHostedLoop()
    {
    }

    public void Invalidate()
    {
    }

    public void Invalidate(UniverseOutput output)
    {
    }

    public void Post(Action action) => action();

    public UniverseOutput CreateOutputFromContext(object context) => throw new NotSupportedException();

    public void RemoveWindowByContext(object context) => throw new NotSupportedException();

    public bool DrawAtBreakpoint(bool atBreakpointOrStep) => false;

    public void Run()
    {
    }

    public void Run(object context)
    {
    }

    public void RunOnce(AppTime time)
    {
    }

    public void ShutDown()
    {
    }

    public void Pause()
    {
    }

    public void Resume()
    {
    }

    public event EventHandler OutputsSettled { add { } remove { } }

    public event EventHandler Initialized { add { } remove { } }

    public event EventHandler FrameFinished { add { } remove { } }

    public event EventHandler<Exception> FrameFailed { add { } remove { } }

    public event EventHandler<EventArgs> Started { add { } remove { } }

    public event EventHandler<EventArgs> ShuttingDown { add { } remove { } }

    public event EventHandler<EventArgs> Stopped { add { } remove { } }

    public event EventHandler Paused { add { } remove { } }

    public event EventHandler Resumed { add { } remove { } }

    public event EventHandler<EventArgs> ContentLoading { add { } remove { } }

    public event EventHandler<EventArgs> ContentUnloading { add { } remove { } }
}
