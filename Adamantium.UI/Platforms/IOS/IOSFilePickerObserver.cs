using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Hears for the file dialog what UIKit's pickers tell; main thread.</summary>
internal static unsafe class IOSFilePickerObserver
{
    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumFilePickerObserver", "NSObject")
        .AddProtocol(UIDocumentPickerViewController.DelegateProtocol)
        .AddMethod(UIDocumentPickerViewController.PickedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnPicked, "v@:@@")
        .AddMethod(UIDocumentPickerViewController.CanceledMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnCanceled, "v@:@")
        .Register();

    /// <summary>An observer that tells <paramref name="dialog"/> of all pickers until the process ends.</summary>
    internal static IntPtr Create(IOSFileDialog dialog)
    {
        var observer = NSObject.New(Class);
        ObjCManagedObject.Attach(observer, dialog);
        return observer;
    }

    /// <summary>A block, there for good, that tells the dialog of <paramref name="observer"/> that an answered picker is
    /// out of sight.</summary>
    internal static IntPtr CreateGone(IntPtr observer) =>
        ObjCBlock.Create((IntPtr)(delegate* unmanaged<IntPtr, void>)&OnGone, observer);

    private static IOSFileDialog DialogOf(IntPtr observer) => ObjCManagedObject.Get<IOSFileDialog>(observer);

    [UnmanagedCallersOnly]
    private static void OnPicked(IntPtr self, IntPtr selector, IntPtr picker, IntPtr urls) =>
        DialogOf(self).TakeAnswer(picker, urls);

    [UnmanagedCallersOnly]
    private static void OnCanceled(IntPtr self, IntPtr selector, IntPtr picker) =>
        DialogOf(self).TakeAnswer(picker, IntPtr.Zero);

    [UnmanagedCallersOnly]
    private static void OnGone(IntPtr block) => DialogOf(ObjCBlock.ContextOf(block)).CloseAnswered();
}
