using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.UI.Platforms.IOS.Accessibility;

/// <summary>Has a view that stands for a window tell the assistive technologies its elements; main thread.</summary>
internal static unsafe class IOSAccessibilityMethods
{
    internal static ObjCClassBuilder AddAccessibility(this ObjCClassBuilder view) => view
        .AddMethod("isAccessibilityElement", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsElement, "B@:")
        .AddMethod("accessibilityElements", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetElements, "@@:")
        .AddMethod("accessibilityElementsHidden", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsHidden, "B@:")
        .AddMethod("accessibilityPerformEscape", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&Escape, "B@:");

    // Null as the window closes.
    private static IOSWindowWorker WindowOf(IntPtr view) =>
        ObjCManagedObject.Get<IOSWindowWorker>(view) is { IsBlocked: false } window ? window : null;

    [UnmanagedCallersOnly]
    private static byte IsElement(IntPtr self, IntPtr selector) => 0;

    [UnmanagedCallersOnly]
    private static IntPtr GetElements(IntPtr self, IntPtr selector) =>
        IOSQuestion.Ask(WindowOf(self), window => window.Accessibility.GetElements(), NSArray.Create([]));

    // Behind a modal window it is out of reach.
    [UnmanagedCallersOnly]
    private static byte IsHidden(IntPtr self, IntPtr selector) =>
        ObjCManagedObject.Get<IOSWindowWorker>(self) is { IsBlocked: false } ? (byte)0 : (byte)1;

    [UnmanagedCallersOnly]
    private static byte Escape(IntPtr self, IntPtr selector) =>
        IOSQuestion.Do(WindowOf(self), window => window.Accessibility.Escape()) ? (byte)1 : (byte)0;
}
