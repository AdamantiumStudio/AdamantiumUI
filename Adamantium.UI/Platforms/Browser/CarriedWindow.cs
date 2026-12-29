using System.Runtime.Versioning;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>A floating window carried by the mouse, which holds it at one point: <paramref name="grab"/> from its corner,
/// in physical pixels.</summary>
[SupportedOSPlatform("browser")]
internal sealed class CarriedWindow(BrowserWindowWorker window, Vector2<double> grab)
{
    public BrowserWindowWorker Window => window;

    public void Follow(PixelPoint pointer) => window.MoveTo(pointer.X - grab.X, pointer.Y - grab.Y);

    public void End() => window.EndMove();
}
