using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Answers for the print platform what UIKit's print sheet asks, and hears what it tells; main thread.
/// </summary>
internal static unsafe class IOSPrintObserver
{
    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumPrintObserver", "NSObject")
        .AddProtocol(UIPrintInteractionController.DelegateProtocol)
        .AddMethod(UIPrintInteractionController.ParentMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)&FindParent, "@@:@")
        .AddMethod(UIPrintInteractionController.ChoosePaperMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&FindPaper, "@@:@@")
        .Register();

    /// <summary>An observer that tells <paramref name="platform"/> of the sheet until the process ends.</summary>
    internal static IntPtr Create(IOSPrintPlatform platform)
    {
        var observer = NSObject.New(Class);
        ObjCManagedObject.Attach(observer, platform);
        return observer;
    }

    /// <summary>A block, there for good, that tells the platform of <paramref name="observer"/> how a job ended.
    /// </summary>
    internal static IntPtr CreateDone(IntPtr observer) =>
        ObjCBlock.Create((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte, IntPtr, void>)&OnDone, observer);

    private static IOSPrintPlatform PlatformOf(IntPtr observer) => ObjCManagedObject.Get<IOSPrintPlatform>(observer);

    [UnmanagedCallersOnly]
    private static IntPtr FindParent(IntPtr self, IntPtr selector, IntPtr controller) =>
        PlatformOf(self).FindParent();

    [UnmanagedCallersOnly]
    private static IntPtr FindPaper(IntPtr self, IntPtr selector, IntPtr controller, IntPtr papers) =>
        PlatformOf(self).FindPaper(papers);

    [UnmanagedCallersOnly]
    private static void OnDone(IntPtr block, IntPtr controller, byte isPrinted, IntPtr error) =>
        PlatformOf(ObjCBlock.ContextOf(block)).TakeAnswer(isPrinted != 0, error != IntPtr.Zero);
}
