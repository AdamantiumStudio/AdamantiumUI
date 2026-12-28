using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>A clear window as large as its scene, over all others, for a sheet of the system's to come up in: one of
/// the application's own may be too small for it. Main thread.</summary>
internal sealed class IOSSheetWindow
{
    private IntPtr _handle;

    internal IOSSheetWindow(IOSScene scene)
    {
        Scene = scene;
        _handle = UIWindow.Create(scene.Handle);
        var view = UIView.Create(ObjCRuntime.GetClass("UIView"), new CGRect(0, 0, scene.Size.Width, scene.Size.Height));
        UIWindow.SetContent(_handle, view);
        NSObject.Release(view);
        UIWindow.SetLevel(_handle, UIWindow.AlertLevel);
        UIWindow.MakeKeyAndVisible(_handle);
    }

    /// <summary>The scene the window is in.</summary>
    internal IOSScene Scene { get; }

    /// <summary>The UIViewController a sheet comes up over; zero once the window is closed.</summary>
    internal IntPtr Controller => _handle == IntPtr.Zero ? IntPtr.Zero : UIWindow.ControllerOf(_handle);

    internal void TakeKeyboard() => UIWindow.MakeKey(_handle);

    /// <summary>Lets the windows under it be used from now on, while its sheet slides out.</summary>
    internal void PassTouches() => UIView.SetIgnoresTouches(_handle, true);

    internal void Close()
    {
        if (_handle == IntPtr.Zero)
        {
            return;
        }

        UIWindow.SetHidden(_handle, true);
        UIWindow.SetScene(_handle, IntPtr.Zero);
        NSObject.Release(_handle);
        _handle = IntPtr.Zero;
    }
}
