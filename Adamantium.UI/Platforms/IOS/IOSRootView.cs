using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The view that fills a window: bare under the status bar, below it lies what the window draws.</summary>
internal static unsafe class IOSRootView
{
    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumRootView", "UIView")
        .AddMethod("layoutSubviews", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnLayout, "v@:")
        .AddMethod("safeAreaInsetsDidChange",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnSafeAreaChanged, "v@:")
        .Register();

    /// <summary>A view of <paramref name="window"/>, owned by the caller.</summary>
    internal static IntPtr Create(IOSWindowWorker window, CGRect frame)
    {
        var view = UIView.Create(Class, frame);
        ObjCManagedObject.Attach(view, window);
        return view;
    }

    // Told while it is being made too, before it has a window.
    [UnmanagedCallersOnly]
    private static void OnLayout(IntPtr self, IntPtr selector) =>
        ObjCManagedObject.Get<IOSWindowWorker>(self)?.LayOut();

    [UnmanagedCallersOnly]
    private static void OnSafeAreaChanged(IntPtr self, IntPtr selector) => UIView.SetNeedsLayout(self);
}
