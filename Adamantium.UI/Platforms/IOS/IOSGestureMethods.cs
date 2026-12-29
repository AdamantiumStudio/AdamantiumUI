using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Has a view that stands for a window take the pointer and the gestures of a mouse and a trackpad, and the
/// pencil above it, and hand them to the window; main thread.</summary>
internal static unsafe class IOSGestureMethods
{
    /// <summary>The method of the view called for every frame of what glides on.</summary>
    internal const string GlideAction = "adamantiumGlide:";

    private const string HoverAction = "adamantiumHover:";
    private const string PencilAction = "adamantiumPencil:";
    private const string PanAction = "adamantiumPan:";
    private const string WheelAction = "adamantiumWheel:";
    private const string PinchAction = "adamantiumPinch:";
    private const string RotateAction = "adamantiumRotate:";

    internal static ObjCClassBuilder AddGestures(this ObjCClassBuilder view) => view
        .AddMethod(HoverAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnHover, "v@:@")
        .AddMethod(PencilAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnPencil, "v@:@")
        .AddMethod(PanAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnPan, "v@:@")
        .AddMethod(WheelAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnWheel, "v@:@")
        .AddMethod(PinchAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnPinch, "v@:@")
        .AddMethod(RotateAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnRotate, "v@:@")
        .AddMethod(GlideAction, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnGlide, "v@:@")
        .AddMethod("gestureRecognizer:shouldRecognizeSimultaneouslyWithGestureRecognizer:",
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&GoesOnTogether, "B@:@@");

    /// <summary>Has UIKit look for the gestures on <paramref name="view"/>, its class made with
    /// <see cref="AddGestures"/>. The fingers on the display are left to the elements.</summary>
    internal static void Follow(IntPtr view)
    {
        Add(view, UIHoverGestureRecognizer.Class, HoverAction, UIScrollTypeMask.None, UITouchType.IndirectPointer);
        Add(view, UIHoverGestureRecognizer.Class, PencilAction, UIScrollTypeMask.None, UITouchType.Pencil);
        Add(view, UIPanGestureRecognizer.Class, PanAction, UIScrollTypeMask.Continuous);
        Add(view, UIPanGestureRecognizer.Class, WheelAction, UIScrollTypeMask.Discrete);
        Add(view, UIPinchGestureRecognizer.Class, PinchAction, UIScrollTypeMask.None);
        Add(view, UIRotationGestureRecognizer.Class, RotateAction, UIScrollTypeMask.None);
    }

    private static void Add(IntPtr view, IntPtr recognizerClass, string action, UIScrollTypeMask scrolls,
        params ReadOnlySpan<UITouchType> touches)
    {
        var recognizer = UIGestureRecognizer.Create(recognizerClass, view, action);
        UIGestureRecognizer.SetTouchTypes(recognizer, touches);
        UIGestureRecognizer.LeaveTouches(recognizer);
        UIGestureRecognizer.SetDelegate(recognizer, view);
        if (scrolls != UIScrollTypeMask.None)
        {
            UIPanGestureRecognizer.SetScrollTypes(recognizer, scrolls);
        }

        UIView.AddGestureRecognizer(view, recognizer);
        NSObject.Release(recognizer);
    }

    // Null once the window has closed: UIKit may still tell of a gesture that ends with it.
    private static IOSWindowWorker WindowOf(IntPtr view) => ObjCManagedObject.Get<IOSWindowWorker>(view);

    [UnmanagedCallersOnly]
    private static void OnHover(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Pointer.Hover(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnPencil(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Touches.Hover(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnPan(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Trackpad.Pan(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnWheel(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Trackpad.Turn(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnPinch(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Trackpad.Pinch(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnRotate(IntPtr self, IntPtr selector, IntPtr recognizer) =>
        WindowOf(self)?.Trackpad.Rotate(recognizer, self);

    [UnmanagedCallersOnly]
    private static void OnGlide(IntPtr self, IntPtr selector, IntPtr link) => WindowOf(self)?.Trackpad.Glide(link);

    [UnmanagedCallersOnly]
    private static byte GoesOnTogether(IntPtr self, IntPtr selector, IntPtr recognizer, IntPtr other) => 1;
}
