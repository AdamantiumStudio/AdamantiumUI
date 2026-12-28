using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>One picker of files the user has before them: a sheet in a window of its own, clear and as large as the
/// scene, for one of the application's own may be too small for it. Main thread.</summary>
internal sealed class IOSFilePicker
{
    // Who asked goes on by themselves, not from within what UIKit tells.
    private readonly TaskCompletionSource<IReadOnlyList<string>> _answer =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private IntPtr _window;

    /// <summary>The scene the picker is in; null until it is shown.</summary>
    internal IOSScene Scene { get; private set; }

    /// <summary>UIKit's picker, of the window; null until it is shown.</summary>
    internal IntPtr Handle { get; private set; }

    /// <summary>The paths of what the user chose, none when they chose nothing.</summary>
    internal Task<IReadOnlyList<string>> Answer => _answer.Task;

    /// <summary>Whether the user has yet to answer.</summary>
    internal bool IsAsking => !_answer.Task.IsCompleted;

    /// <summary>Shows <paramref name="picker"/>, UIKit's, over all windows of <paramref name="scene"/>.</summary>
    internal void Show(IntPtr picker, IOSScene scene)
    {
        Scene = scene;
        Handle = picker;
        _window = UIWindow.Create(scene.Handle);
        var view = UIView.Create(ObjCRuntime.GetClass("UIView"), new CGRect(0, 0, scene.Size.Width, scene.Size.Height));
        UIWindow.SetContent(_window, view);
        NSObject.Release(view);
        UIWindow.SetLevel(_window, UIWindow.AlertLevel);
        UIWindow.MakeKeyAndVisible(_window);

        // Swiped away it would tell nobody.
        UIViewController.SetIsModal(picker, true);
        UIViewController.Present(UIWindow.ControllerOf(_window), picker);
    }

    internal void TakeKeyboard() => UIWindow.MakeKey(_window);

    /// <summary>Takes the user's answer, and has the sheet go; <paramref name="onGone"/>, a block, is called once it
    /// has. The windows under it can be used from now on.</summary>
    internal void Finish(IReadOnlyList<string> paths, IntPtr onGone)
    {
        UIView.SetIgnoresTouches(_window, true);
        UIViewController.Dismiss(UIWindow.ControllerOf(_window), onGone);
        _answer.TrySetResult(paths);
    }

    /// <summary>Lets go of the window; with no answer yet, that nothing was chosen.</summary>
    internal void Close()
    {
        _answer.TrySetResult([]);
        if (_window == IntPtr.Zero)
        {
            return;
        }

        UIWindow.SetHidden(_window, true);
        UIWindow.SetScene(_window, IntPtr.Zero);
        NSObject.Release(_window);
        _window = IntPtr.Zero;
        Handle = IntPtr.Zero;
    }
}
