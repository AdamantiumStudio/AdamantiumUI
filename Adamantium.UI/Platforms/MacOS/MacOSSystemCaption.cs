using System;
using Adamantium.MacOS.Foundation;
using Adamantium.MacOS.ObjectiveC;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The window's own title bar as AppKit draws it - its buttons and its title - for a window that draws its
/// caption itself: over a full screen AppKit brings it down under the menu bar, the place made for it.</summary>
internal static unsafe class MacOSSystemCaption
{
    private static readonly IntPtr SetTitleVisibilitySelector = ObjCRuntime.RegisterSelector("setTitleVisibility:");
    private static readonly IntPtr StandardWindowButtonSelector = ObjCRuntime.RegisterSelector("standardWindowButton:");
    private static readonly IntPtr SetHiddenSelector = ObjCRuntime.RegisterSelector("setHidden:");

    /// <summary>Shows the title and the close, minimize and zoom buttons. Main thread.</summary>
    public static void Show(IntPtr window)
    {
        // NSWindowTitleVisible.
        ((delegate* unmanaged<IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(window, SetTitleVisibilitySelector, 0);
        for (nint button = 0; button <= 2; button++)
        {
            var standard = ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)ObjCRuntime.MessageSend)(window,
                StandardWindowButtonSelector, button);
            if (standard != IntPtr.Zero)
            {
                NSObject.Send(standard, SetHiddenSelector, false);
            }
        }
    }
}
