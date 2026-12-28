using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.IOS.UIKit;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>One picker of files the user has before them, in a window of its own. Main thread.</summary>
internal sealed class IOSFilePicker
{
    // Who asked goes on by themselves, not from within what UIKit tells.
    private readonly TaskCompletionSource<IReadOnlyList<string>> _answer =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Null until it is shown.
    private IOSSheetWindow _window;

    /// <summary>The scene the picker is in; null until it is shown.</summary>
    internal IOSScene Scene => _window?.Scene;

    /// <summary>UIKit's picker, of the window; null until it is shown.</summary>
    internal IntPtr Handle { get; private set; }

    /// <summary>The paths of what the user chose, none when they chose nothing.</summary>
    internal Task<IReadOnlyList<string>> Answer => _answer.Task;

    /// <summary>Whether the user has yet to answer.</summary>
    internal bool IsAsking => !_answer.Task.IsCompleted;

    /// <summary>Shows <paramref name="picker"/>, UIKit's, over all windows of <paramref name="scene"/>.</summary>
    internal void Show(IntPtr picker, IOSScene scene)
    {
        Handle = picker;
        _window = new IOSSheetWindow(scene);

        // Swiped away it would tell nobody.
        UIViewController.SetIsModal(picker, true);
        UIViewController.Present(_window.Controller, picker);
    }

    internal void TakeKeyboard() => _window.TakeKeyboard();

    /// <summary>Takes the user's answer, and has the sheet go; <paramref name="onGone"/>, a block, is called once it
    /// has. The windows under it can be used from now on.</summary>
    internal void Finish(IReadOnlyList<string> paths, IntPtr onGone)
    {
        _window.PassTouches();
        UIViewController.Dismiss(_window.Controller, onGone);
        _answer.TrySetResult(paths);
    }

    /// <summary>Lets go of the window; with no answer yet, that nothing was chosen.</summary>
    internal void Close()
    {
        _answer.TrySetResult([]);
        _window?.Close();
        Handle = IntPtr.Zero;
    }
}
