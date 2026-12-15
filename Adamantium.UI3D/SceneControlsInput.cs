using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.UI3D;

/// <summary>Hands the mouse and the keyboard of each of a universe's outputs to the scene's controls shown there first, as
/// a platform hands a window's to its content: each frame, before the game, the camera and the tools read it, the output's
/// pointer events go to the instance's pointer, at the overlay's points, as the last frame laid the controls out, and its
/// keys and text to the instance's focus while it is on one of them. What the controls are over or hold, they take
/// (<see cref="InputWormhole.TakePointer"/>), and the keyboard while they have the focus
/// (<see cref="InputWormhole.TakeKeyboard"/>). Given to a universe with its instance
/// of the UI (<see cref="UniverseUIBuilder"/>); each output's <see cref="ControlProcessor"/> shows its overlay here.
/// </summary>
internal sealed class SceneControlsInput : IInputOverlay
{
    private readonly IUniverseUI _ui;
    private readonly List<OutputOverlay> _outputs = [];
    private readonly Lock _gate = new();
    // The outputs read this frame, copied out of the gate: an overlay may be shown or forgotten from another thread.
    private readonly List<OutputOverlay> _reading = [];

    public SceneControlsInput(IUniverseUI ui)
    {
        _ui = ui;
    }

    /// <summary>The controls of <paramref name="overlay"/> are shown over <paramref name="output"/>: its mouse and keyboard
    /// go to them from the next frame on.</summary>
    public void Show(SceneOverlay overlay, UniverseOutput output)
    {
        lock (_gate)
        {
            _outputs.Add(new OutputOverlay(overlay, output));
        }

        overlay.Output = output;
        // Shown in a window of this process, drags pass between the window and the plates.
        if (overlay.TryGetDragBridge(out var bridge)) bridge.Connect(overlay);
    }

    /// <summary>The overlay is shown no more: what the pointer was over or held in it lets go of it. On the thread the
    /// scene's controls live on.</summary>
    public void Forget(SceneOverlay overlay)
    {
        OutputOverlay forgotten;
        lock (_gate)
        {
            var index = _outputs.FindIndex(output => ReferenceEquals(output.Overlay, overlay));
            if (index < 0)
            {
                return;
            }

            forgotten = _outputs[index];
            _outputs.RemoveAt(index);
        }

        forgotten.LetGo(_ui.UIContext);
        if (overlay.TryGetDragBridge(out var bridge)) bridge.Disconnect();
    }

    /// <inheritdoc />
    /// <remarks>Working as the instance's loop: what the controls do as they answer, answers there.</remarks>
    public void ReadInput()
    {
        lock (_gate)
        {
            _reading.AddRange(_outputs);
        }

        if (_reading.Count == 0)
        {
            return;
        }

        var context = _ui.UIContext;
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context.SynchronizationContext);
        try
        {
            foreach (var output in _reading)
            {
                output.Read(context);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
            _reading.Clear();
        }
    }
}
