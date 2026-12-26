using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>A window of the iPad's own that the application's are in: the first of all of them, any other of the window
/// it was opened for. UIKit's scene comes and goes: the system takes one out of sight back, and gives it again.
/// </summary>
internal sealed class IOSScene(IOSWindowWorker window)
{
    // Of UIKit, while the user has not closed it.
    private IntPtr _session;
    private bool _isInFront;

    /// <summary>A scene the user opened, not the application for a window.</summary>
    internal IOSScene() : this(null)
    {
    }

    /// <summary>The window the scene was opened for; null of the application's first.</summary>
    internal IOSWindowWorker Window => window;

    /// <summary>UIKit's scene; null while there is none.</summary>
    internal IntPtr Handle { get; private set; }

    /// <summary>What UIKit tells the scene by from one time it is there to the next; null until it was there.</summary>
    internal string Identifier { get; private set; }

    /// <summary>Whether iPadOS was asked for the scene, and has not given it yet.</summary>
    internal bool IsAwaited { get; private set; }

    /// <summary>Whether the user can see the scene. Out of sight nothing is drawn: iPadOS ends an application that
    /// gives the GPU work there.</summary>
    internal bool IsInSight { get; private set; }

    /// <summary>Whether the user works in the scene, of all there are side by side.</summary>
    internal bool IsActive => _isInFront && Handle != IntPtr.Zero && UITraitCollection.IsActive(Handle);

    /// <summary>The pixels per point of the display the scene is on.</summary>
    internal double Scale { get; private set; } = 1;

    /// <summary>The frames a second that display shows.</summary>
    internal double RefreshRate { get; private set; }

    /// <summary>How large the scene is, in points.</summary>
    internal CGSize Size { get; private set; }

    /// <summary>UIKit gave the window that fills the scene its size.</summary>
    internal void TakeSize(CGSize size) => Size = size;

    /// <summary>Asks iPadOS for the scene; <paramref name="onRefused"/>, a block, is called if it gives none.</summary>
    internal void Open(IntPtr onRefused)
    {
        IsAwaited = true;
        Adamantium.IOS.UIKit.UIApplication.ActivateScene(UISceneSessionActivationRequest.CreateForNewSession(),
            onRefused);
    }

    /// <summary>UIKit's scene is there.</summary>
    internal void Take(IntPtr handle)
    {
        IsAwaited = false;
        Handle = NSObject.Retain(handle);
        var session = NSObject.Retain(UIScene.SessionOf(handle));
        ForgetSession();
        _session = session;
        Identifier = UISceneSession.IdentifierOf(session);
        ReadDisplay();
    }

    /// <summary>UIKit's scene is there no more, though it may come again.</summary>
    internal void Leave()
    {
        if (Handle != IntPtr.Zero)
        {
            UIScene.SetDelegate(Handle, IntPtr.Zero);
            NSObject.Release(Handle);
            Handle = IntPtr.Zero;
        }

        _isInFront = false;
        IsInSight = false;
    }

    /// <summary>The user closed the scene: it does not come again.</summary>
    internal void ForgetSession()
    {
        NSObject.Release(_session);
        _session = IntPtr.Zero;
        Identifier = null;
    }

    /// <summary>Closes the scene as the user would.</summary>
    internal void Close()
    {
        Leave();
        if (_session != IntPtr.Zero)
        {
            Adamantium.IOS.UIKit.UIApplication.CloseScene(_session);
            ForgetSession();
        }
    }

    /// <summary>Brings the scene in front of the user, one the system took back too; one that was closed is opened
    /// again, as <see cref="Open"/> does.</summary>
    internal void Activate(IntPtr onRefused)
    {
        if (_session != IntPtr.Zero)
        {
            Adamantium.IOS.UIKit.UIApplication.ActivateScene(UISceneSessionActivationRequest.CreateFor(_session),
                IntPtr.Zero);
        }
        else if (!IsAwaited)
        {
            Open(onRefused);
        }
    }

    /// <summary>iPadOS gives no scene.</summary>
    internal void GiveUp() => IsAwaited = false;

    internal void SetInFront(bool isInFront) => _isInFront = isInFront;

    internal void SetInSight(bool isInSight) => IsInSight = isInSight;

    /// <summary>Reads what the display shows. False when it is as it was.</summary>
    internal bool ReadDisplay()
    {
        var (scale, refreshRate) = (Scale, RefreshRate);
        var screen = UIScene.ScreenOf(Handle);
        Scale = UIScreen.NativeScaleOf(screen);
        RefreshRate = UIScreen.MaximumFramesPerSecondOf(screen);
        return scale != Scale || refreshRate != RefreshRate;
    }

    internal void SetTitle(string title)
    {
        if (Handle != IntPtr.Zero)
        {
            UIScene.SetTitle(Handle, title);
        }
    }
}
