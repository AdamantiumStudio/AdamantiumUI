using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Universes;

namespace Adamantium.UI3D;

/// <summary>The keyboard of one output, handed to the controls of its overlay while one of them has the instance's focus -
/// a field of a plate clicked: its keys and text go there, and the game and the camera read none - and while a drag of
/// the instance is in flight from this overlay, when the overlay hears them if nothing of it has the focus.</summary>
internal sealed class OutputKeyboard(SceneOverlay overlay, UniverseOutput output)
{
    public void Read(IUIContext context)
    {
        if (output.Input is not { } input || !(overlay.Holds(context.Focus.Focused) || DragsHere(context)))
        {
            return;
        }

        foreach (var e in input.KeyboardEvents)
        {
            Hand(context.Keyboard, e, overlay);
        }

        // Every frame the focus is here, not only those with events: a key held for the camera moves it no more.
        input.TakeKeyboard();
    }

    // A drag of the instance in flight from this overlay: its source holds the mouse.
    private bool DragsHere(IUIContext context) =>
        context.Drag.IsDragging && overlay.Holds(context.Pointers.MousePointer.Captured);

    private static void Hand(KeyboardDevice keyboard, KeyboardInput e, IInputComponent fallback)
    {
        var modifiers = UniverseKeys.ModifiersOf(e.Modifiers);
        switch (e.InputType)
        {
            case InputType.Text when !string.IsNullOrEmpty(e.Text):
                keyboard.ProcessEvent(new RawTextInputEventArgs(e.Text, modifiers, e.Timestamp), fallback);
                break;

            case InputType.CompositionStarted or InputType.CompositionChanged or InputType.CompositionEnded:
                var type = e.InputType switch
                {
                    InputType.CompositionStarted => RawTextCompositionEventType.Started,
                    InputType.CompositionChanged => RawTextCompositionEventType.Changed,
                    _ => RawTextCompositionEventType.Ended
                };
                keyboard.ProcessEvent(new RawTextCompositionEventArgs(type, e.Text ?? string.Empty, e.CursorPosition,
                    modifiers, e.Timestamp) { IsShownBySystem = e.IsShownBySystem }, fallback);
                break;

            case InputType.Down or InputType.Up
                when UniverseKeys.TryTranslate(e.LayoutKey == Keys.None ? e.Key : e.LayoutKey, out var key):
                var down = e.InputType == InputType.Down;
                var press = new KeyPressInfo
                {
                    PreviousState = down && !e.IsRepeat ? KeyState.Up : KeyState.Down,
                    RepeatCount = e.IsRepeat ? 1 : 0,
                    PhysicalKey = (uint)e.Key
                };
                keyboard.ProcessEvent(new RawKeyboardEventArgs(key,
                    down ? RawKeyboardEventType.KeyDown : RawKeyboardEventType.KeyUp, press, modifiers, e.Timestamp), fallback);
                break;
        }
    }
}
