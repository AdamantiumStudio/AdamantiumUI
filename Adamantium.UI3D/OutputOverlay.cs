using Adamantium.Multiverse;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>The scene's controls shown over one output (<see cref="SceneControlsInput"/>): its mouse and its keyboard
/// handed to them.</summary>
internal sealed class OutputOverlay(SceneOverlay overlay, UniverseOutput output, IControlsInspection inspection)
{
    private readonly OutputPointer _pointer = new(overlay, output, inspection);
    private readonly OutputKeyboard _keyboard = new(overlay, output);

    public SceneOverlay Overlay => overlay;

    /// <summary>The output it is shown over.</summary>
    public UniverseOutput Output => output;

    /// <summary>Hands the output's pointer, then its keyboard, to the controls. A press beside them takes the instance's
    /// focus away and closes the popups it would close, as a click beside a window's field does.</summary>
    public void Read(IUIContext context)
    {
        _pointer.Read(context.Pointers);
        if (_pointer.PressedBeside)
        {
            overlay.PressedOutside();
        }

        if (_pointer.PressedBeside && context.Focus.Focused is { } focused)
        {
            context.Focus.Release(focused);
        }

        _keyboard.Read(context);
    }

    /// <summary>The overlay forgotten: what the pointer was over or held in it lets go, and a field of it gives up the
    /// focus - shown again, it does not take the keys before it is clicked.</summary>
    public void LetGo(IUIContext context)
    {
        _pointer.LetGo(context.Pointers);
        if (context.Focus.Focused is { } focused && overlay.Holds(focused))
        {
            context.Focus.Release(focused);
        }
    }
}
