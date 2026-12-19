using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.UI.Core.Graphics;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.Rendering;

public class ResourceFactory : IResourceFactory
{
    private readonly IGraphicsDeviceService _graphicsDeviceService;
    // Weakly by device: each window has one of its own, gone with it.
    private readonly ConditionalWeakTable<IGraphicsDevice, FontRenderer> _fontRenderers = new();

    public ResourceFactory(IGraphicsDeviceService graphicsDeviceService)
    {
        _graphicsDeviceService = graphicsDeviceService;
    }
    
    public uint MaxTextureDimension =>
        _graphicsDeviceService.ResourceLoaderDevice.Adapter.AdapterProperties.Limits.MaxImageDimension2D;

    public uint MaxTextureArrayLayers =>
        _graphicsDeviceService.ResourceLoaderDevice.Adapter.AdapterProperties.Limits.MaxImageArrayLayers;

    public ITexture CreateTexture(TextureDescription description, byte[] pixelData)
    {
        return _graphicsDeviceService.ResourceLoaderDevice.CreateTexture(description, pixelData);
    }

    public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers)
    {
        return _graphicsDeviceService.ResourceLoaderDevice.CreateTextureArray(description, layers);
    }

    public GrowingTextureArray CreateGrowingTextureArray(TextureDescription description, uint maxLayers)
    {
        return new GrowingTextureArray(_graphicsDeviceService.ResourceLoaderDevice, description, maxLayers);
    }

    public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor)
    {
        return _graphicsDeviceService.ResourceLoaderDevice.ImportSharedSurface(descriptor);
    }

    public IRenderTarget CreateRenderTarget(UInt32 width, 
        UInt32 height, 
        MSAALevel msaa, 
        SurfaceFormat format, 
        ImageLayout desiredLayout)
    {
        return _graphicsDeviceService.ResourceLoaderDevice.CreateRenderTarget(width, height, msaa, format, TextureUsage.CopyDestination,
            (TextureLayout)desiredLayout);
    }

    public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice)
    {
        // One FontRenderer per device, reused (rendering is sequential, so sharing is safe).
        return _fontRenderers.GetValue(graphicsDevice, static device => new FontRenderer(device));
    }
}