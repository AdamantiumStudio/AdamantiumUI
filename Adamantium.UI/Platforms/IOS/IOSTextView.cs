using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The view the keyboard types into (UITextInput): it lies unseen over what the window draws and lets the
/// fingers through. Main thread.</summary>
internal static unsafe class IOSTextView
{
    private const string NoKeyboard = "adamantiumNoKeyboard";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumTextView", "UIView")
        .AddInteger(NoKeyboard)
        .AddPresses()
        .AddText()
        .AddMethod("accessibilityElementsHidden", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsUnseen, "B@:")
        .AddMethod("inputView",(IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetKeyboard, "@@:")
        .AddMethod("isSecureTextEntry", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsSecret, "B@:")
        .AddMethod("autocapitalizationType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNone, "q@:")
        .AddMethod("autocorrectionType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetCorrects, "q@:")
        .AddMethod("spellCheckingType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartQuotesType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartDashesType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("smartInsertDeleteType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .AddMethod("inlinePredictionType", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, nint>)&GetNo, "q@:")
        .Register();

    /// <summary>A view of <paramref name="window"/>, owned by the caller.</summary>
    internal static IntPtr Create(IOSWindowWorker window, CGRect frame)
    {
        var view = UIView.Create(Class, frame);
        IOSTextMethods.Attach(view, window);
        UIView.SetIgnoresTouches(view, true);
        ObjCInteger.Set(view, NoKeyboard, UIView.Create(ObjCRuntime.GetClass("UIView"), default));
        return view;
    }

    /// <summary>Lets go of what the view alone has; it is asked nothing afterwards.</summary>
    internal static void Release(IntPtr view)
    {
        NSObject.Release(ObjCInteger.Get(view, NoKeyboard));
        ObjCInteger.Set(view, NoKeyboard, IntPtr.Zero);
        IOSTextMethods.Release(view);
    }

    // Null while the view is made and let go of: UIKit asks then too.
    private static IOSTextInput InputOf(IntPtr view) => ObjCManagedObject.Get<IOSWindowWorker>(view)?.TextInput;

    // UIKit takes it for a field over the whole window, which VoiceOver then finds in place of every element.
    [UnmanagedCallersOnly]
    private static byte IsUnseen(IntPtr self, IntPtr selector) => 1;

    // The view in place of the system's keyboard; null for the system's.
    [UnmanagedCallersOnly]
    private static IntPtr GetKeyboard(IntPtr self, IntPtr selector) =>
        InputOf(self) is { ShowsKeyboard: false } ? ObjCInteger.Get(self, NoKeyboard) : IntPtr.Zero;

    [UnmanagedCallersOnly]
    private static byte IsSecret(IntPtr self, IntPtr selector) => InputOf(self)?.IsSecret == true ? (byte)1 : (byte)0;

    // In prose, as the user has it in the settings of the system.
    [UnmanagedCallersOnly]
    private static nint GetCorrects(IntPtr self, IntPtr selector) => InputOf(self)?.IsProse == true ? 0 : 1;

    // The box draws its own marks, and what it has written stays as typed: an entry may be for code or numbers.
    [UnmanagedCallersOnly]
    private static nint GetNo(IntPtr self, IntPtr selector) => 1;

    [UnmanagedCallersOnly]
    private static nint GetNone(IntPtr self, IntPtr selector) => 0;
}
