using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.MacOS.Foundation;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The system's light or dark appearance, followed as the user, or the evening, changes it.</summary>
internal static unsafe class MacOSAppearance
{
    private const string StyleKey = "AppleInterfaceStyle";
    private const string Dark = "Dark";
    private const string ChangedNotification = "AppleInterfaceThemeChangedNotification";
    private const string DoubleClickKey = "AppleActionOnDoubleClick";

    private static readonly IntPtr ObserverClass = new ObjCClassBuilder("AdamantiumAppearanceObserver", "NSObject")
        .AddMethod("appearanceChanged:", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnChanged, "v@:@")
        .Register();

    /// <summary>Reads the appearance and follows it from then on. Main thread.</summary>
    internal static void Follow()
    {
        SystemAppearance.PrefersDark = PrefersDark;
        SystemAppearance.CaptionDoubleClick = CaptionDoubleClick;
        NSDistributedNotificationCenter.AddObserver(NSObject.New(ObserverClass), "appearanceChanged:",
            ChangedNotification);
    }

    // As Desktop & Dock sets it: zoom (the default, "Maximize", or "Fill" since Sonoma), minimize, or nothing.
    private static CaptionDoubleClickAction CaptionDoubleClick => NSUserDefaults.StringOf(DoubleClickKey) switch
    {
        "Minimize" => CaptionDoubleClickAction.Minimize,
        "None" => CaptionDoubleClickAction.None,
        _ => CaptionDoubleClickAction.Maximize
    };

    // The key is there while the appearance is dark.
    private static bool PrefersDark => NSUserDefaults.StringOf(StyleKey) == Dark;

    [UnmanagedCallersOnly]
    private static void OnChanged(IntPtr self, IntPtr selector, IntPtr notification)
    {
        SystemAppearance.PrefersDark = PrefersDark;
        SystemAppearance.CaptionDoubleClick = CaptionDoubleClick;
    }
}
