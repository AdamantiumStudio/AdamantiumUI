using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Hears for the platform what UIKit tells of the application's scenes and windows; main thread.</summary>
internal static unsafe class IOSSceneObserver
{
    private const string Connected = "sceneConnected:";
    private const string Disconnected = "sceneDisconnected:";
    private const string Activated = "sceneActivated:";
    private const string Deactivated = "sceneDeactivated:";
    private const string CameIntoSight = "sceneCameIntoSight:";
    private const string WentOutOfSight = "sceneWentOutOfSight:";
    private const string KeyWindowChanged = "keyWindowChanged:";
    private const string ActiveSceneChanged = "activeSceneChanged:";
    private const string AppearanceChanged = "appearanceChanged:";
    private const string KeyboardMoving = "keyboardMoving:";
    private const string Start = "startApplication:";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumSceneObserver", "NSObject")
        .AddMethod(Connected, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnConnected, "v@:@")
        .AddMethod(Disconnected, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnDisconnected, "v@:@")
        .AddMethod(Activated, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnActivated, "v@:@")
        .AddMethod(Deactivated, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnDeactivated, "v@:@")
        .AddMethod(CameIntoSight, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnCameIntoSight, "v@:@")
        .AddMethod(WentOutOfSight,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnWentOutOfSight, "v@:@")
        .AddMethod(KeyWindowChanged,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnActiveWindowChanged, "v@:@")
        .AddMethod(ActiveSceneChanged,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnActiveWindowChanged, "v@:@")
        .AddMethod(AppearanceChanged,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnAppearanceChanged, "v@:@")
        .AddProtocol("UIWindowSceneDelegate")
        .AddMethod(UIScene.GeometryMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnGeometryChanged, "v@:@@")
        .AddProtocol("UIApplicationDelegate")
        .AddMethod(Adamantium.IOS.UIKit.UIApplication.DiscardMethod,
            (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnDiscarded, "v@:@@")
        .AddMethod(KeyboardMoving, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnKeyboardMoving, "v@:@")
        .AddMethod(Start, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnStart, "v@:@")
        .Register();

    /// <summary>An observer that tells <paramref name="platform"/> of it all until the process ends.</summary>
    internal static IntPtr Create(IOSPlatform platform)
    {
        var observer = NSObject.New(Class);
        ObjCManagedObject.Attach(observer, platform);
        NSNotificationCenter.AddObserver(observer, Connected, UIScene.WillConnectNotification);
        NSNotificationCenter.AddObserver(observer, Disconnected, UIScene.DidDisconnectNotification);
        NSNotificationCenter.AddObserver(observer, Activated, UIScene.DidActivateNotification);
        NSNotificationCenter.AddObserver(observer, Deactivated, UIScene.WillDeactivateNotification);
        NSNotificationCenter.AddObserver(observer, CameIntoSight, UIScene.WillEnterForegroundNotification);
        NSNotificationCenter.AddObserver(observer, WentOutOfSight, UIScene.DidEnterBackgroundNotification);
        NSNotificationCenter.AddObserver(observer, KeyWindowChanged, UIWindow.DidBecomeKeyNotification);
        NSNotificationCenter.AddObserver(observer, KeyWindowChanged, UIWindow.DidResignKeyNotification);
        NSNotificationCenter.AddObserver(observer, KeyboardMoving, UIKeyboard.WillChangeFrameNotification);
        return observer;
    }

    /// <summary>A block, there for good, that tells the platform of <paramref name="observer"/> that iPadOS refused a
    /// scene.</summary>
    internal static IntPtr CreateRefusal(IntPtr observer) =>
        ObjCBlock.Create((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnRefused, observer);

    /// <summary>Has the platform told of the scene turning dark or light, going to another display, and becoming the
    /// one the user works in.</summary>
    internal static void Follow(IntPtr observer, IntPtr scene)
    {
        UITraitCollection.FollowDark(scene, observer, AppearanceChanged);
        UITraitCollection.FollowActive(scene, observer, ActiveSceneChanged);
        UIScene.SetDelegate(scene, observer);
    }

    /// <summary>Has the application started once UIKit is done with what it tells now.</summary>
    internal static void StartLater(IntPtr observer) => NSObject.PerformLater(observer, Start);

    private static IOSPlatform PlatformOf(IntPtr observer) => ObjCManagedObject.Get<IOSPlatform>(observer);

    [UnmanagedCallersOnly]
    private static void OnConnected(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).TakeScene(NSNotification.ObjectOf(notification));

    [UnmanagedCallersOnly]
    private static void OnDisconnected(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).LeaveScene(NSNotification.ObjectOf(notification));

    // Of all the user closed at once.
    [UnmanagedCallersOnly]
    private static void OnDiscarded(IntPtr self, IntPtr selector, IntPtr application, IntPtr sessions)
    {
        var discarded = NSSet.ToArray(sessions);
        for (var index = 0; index < NSArray.CountOf(discarded); index++)
        {
            PlatformOf(self).DiscardScene(UISceneSession.IdentifierOf(NSArray.ObjectAt(discarded, index)));
        }
    }

    // Maybe on another thread: UIKit does not say.
    [UnmanagedCallersOnly]
    private static void OnRefused(IntPtr block, IntPtr error)
    {
        var platform = PlatformOf(ObjCBlock.ContextOf(block));
        platform.RunOnMainThread(platform.GiveUpScenes);
    }

    [UnmanagedCallersOnly]
    private static void OnActivated(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).SetSceneInFront(NSNotification.ObjectOf(notification), true);

    [UnmanagedCallersOnly]
    private static void OnDeactivated(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).SetSceneInFront(NSNotification.ObjectOf(notification), false);

    [UnmanagedCallersOnly]
    private static void OnCameIntoSight(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).SetSceneInSight(NSNotification.ObjectOf(notification), true);

    [UnmanagedCallersOnly]
    private static void OnWentOutOfSight(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).SetSceneInSight(NSNotification.ObjectOf(notification), false);

    // By another window of the scene, or by another scene.
    [UnmanagedCallersOnly]
    private static void OnActiveWindowChanged(IntPtr self, IntPtr selector, IntPtr told) =>
        PlatformOf(self).TellActiveWindow();

    [UnmanagedCallersOnly]
    private static void OnAppearanceChanged(IntPtr self, IntPtr selector, IntPtr scene) =>
        PlatformOf(self).TakeAppearance(scene);

    [UnmanagedCallersOnly]
    private static void OnGeometryChanged(IntPtr self, IntPtr selector, IntPtr scene, IntPtr previous) =>
        PlatformOf(self).TakeDisplay(scene);

    [UnmanagedCallersOnly]
    private static void OnKeyboardMoving(IntPtr self, IntPtr selector, IntPtr notification) =>
        PlatformOf(self).MakeRoomForKeyboard(UIKeyboard.FrameOf(notification), UIKeyboard.DurationOf(notification),
            UIKeyboard.CurveOf(notification));

    [UnmanagedCallersOnly]
    private static void OnStart(IntPtr self, IntPtr selector, IntPtr nothing) => PlatformOf(self).RunApplication();
}
