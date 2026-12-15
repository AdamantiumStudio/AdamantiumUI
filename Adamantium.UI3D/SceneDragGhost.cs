using SurfaceFormat = Adamantium.Imaging.SurfaceFormat;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;

namespace Adamantium.UI3D;

/// <summary>The ghost of a drag on the scene's plates: its picture on a plate of its own, facing the camera at the
/// nearest depth, over every other and past the pointer's reach. Its points are the overlay's pixels.</summary>
internal sealed class SceneDragGhost : IDragGhost
{
    private readonly SceneOverlay _overlay;
    private UIRoot3D _plate;

    public SceneDragGhost(SceneOverlay overlay)
    {
        _overlay = overlay;
    }

    public void Show(byte[] premultipliedBgra, int width, int height, int screenX, int screenY)
    {
        var density = 1 / _overlay.RenderScale;
        var picture = new BitmapSource((uint)width, (uint)height, density, density, SurfaceFormat.B8G8R8A8.UNorm,
            premultipliedBgra);
        if (_plate == null)
        {
            _plate = new UIRoot3D { IsHitTestVisible = false, ZIndex = int.MaxValue };
            _overlay.Children.Add(_plate);
        }

        _plate.Content = new Image
        {
            Source = picture, Stretch = Stretch.Fill, Width = width * density, Height = height * density
        };
        Move(screenX, screenY);
    }

    public void Move(int screenX, int screenY)
    {
        if (_plate == null)
        {
            return;
        }

        var corner = _overlay.PointToClient(new PixelPoint(screenX, screenY));
        _plate.StandAt(corner.X, corner.Y, ControlProcessor.NearestDepthIn(_overlay.GetProjectionMatrix()),
            Matrix4x4<double>.Identity);
    }

    public void Hide()
    {
        if (_plate == null)
        {
            return;
        }

        _overlay.Children.Remove(_plate);
        _plate.Content = null;
        _plate = null;
    }

    public uint Dpi => (uint)Math.Round(96 * _overlay.RenderScale);

    // The overlay's scale is its camera's, which the drag reads at its start: nothing to tell.
    public event Action<uint> DpiChanged
    {
        add { }
        remove { }
    }

    public void Dispose() => Hide();
}
