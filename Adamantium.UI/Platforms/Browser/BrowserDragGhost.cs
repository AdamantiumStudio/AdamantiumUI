using System;
using System.Runtime.Versioning;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>What a drag carries, shown on the page over everything in it.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserDragGhost : IDragGhost
{
    private const double UsualDpi = 96;

    public uint Dpi => (uint)Math.Round(UsualDpi * BrowserPage.GetScale());

    public event Action<uint> DpiChanged
    {
        add { }
        remove { }
    }

    public void Show(byte[] premultipliedBgra, int width, int height, int screenX, int screenY) =>
        BrowserPage.ShowGhost(premultipliedBgra, width, height, screenX, screenY);

    public void Move(int screenX, int screenY) => BrowserPage.MoveGhost(screenX, screenY);

    public void Hide() => BrowserPage.HideGhost();

    public void Dispose() => Hide();
}
