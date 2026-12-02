using System.Collections.Concurrent;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;

namespace Adamantium.UI.Remote.Tests;

/// <summary>A window with no platform's window behind it, writing down when it is asked to hold the mouse and where it
/// puts the cursor back.</summary>
public sealed class RecordingWindow : Window
{
    private readonly Worker _worker = new();

    /// <summary>"held", or "let go at x,y" in screen pixels, one line a call.</summary>
    public BlockingCollection<string> MouseModes => _worker.MouseModes;

    protected override IWindowWorkerService CreateWindowWorker(IUIContext context) => _worker;

    private sealed class Worker : IWindowWorkerService
    {
        public BlockingCollection<string> MouseModes { get; } = new();

        public void SetRelativeMouseMode(bool enabled, PixelPoint restoreScreen) =>
            MouseModes.Add(enabled ? "held" : $"let go at {restoreScreen.X},{restoreScreen.Y}");

        public void SetWindow(IWindow window) => ((WindowBase)window).SetHandle(new IntPtr(1));

        public void SetTitle(string title) { }
        public void SetPosition(double left, double top) { }
        public void SetSize(double clientWidth, double clientHeight) { }
        public Rect RestoreBounds => default;
        public void UpdateOverlayTraits() { }
        public void ShowWindow(WindowState windowState) { }
        public void HideWindow() { }
        public void Activate() { }
        public void RaiseWithoutActivation() { }
        public void SetMouseCapture(bool capture) { }
        public PixelPoint ScreenToClient(PixelPoint screen) => screen;
        public PixelPoint ClientToScreen(PixelPoint client) => client;
        public void SetInputMethodEnabled(bool enabled) { }
        public void BeginMoveDrag() { }
        public IUIContext UIContext => null;
    }
}
