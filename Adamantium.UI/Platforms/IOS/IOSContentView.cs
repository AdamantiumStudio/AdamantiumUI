using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Platforms.IOS.Accessibility;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The view a window is drawn into, its layer a CAMetalLayer; the fingers and the pointer on it, the keys
/// pressed and the drags are handed to the window.</summary>
internal static unsafe class IOSContentView
{
    private static readonly IntPtr MetalLayerClass = ObjCFrameworks.GetClass("CAMetalLayer");

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumContentView", "UIView")
        .AddClassMethod("layerClass", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetLayerClass, "#@:")
        .AddPresses()
        .AddGestures()
        .AddDrags()
        .AddAccessibility()
        .AddMethod(UIPointerInteraction.StyleMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&GetPointerStyle, "@@:@@")
        .AddMethod("touchesBegan:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnTouchesBegan, "v@:@@")
        .AddMethod("touchesMoved:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnTouchesMoved, "v@:@@")
        .AddMethod("touchesEnded:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnTouchesEnded, "v@:@@")
        .AddMethod("touchesCancelled:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnTouchesCanceled, "v@:@@")
        .Register();

    /// <summary>A view of <paramref name="window"/>, owned by the caller.</summary>
    internal static IntPtr Create(IOSWindowWorker window, CGRect frame)
    {
        var view = UIView.Create(Class, frame);
        ObjCManagedObject.Attach(view, window);
        UIView.TakeManyTouches(view);
        IOSGestureMethods.Follow(view);
        IOSDragMethods.Follow(view);
        return view;
    }

    private static void HandTouches(IntPtr view, IntPtr touches, IntPtr uiEvent, RawPointerEventType type)
    {
        // UIKit may still tell of touches as their window closes, or once a modal one keeps it from input.
        if (ObjCManagedObject.Get<IOSWindowWorker>(view) is not { IsBlocked: false } window)
        {
            return;
        }

        if (type == RawPointerEventType.Down)
        {
            window.Trackpad.StopGliding();
        }

        var all = NSSet.ToArray(touches);
        for (var index = 0; index < NSArray.CountOf(all); index++)
        {
            var touch = NSArray.ObjectAt(all, index);
            if (UITouch.TypeOf(touch) == UITouchType.IndirectPointer)
            {
                window.Pointer.Take(touch, uiEvent, view, type);
            }
            else
            {
                window.Touches.Take(touch, uiEvent, view, type);
            }
        }

        if (type is RawPointerEventType.Up or RawPointerEventType.Cancel)
        {
            window.SlideAfterRelease();
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr GetLayerClass(IntPtr self, IntPtr selector) => MetalLayerClass;

    // Null for the system's own, as its window closes.
    [UnmanagedCallersOnly]
    private static IntPtr GetPointerStyle(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr region) =>
        ObjCManagedObject.Get<IOSWindowWorker>(self)?.CreatePointerStyle() ?? IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void OnTouchesBegan(IntPtr self, IntPtr selector, IntPtr touches, IntPtr uiEvent) =>
        HandTouches(self, touches, uiEvent, RawPointerEventType.Down);

    [UnmanagedCallersOnly]
    private static void OnTouchesMoved(IntPtr self, IntPtr selector, IntPtr touches, IntPtr uiEvent) =>
        HandTouches(self, touches, uiEvent, RawPointerEventType.Move);

    [UnmanagedCallersOnly]
    private static void OnTouchesEnded(IntPtr self, IntPtr selector, IntPtr touches, IntPtr uiEvent) =>
        HandTouches(self, touches, uiEvent, RawPointerEventType.Up);

    [UnmanagedCallersOnly]
    private static void OnTouchesCanceled(IntPtr self, IntPtr selector, IntPtr touches, IntPtr uiEvent) =>
        HandTouches(self, touches, uiEvent, RawPointerEventType.Cancel);
}
