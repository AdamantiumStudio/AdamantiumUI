using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Has a view that stands for a window take the keys and hand them to it; main thread.</summary>
internal static unsafe class IOSPressMethods
{
    internal static ObjCClassBuilder AddPresses(this ObjCClassBuilder view) => view
        .AddMethod("canBecomeFirstResponder", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&CanBecomeFirst, "B@:")
        .AddMethod("pressesBegan:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnBegan, "v@:@@")
        .AddMethod("pressesEnded:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnEnded, "v@:@@")
        .AddMethod("pressesCancelled:withEvent:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnEnded, "v@:@@");

    // Null once the window has closed, as UIKit may still tell of keys, and while a modal one keeps it from input.
    private static IOSPresses PressesOf(IntPtr view) =>
        ObjCManagedObject.Get<IOSWindowWorker>(view) is { IsBlocked: false } window ? window.Presses : null;

    [UnmanagedCallersOnly]
    private static byte CanBecomeFirst(IntPtr self, IntPtr selector) => 1;

    [UnmanagedCallersOnly]
    private static void OnBegan(IntPtr self, IntPtr selector, IntPtr presses, IntPtr uiEvent)
    {
        var isForSystem = false;
        var all = NSSet.ToArray(presses);
        for (var index = 0; index < NSArray.CountOf(all); index++)
        {
            isForSystem |= PressesOf(self)?.Press(UIPress.KeyOf(NSArray.ObjectAt(all, index))) == true;
        }

        if (isForSystem)
        {
            UIResponder.PassOnPresses(self, selector, presses, uiEvent);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnEnded(IntPtr self, IntPtr selector, IntPtr presses, IntPtr uiEvent)
    {
        var all = NSSet.ToArray(presses);
        for (var index = 0; index < NSArray.CountOf(all); index++)
        {
            PressesOf(self)?.Release(UIPress.KeyOf(NSArray.ObjectAt(all, index)));
        }

        UIResponder.PassOnPresses(self, selector, presses, uiEvent);
    }
}
