using System;
using System.IO;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The system's print sheet the user has before them for one job, in a window of its own. Main thread.
/// </summary>
internal sealed class IOSPrintSheet(IOSScene scene, CGSize pageSize)
{
    // Who prints goes on by themselves, not from within what UIKit tells.
    private readonly TaskCompletionSource _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IOSSheetWindow _window = new(scene);

    internal IOSScene Scene => _window.Scene;

    /// <summary>The UIViewController the sheet comes up over; zero once the window is closed.</summary>
    internal IntPtr Controller => _window.Controller;

    /// <summary>The page standing upright, in points.</summary>
    internal CGSize PageSize { get; } = pageSize;

    /// <summary>Done once the job is handed over; canceled when the user cancels, failed when it cannot be printed.
    /// </summary>
    internal Task Answer => _answer.Task;

    /// <summary>Takes how the job ended.</summary>
    internal void Finish(bool isPrinted, bool isFailed)
    {
        CloseWindow();
        if (isPrinted)
        {
            _answer.SetResult();
        }
        else if (isFailed)
        {
            _answer.SetException(new IOException("The system could not print the document."));
        }
        else
        {
            _answer.SetCanceled();
        }
    }

    internal void CloseWindow() => _window.Close();
}
