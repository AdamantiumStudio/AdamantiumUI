using System.Collections.Concurrent;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;

namespace Adamantium.UI.Remote.Tests;

/// <summary>The platform side of a <see cref="RecordingWindow"/>: does nothing but write down how the mouse is held and
/// whether the input method is on.</summary>
internal sealed class RecordingWindowWorker : IWindowWorkerService
{
    public BlockingCollection<string> MouseModes { get; } = new();

    /// <summary>Whether the input method was turned on or off, one entry a call.</summary>
    public BlockingCollection<bool> InputMethodSwitches { get; } = new();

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
    public void SetInputMethodEnabled(bool enabled) => InputMethodSwitches.Add(enabled);
    public void BeginMoveDrag() { }
    public IUIContext UIContext => null;
}
