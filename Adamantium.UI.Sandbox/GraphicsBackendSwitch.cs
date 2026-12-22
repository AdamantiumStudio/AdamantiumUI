using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Metal;
using Adamantium.Multiverse;

namespace Adamantium.UI.Sandbox;

/// <summary>The graphics back end the sandbox draws with, kept in its data folder for the next start.</summary>
public static class GraphicsBackendSwitch
{
    private static string FilePath => Path.Combine(ApplicationData.Folder, "graphics-backend.txt");

    /// <summary>Has <paramref name="graphics"/> draw with <paramref name="backend"/>, or with what the platform has where
    /// that does not run.</summary>
    public static GraphicsDeviceFactoryBuilder WithSelectedBackend(this GraphicsDeviceFactoryBuilder graphics,
        GraphicsBackendKind backend)
    {
        if (backend == GraphicsBackendKind.Metal)
        {
            graphics.WithMetalBackend();
        }

        return graphics.WithPlatformBackends();
    }

    /// <summary>The back ends this machine has; Metal answers for itself.</summary>
    public static IReadOnlyList<GraphicsBackendKind> FindAvailable()
    {
        IGraphicsBackend metal = new MetalBackend();
        return metal.RunsOnThisPlatform
            ? [GraphicsBackendKind.Vulkan, GraphicsBackendKind.Metal]
            : [GraphicsBackendKind.Vulkan];
    }

    public static GraphicsBackendKind Read()
    {
        try
        {
            return File.Exists(FilePath)
                   && Enum.TryParse<GraphicsBackendKind>(File.ReadAllText(FilePath).Trim(), out var backend)
                   && FindAvailable().Contains(backend)
                ? backend
                : GraphicsBackendKind.Vulkan;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Logger.Warning(e, "The choice of graphics back end cannot be read: the sandbox starts on Vulkan");
            return GraphicsBackendKind.Vulkan;
        }
    }

    public static void Write(GraphicsBackendKind backend)
    {
        try
        {
            Directory.CreateDirectory(ApplicationData.Folder);
            File.WriteAllText(FilePath, backend.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Logger.Warning(e, "The choice of graphics back end cannot be kept for the next start");
        }
    }
}
