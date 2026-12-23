using Adamantium.Graphics.Core;

namespace Adamantium.UI.WebView.Cef;

/// <summary>A frame's texture as Chromium hands it to OnAcceleratedPaint, valid only within the call: a D3D11 texture's
/// NT handle on Windows, an IOSurface on macOS, the planes of a DMA-BUF and their layout on Linux.</summary>
internal readonly ref struct ChromiumTexture
{
    public ChromiumTexture(IntPtr handle, int width, int height)
    {
        Handle = handle;
        Width = width;
        Height = height;
    }

    public ChromiumTexture(ReadOnlySpan<DmaBufPlane> planes, ulong modifier, int width, int height)
    {
        Planes = planes;
        Modifier = modifier;
        Width = width;
        Height = height;
    }

    /// <summary>The D3D11 texture's NT handle, or the IOSurface; zero for a DMA-BUF.</summary>
    public IntPtr Handle { get; }

    /// <summary>The DMA-BUF's planes; none for the others.</summary>
    public ReadOnlySpan<DmaBufPlane> Planes { get; }

    /// <summary>The DRM format modifier the DMA-BUF's planes are laid out by.</summary>
    public ulong Modifier { get; }

    public int Width { get; }

    public int Height { get; }
}
