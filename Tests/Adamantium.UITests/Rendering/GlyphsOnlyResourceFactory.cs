using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.UI.Core.Graphics;
using Adamantium.Vulkan.Core;

namespace Adamantium.UITests.Rendering;

/// <summary>Resources for a render test that draws shapes and text only: no textures, no render targets.</summary>
internal sealed class GlyphsOnlyResourceFactory : IResourceFactory
{
    public uint MaxTextureDimension => uint.MaxValue;
    public uint MaxTextureArrayLayers => uint.MaxValue;
    private FontRenderer _fontRenderer;
    public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
    public ITexture CreateTextureArray(TextureDescription description, System.Collections.Generic.IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
    public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
    public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, TextureLayout desiredLayout) => throw new NotSupportedException();
    public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice) => _fontRenderer ??= new FontRenderer(graphicsDevice);
}
