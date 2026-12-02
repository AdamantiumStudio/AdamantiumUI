using System.Collections.Concurrent;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;

namespace Adamantium.UI.Remote.Tests;

/// <summary>A window with no platform's window behind it, writing down when it is asked to hold the mouse and where it
/// puts the cursor back.</summary>
public sealed class RecordingWindow : Window
{
    private readonly RecordingWindowWorker _worker = new();

    /// <summary>"held", or "let go at x,y" in screen pixels, one line a call.</summary>
    public BlockingCollection<string> MouseModes => _worker.MouseModes;

    protected override IWindowWorkerService CreateWindowWorker(IUIContext context) => _worker;
}
