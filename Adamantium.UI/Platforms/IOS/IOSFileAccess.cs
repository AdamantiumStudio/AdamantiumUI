using System;
using System.Collections.Generic;
using Adamantium.Apple.Foundation;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The files and folders of the user's that they gave the application, chosen in a sheet or dropped on a
/// window: it has access to them, and to nothing beside them, until the process ends. Main thread.</summary>
internal sealed class IOSFileAccess
{
    // The URLs that hold the access, by path; a file given again replaces its URL.
    private readonly Dictionary<string, IntPtr> _accessed = [];

    /// <summary>Takes the access <paramref name="url"/> carries, an NSURL, and answers its path.</summary>
    internal string Take(IntPtr url)
    {
        var path = NSURL.PathOf(url);
        if (!NSURL.StartAccess(url))
        {
            // The application's own.
            return path;
        }

        if (_accessed.Remove(path, out var previous))
        {
            NSURL.StopAccess(previous);
            NSObject.Release(previous);
        }

        _accessed[path] = NSObject.Retain(url);
        return path;
    }
}
