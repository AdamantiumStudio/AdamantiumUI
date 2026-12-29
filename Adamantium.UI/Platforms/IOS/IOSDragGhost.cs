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
    private double _scale;
    private CGSize _size;

    /// <summary>Of the scene the user drags in: UIKit carries nothing of the application's into another.</summary>
    public uint Dpi => (uint)Math.Round(UsualDpi * platform.ActiveScene.Scale);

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
                var scene = platform.ActiveScene;
                _window = UIWindow.Create(scene.Handle);
                _scale = scene.Scale;
                UIWindow.SetLevel(_window, UIWindow.AlertLevel);
                UIView.SetIgnoresTouches(_window, true);
            }

            _size = new CGSize(width / _scale, height / _scale);
            var layer = UIView.LayerOf(_window);
            var image = CGImage.FromPremultipliedBgra(pixels, width, height);
            CALayer.SetContents(layer, image);
            CALayer.SetContentsScale(layer, _scale);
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

    private void Place(int screenX, int screenY) =>
        UIView.SetFrame(_window, new CGRect(screenX / _scale, screenY / _scale, _size.Width, _size.Height));
}
