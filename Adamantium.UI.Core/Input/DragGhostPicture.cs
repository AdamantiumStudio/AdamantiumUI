namespace Adamantium.UI.Core.Input;

/// <summary>A drag's ghost as it was baked: premultiplied BGRA pixels, top-down, at the device scale it was baked at - so a
/// drag carried on elsewhere keeps the picture it started with.</summary>
public sealed class DragGhostPicture(byte[] premultipliedBgra, int width, int height, double scale)
{
    public byte[] PremultipliedBgra => premultipliedBgra;

    public int Width => width;

    public int Height => height;

    /// <summary>Device pixels per point the pixels were baked at.</summary>
    public double Scale => scale;
}
