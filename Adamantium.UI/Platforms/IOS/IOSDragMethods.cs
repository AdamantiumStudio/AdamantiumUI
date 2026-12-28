using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Has a view that stands for a window let what is on it be dragged out, and take what is dropped on it; main
/// thread.</summary>
internal static unsafe class IOSDragMethods
{
    internal static ObjCClassBuilder AddDrags(this ObjCClassBuilder view) => view
        .AddProtocol(UIDragInteraction.DelegateProtocol)
        .AddProtocol(UIDropInteraction.DelegateProtocol)
        .AddMethod(UIDragInteraction.ItemsMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&GetItems, "@@:@@")
        .AddMethod(UIDragInteraction.PreviewMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&GetPreview, "@@:@@@")
        .AddMethod(UIDragInteraction.LiftMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnLift, "v@:@@@")
        .AddMethod(UIDragInteraction.BegunMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnBegun, "v@:@@")
        .AddMethod(UIDragInteraction.AllowsMoveMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&GetAllowsMove, "B@:@@")
        .AddMethod(UIDragInteraction.EndedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nint, void>)&OnEnded, "v@:@@q")
        .AddMethod(UIDropInteraction.UpdatedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&OnOver, "@@:@@")
        .AddMethod(UIDropInteraction.ExitedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnLeft, "v@:@@")
        .AddMethod(UIDropInteraction.DroppedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnDropped, "v@:@@")
        .AddMethod(UIDropInteraction.EndedMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnLeft, "v@:@@");

    /// <summary>Has UIKit look for drags on <paramref name="view"/>, its class made with <see cref="AddDrags"/>.
    /// </summary>
    internal static void Follow(IntPtr view)
    {
        Add(view, UIDragInteraction.Create(view));
        Add(view, UIDropInteraction.Create(view));
    }

    private static void Add(IntPtr view, IntPtr interaction)
    {
        UIView.AddInteraction(view, interaction);
        NSObject.Release(interaction);
    }

    // Null once the window has closed: UIKit may still tell of a drag that ends with it.
    private static IOSWindowDrags DragsOf(IntPtr view) => ObjCManagedObject.Get<IOSWindowWorker>(view)?.Drags;

    [UnmanagedCallersOnly]
    private static IntPtr GetItems(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        DragsOf(self)?.CreateItems(session) ?? NSArray.Create([]);

    // The others lie under the first, and are counted by the system.
    [UnmanagedCallersOnly]
    private static IntPtr GetPreview(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr item, IntPtr session) =>
        item == NSArray.ObjectAt(UIDragDropSession.ItemsOf(session), 0)
            ? DragsOf(self)?.CreatePreview(self) ?? IntPtr.Zero
            : IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static void OnLift(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr animator, IntPtr session)
    {
        if (DragsOf(self) is not { } drags)
        {
            return;
        }

        Action letGo = () => drags.LetGo(session);
        var onLifted = ObjCBlock.CreateOwned((IntPtr)(delegate* unmanaged<IntPtr, nint, void>)&OnLifted, letGo);
        UIDragAnimating.AddCompletion(animator, onLifted);
        NSObject.Release(onLifted);
    }

    [UnmanagedCallersOnly]
    private static void OnLifted(IntPtr block, nint position)
    {
        if ((UIViewAnimatingPosition)position == UIViewAnimatingPosition.Start)
        {
            ObjCBlock.TargetOf<Action>(block)();
        }
    }

    [UnmanagedCallersOnly]
    private static void OnBegun(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        DragsOf(self)?.Begin(session);

    [UnmanagedCallersOnly]
    private static byte GetAllowsMove(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        DragsOf(self)?.AllowsMove == true ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly]
    private static void OnEnded(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session, nint operation) =>
        DragsOf(self)?.End(session, (UIDropOperation)operation);

    [UnmanagedCallersOnly]
    private static IntPtr OnOver(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        UIDropInteraction.CreateProposal(DragsOf(self)?.Over(session, self) ?? UIDropOperation.Cancel);

    [UnmanagedCallersOnly]
    private static void OnLeft(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        DragsOf(self)?.Leave(session);

    [UnmanagedCallersOnly]
    private static void OnDropped(IntPtr self, IntPtr selector, IntPtr interaction, IntPtr session) =>
        DragsOf(self)?.Drop(session, self);
}
