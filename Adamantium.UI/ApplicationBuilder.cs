using System;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Platforms.Browser;
using Adamantium.UI.Platforms.IOS;
using Adamantium.UI.Platforms.Linux;
using Adamantium.UI.Platforms.MacOS;
using Adamantium.UI.Platforms.Windows;

namespace Adamantium.UI;

public static class ApplicationBuilder
{
    /// <summary>Registers the device factory of the configured back ends, then the platform.</summary>
    public static void Build(IDependencyContainer container, Action<GraphicsDeviceFactoryBuilder> configureBackends)
    {
        ArgumentNullException.ThrowIfNull(configureBackends);
        var graphics = GraphicsDeviceFactory.Create();
        configureBackends(graphics);
        container.RegisterSingleton<IGraphicsDeviceFactory>(graphics.Build());
        switch (Configuration.Platform)
        {
            case Platform.Windows:
                WindowsPlatform.Initialize(container);
                break;
            case Platform.OSX:
                MacOSPlatform.Initialize(container);
                break;
            case Platform.Linux:
                LinuxPlatform.Initialize(container);
                break;
            case Platform.Browser when OperatingSystem.IsBrowser():
                BrowserPlatform.Initialize(container);
                break;
            case Platform.IOS when OperatingSystem.IsIOS():
                IOSPlatform.Initialize(container);
                break;
        }
    }
}