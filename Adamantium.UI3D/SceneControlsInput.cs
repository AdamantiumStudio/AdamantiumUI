using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using UniverseModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D;

/// <summary>Hands the mouse over each of a universe's outputs to the scene's controls shown there first, as a platform
/// hands a window's to its content: each frame, before the game, the camera and the tools read it, the output's pointer
/// events go to the instance's pointer, at the overlay's points, as the last frame laid the controls out. What the
/// controls are over or hold, they take (<see cref="InputWormhole.TakePointer"/>). Given to a universe with its instance
/// of the UI (<see cref="UniverseUIBuilder"/>); each output's <see cref="ControlProcessor"/> shows its overlay here.
/// </summary>
internal sealed class SceneControlsInput : IInputOverlay
{
    private readonly IUniverseUI _ui;
    private readonly List<OutputPointer> _outputs = [];
    private readonly Lock _gate = new();
    // The outputs read this frame, copied out of the gate: an overlay may be shown or forgotten from another thread.
    private readonly List<OutputPointer> _reading = [];

    public SceneControlsInput(IUniverseUI ui)
    {
        _ui = ui;
    }

    /// <summary>The controls of <paramref name="overlay"/> are shown over <paramref name="output"/>: its mouse goes to them
    /// from the next frame on.</summary>
    public void Show(SceneOverlay overlay, UniverseOutput output)
    {
        lock (_gate)
        {
            _outputs.Add(new OutputPointer(overlay, output));
        }
    }

    /// <summary>The overlay is shown no more: what the pointer was over or held in it lets go of it. On the thread the
    /// scene's controls live on.</summary>
    public void Forget(SceneOverlay overlay)
    {
        OutputPointer forgotten;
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

        forgotten.LetGo(_ui.UIContext.Pointers);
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
                output.Read(context.Pointers);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
            _reading.Clear();
        }
    }

    // Who a press over the output belongs to until every button is let go.
    private enum PressHolder
    {
        None,
        // Pressed over a control, or while one held the pointer: the controls take the pointer until it is let go.
        Controls,
        // Pressed beside them: the game's drag - the controls see the pointer gone until it is let go.
        Game
    }

    // The mouse over one output, handed to the controls of its overlay.
    private sealed class OutputPointer(SceneOverlay overlay, UniverseOutput output)
    {
        private PressHolder _holder;
        // The buttons held, as the pointer's events carry them.
        private InputModifiers _buttons;
        // Where the pointer last was, in the overlay's points.
        private Vector2<double> _at;
        // Whether the controls were told the pointer is over the overlay: leaving, they are told once.
        private bool _isIn;
        // When the last event happened, for what the controls are told between events.
        private uint _time;

        public SceneOverlay Overlay => overlay;

        public void Read(PointerDevice pointers)
        {
            var input = output.Input;
            if (input == null)
            {
                return;
            }

            // The universe holds the pointer - mouse look, a gizmo turned: the cursor is hidden, no control is under it.
            FollowButtons(pointers, input);
            if (input.IsPointerHeld)
            {
                Leave(pointers, InputModifiers.None, _time);
                return;
            }

            var taken = false;
            // A frame the game held a press in is the game's: its release too, wherever it was let go.
            var gameHeld = _holder == PressHolder.Game;
            foreach (var e in input.PointerEvents)
            {
                taken |= Hand(pointers, e);
                gameHeld |= _holder == PressHolder.Game;
            }

            // With nothing pressed, the pointer is the controls' while it is over one: no tool hovers what is under it.
            if (taken || _holder == PressHolder.Controls ||
                (_holder == PressHolder.None && !gameHeld && _isIn && IsControlAt(pointers.MousePointer, _at)))
            {
                input.TakePointer();
            }
        }

        // The overlay forgotten: the controls see the pointer gone, and one holding it lets go.
        public void LetGo(PointerDevice pointers)
        {
            Leave(pointers, InputModifiers.None, _time);
            if (IsControl(pointers.MousePointer.Captured))
            {
                pointers.MousePointer.Capture(null);
            }

            _buttons = InputModifiers.None;
            _holder = PressHolder.None;
        }

        // The buttons as the output has them once this frame's events are in: a release the controls were not handed -
        // the input read while the game stood at a breakpoint, or the mouse switched off - ends the press here first.
        private void FollowButtons(PointerDevice pointers, InputWormhole input)
        {
            if (_buttons == InputModifiers.None)
            {
                return;
            }

            var held = _buttons;
            foreach (var e in input.PointerEvents)
            {
                var button = Held(ButtonOf(e.Button));
                held = e.InputType switch
                {
                    InputType.Down => held | button,
                    InputType.Up => held & ~button,
                    _ => held
                };
            }

            if (held == InputModifiers.None || AnyButtonDown(input))
            {
                return;
            }

            if (_holder == PressHolder.Controls)
            {
                pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Cancel, overlay, _at, InputModifiers.None, _time));
            }

            _buttons = InputModifiers.None;
            _holder = PressHolder.None;
        }

        private static bool AnyButtonDown(InputWormhole input) =>
            input.IsMouseButtonDown(UniverseMouseButton.Left) || input.IsMouseButtonDown(UniverseMouseButton.Right) ||
            input.IsMouseButtonDown(UniverseMouseButton.Middle) || input.IsMouseButtonDown(UniverseMouseButton.XButton1) ||
            input.IsMouseButtonDown(UniverseMouseButton.XButton2);

        // Hands one event to the controls; whether it was theirs.
        private bool Hand(PointerDevice pointers, MouseInput e)
        {
            if (e.Position is { } pixel)
            {
                var scale = output.PixelsPerPoint;
                _at = new Vector2<double>(pixel.X / scale, pixel.Y / scale);
            }

            _time = e.Timestamp;
            var keys = KeysOf(e.Modifiers);
            switch (e.InputType)
            {
                case InputType.Move:
                    if (_holder == PressHolder.Game)
                    {
                        return false;
                    }

                    pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Move, overlay, _at, keys | _buttons, e.Timestamp));
                    _isIn = true;
                    return _holder == PressHolder.Controls;

                case InputType.Leave:
                    Leave(pointers, keys, e.Timestamp);
                    return _holder == PressHolder.Controls;

                case InputType.Down when ButtonOf(e.Button) is var button and not MouseButtons.None:
                    if (_holder == PressHolder.None)
                    {
                        _holder = IsControlAt(pointers.MousePointer, _at) ? PressHolder.Controls : PressHolder.Game;
                    }

                    _buttons |= Held(button);
                    if (_holder == PressHolder.Game)
                    {
                        Leave(pointers, keys, e.Timestamp);
                        return false;
                    }

                    pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Down, overlay, _at, keys | _buttons, e.Timestamp)
                    {
                        ChangedButton = button
                    });
                    _isIn = true;
                    return true;

                case InputType.Up when ButtonOf(e.Button) is var button and not MouseButtons.None:
                    _buttons &= ~Held(button);
                    var holder = _holder;
                    if (_buttons == InputModifiers.None)
                    {
                        _holder = PressHolder.None;
                    }

                    if (holder == PressHolder.Game)
                    {
                        // The game's drag let go: the controls see the pointer back where it is.
                        if (_holder == PressHolder.None)
                        {
                            pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Move, overlay, _at, keys, e.Timestamp));
                            _isIn = true;
                        }

                        return false;
                    }

                    pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Up, overlay, _at, keys | _buttons, e.Timestamp)
                    {
                        ChangedButton = button
                    });
                    return holder == PressHolder.Controls;

                case InputType.Wheel:
                    if (_holder == PressHolder.Game)
                    {
                        return false;
                    }

                    pointers.ProcessEvent(new RawPointerWheelEventArgs(e.WheelDelta, overlay, _at, keys | _buttons, e.Timestamp));
                    return _holder == PressHolder.Controls || IsControl(PointerDevice.HitTestTopmost(overlay, _at));

                default:
                    return false;
            }
        }

        private void Leave(PointerDevice pointers, InputModifiers keys, uint timestamp)
        {
            if (!_isIn)
            {
                return;
            }

            _isIn = false;
            // Already over another output's controls - read before this one this frame: its hover stays.
            if (pointers.MousePointer.HoverRoot is { } over && !ReferenceEquals(over, overlay))
            {
                return;
            }

            pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.LeaveWindow, overlay, _at, keys | _buttons, timestamp));
        }

        // Whether a press at the point reaches a control: one holds the pointer, or one is under it.
        private bool IsControlAt(Pointer pointer, Vector2<double> at) =>
            IsControl(pointer.Captured) || IsControl(PointerDevice.HitTestTopmost(overlay, at));

        // Whether the element is a control of this overlay: under it, not the overlay itself.
        private bool IsControl(IInputComponent element)
        {
            for (var parent = (element as IUIComponent)?.VisualParent; parent != null; parent = parent.VisualParent)
            {
                if (ReferenceEquals(parent, overlay))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static MouseButtons ButtonOf(UniverseMouseButton button) => button switch
    {
        UniverseMouseButton.Left => MouseButtons.Left,
        UniverseMouseButton.Right => MouseButtons.Right,
        UniverseMouseButton.Middle => MouseButtons.Middle,
        UniverseMouseButton.XButton1 => MouseButtons.XButton1,
        UniverseMouseButton.XButton2 => MouseButtons.XButton2,
        _ => MouseButtons.None
    };

    // A button held, as the pointer's modifiers say it.
    private static InputModifiers Held(MouseButtons button) => button switch
    {
        MouseButtons.Left => InputModifiers.LeftMouseButton,
        MouseButtons.Right => InputModifiers.RightMouseButton,
        MouseButtons.Middle => InputModifiers.MiddleMouseButton,
        MouseButtons.XButton1 => InputModifiers.X1MouseButton,
        MouseButtons.XButton2 => InputModifiers.X2MouseButton,
        _ => InputModifiers.None
    };

    // As the panel the universe is shown in took them (UniverseInputListener): Control is Command on a Mac.
    private static InputModifiers KeysOf(UniverseModifierKeys keys)
    {
        var modifiers = InputModifiers.None;
        if ((keys & UniverseModifierKeys.Alt) != 0)
        {
            modifiers |= InputModifiers.LeftAlt;
        }

        if ((keys & UniverseModifierKeys.Control) != 0)
        {
            modifiers |= InputModifiers.LeftControl;
        }

        if ((keys & UniverseModifierKeys.Shift) != 0)
        {
            modifiers |= InputModifiers.LeftShift;
        }

        if ((keys & UniverseModifierKeys.Meta) != 0)
        {
            modifiers |= InputModifiers.LeftWindows;
        }

        return modifiers;
    }
}
