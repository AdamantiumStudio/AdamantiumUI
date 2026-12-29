using System;
using System.Collections.Generic;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.UI.GraphicsTests;

// One Vulkan instance and device for the whole assembly, as in an application; each test still gets its own render
// device, released in TearDown.
[SetUpFixture]
public class GpuFixture
{
    public static IMainGraphicsDevice Main { get; private set; }

    private static readonly List<IGraphicsDevice> PerTest = new();

    [OneTimeSetUp]
    public void CreateSharedDevice()
    {
        Main = CreateFactory().CreateMainDevice(Settings(), "TestApp", true);
    }

    /// <summary>The device factory of the platform, or of Metal with the run parameter <c>Backend=Metal</c>.</summary>
    private static IGraphicsDeviceFactory CreateFactory()
    {
        var builder = GraphicsDeviceFactory.Create();
        return (TestContext.Parameters.Get("Backend", "") == "Metal"
            ? builder.WithMetalBackend()
            : builder.WithPlatformBackends()).Build();
    }

    /// <summary>The default settings with the run parameter <c>DescriptorModel</c>, if given.</summary>
    public static GraphicsSettings Settings()
    {
        var settings = GraphicsSettings.CreateDefault();
        if (Enum.TryParse<DescriptorModel>(TestContext.Parameters.Get("DescriptorModel", ""), out var model))
        {
            settings.DescriptorModel = model;
        }

        return settings;
    }

    [OneTimeTearDown]
    public void DisposeSharedDevice()
    {
        ReleaseRenderDevices();
        Main?.Dispose();
        Main = null;
    }

    /// <summary>A render device for the current test, tracked so the fixture can release it however the test ends -
    /// including on a failed assertion, which throws before any cleanup line the test itself might carry.</summary>
    public static IGraphicsDevice CreateRenderDevice()
    {
        var device = Main.CreateRenderDevice();
        PerTest.Add(device);
        return device;
    }

    /// <summary>Called from each fixture's TearDown. RemoveDevice both unregisters and disposes, so the shared main
    /// device is not left holding a device the next test knows nothing about.</summary>
    public static void ReleaseRenderDevices()
    {
        if (Main == null) { PerTest.Clear(); return; }

        Main.WaitIdle();
        foreach (var device in PerTest) Main.RemoveDevice(device);
        PerTest.Clear();
    }
}
