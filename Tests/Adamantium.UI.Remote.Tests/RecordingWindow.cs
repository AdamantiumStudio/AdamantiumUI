using System.Collections.Concurrent;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;

namespace Adamantium.UI.Remote.Tests;

/// <summary>A window with no platform's window behind it, writing down when it is asked to hold the mouse, where it puts
/// the cursor back, and its input method turned on and off.</summary>
public sealed class RecordingWindow : Window
{
    private readonly RecordingWindowWorker _worker = new();

    /// <summary>"held", or "let go at x,y" in screen pixels, one line a call.</summary>
    public BlockingCollection<string> MouseModes => _worker.MouseModes;

    /// <summary>Whether the input method was turned on or off, one entry a call.</summary>
    public BlockingCollection<bool> InputMethodSwitches => _worker.InputMethodSwitches;

    protected override IWindowWorkerService CreateWindowWorker(IUIContext context) => _worker;
}
