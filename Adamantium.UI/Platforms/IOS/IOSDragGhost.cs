using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.QuartzCore;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The ghost of a drag: a small window over the application's own that lets the fingers through, its layer
/// showing the ghost's pixels.</summary>
internal sealed class IOSDragGhost(IOSPlatform platform) : IDragGhost
{
    private const double UsualDpi = 96;

    private IntPtr _window;
    private CGSize _size;

    public uint Dpi => (uint)Math.Round(UsualDpi * platform.Scale);

    public event Action<uint> DpiChanged
    {
        add { }
        remove { }
    }

    public void Show(byte[] premultipliedBgra, int width, int height, int screenX, int screenY)
    {
        var pixels = (byte[])premultipliedBgra.Clone();
        platform.RunOnMainThread(() =>
        {
            if (_window == IntPtr.Zero)
            {
                _window = UIWindow.Create(platform.Scene);
                UIWindow.SetLevel(_window, UIWindow.AlertLevel);
                UIView.SetIgnoresTouches(_window, true);
            }

            var scale = platform.Scale;
            _size = new CGSize(width / scale, height / scale);
            var layer = UIView.LayerOf(_window);
            var image = CGImage.FromPremultipliedBgra(pixels, width, height);
            CALayer.SetContents(layer, image);
            CALayer.SetContentsScale(layer, scale);
            CoreGraphicsInterop.Release(image);
            Place(screenX, screenY);
            UIWindow.SetHidden(_window, false);
        });
    }

    public void Move(int screenX, int screenY) => platform.RunOnMainThread(() =>
    {
        if (_window != IntPtr.Zero)
        {
            Place(screenX, screenY);
        }
    });

    // Let go, not hidden alone: the next drag may be in another scene.
    public void Hide() => platform.RunOnMainThread(() =>
    {
        if (_window == IntPtr.Zero)
        {
            return;
        }

        UIWindow.SetHidden(_window, true);
        UIWindow.SetScene(_window, IntPtr.Zero);
        NSObject.Release(_window);
        _window = IntPtr.Zero;
    });

    public void Dispose() => Hide();

    private void Place(int screenX, int screenY)
    {
        var scale = platform.Scale;
        UIView.SetFrame(_window, new CGRect(screenX / scale, screenY / scale, _size.Width, _size.Height));
    }
}
