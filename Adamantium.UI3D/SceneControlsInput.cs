using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>Hands the mouse and the keyboard of each of a universe's outputs to the scene's controls shown there first, as
/// a platform hands a window's to its content: each frame, before the game, the camera and the tools read it, the output's
/// pointer events go to the instance's pointer, at the overlay's points, as the last frame laid the controls out, and its
/// keys and text to the instance's focus while it is on one of them. What the controls are over or hold, they take
/// (<see cref="InputWormhole.TakePointer"/>), and the keyboard while they have the focus
/// (<see cref="InputWormhole.TakeKeyboard"/>). Given to a universe with its instance
/// of the UI (<see cref="UniverseUIBuilder"/>); each output's <see cref="ControlProcessor"/> shows its overlay here.
/// </summary>
internal sealed class SceneControlsInput : IInputOverlay, IControlsPicking
{
    private readonly IUniverseUI _ui;
    private readonly IControlsInspection _inspection;
    private readonly List<OutputOverlay> _outputs = [];
    private readonly Lock _gate = new();
    // The outputs read this frame, copied out of the gate: an overlay may be shown or forgotten from another thread.
    private readonly List<OutputOverlay> _reading = [];

    /// <summary>While <paramref name="inspection"/> picks, the pointer over the controls frames and chooses them there.
    /// </summary>
    public SceneControlsInput(IUniverseUI ui, IControlsInspection inspection)
    {
        _ui = ui;
        _inspection = inspection;
    }

    /// <summary>The controls of <paramref name="overlay"/> are shown over <paramref name="output"/>: its mouse and keyboard
    /// go to them from the next frame on.</summary>
    public void Show(SceneOverlay overlay, UniverseOutput output)
    {
        lock (_gate)
        {
            _outputs.Add(new OutputOverlay(overlay, output, _inspection));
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
    /// <remarks>On the universe's thread, where the plates were laid out. A plate standing for a stack is none to pick: a
    /// press on it, or on what it opens, is its own, to tell which of them is meant.</remarks>
    public bool TryPickAt(CameraBase camera, Vector2F pixel, out Entity entity)
    {
        if (TryFindShownOn(camera, out var shown)
            && shown.Overlay.TryGetPlateAt(PointOf(shown.Output, pixel), out var plate)
            && plate.StackedRoots.Count == 0)
        {
            entity = plate.Anchor;
            return true;
        }

        entity = default;
        return false;
    }

    /// <inheritdoc />
    public void PickIn(CameraBase camera, Vector2F min, Vector2F max, bool crossing, List<Entity> into)
    {
        if (TryFindShownOn(camera, out var shown))
        {
            shown.Overlay.CollectAnchorsIn(new Rect(PointOf(shown.Output, min), PointOf(shown.Output, max)), crossing,
                into);
        }
    }

    // The controls shown over the output the camera looks through.
    private bool TryFindShownOn(CameraBase camera, out OutputOverlay shown)
    {
        lock (_gate)
        {
            shown = _outputs.Find(output => ReferenceEquals(output.Output.Camera, camera));
        }

        return shown != null;
    }

    // A pixel of the output at the overlay's points.
    private static Vector2<double> PointOf(UniverseOutput output, Vector2F pixel) =>
        new(pixel.X / output.PixelsPerPoint, pixel.Y / output.PixelsPerPoint);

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
