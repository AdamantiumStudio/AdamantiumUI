using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Universes;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;

namespace Adamantium.UI3D;

/// <summary>The mouse over one output, handed to the controls of its overlay (<see cref="SceneControlsInput"/>).</summary>
internal sealed class OutputPointer
{
    private readonly SceneOverlay _overlay;
    private readonly UniverseOutput _output;
    private readonly IControlsInspection _inspection;
    // The control the pointer frames while the inspection picks: the pointer stays off the game while it rests there.
    private IUIComponent _pointed;
    // Sees the wheel's event reach the overlay, handled or not: whether a control used it.
    private readonly PointerWheelEventHandler _wheelSeen;
    private PressHolder _holder;
    // The buttons held, as the pointer's events carry them.
    private InputModifiers _buttons;
    // Where the pointer last was, in the overlay's points.
    private Vector2<double> _at;
    // Whether the controls were told the pointer is over the overlay: leaving, they are told once.
    private bool _isIn;
    // When the last event happened, for what the controls are told between events.
    private uint _time;
    // Whether a control used the wheel turned last: a list scrolled, a value stepped.
    private bool _wheelUsed;
    // Whether this frame's wheel is the controls'.
    private bool _wheelTaken;

    /// <summary>Listens to the overlay for the wheel's events, handled or not; while <paramref name="inspection"/> picks,
    /// the pointer frames and chooses the controls instead of reaching them.</summary>
    public OutputPointer(SceneOverlay overlay, UniverseOutput output, IControlsInspection inspection)
    {
        _overlay = overlay;
        _output = output;
        _inspection = inspection;
        _wheelSeen = (_, args) => _wheelUsed |= args.Handled;
        overlay.AddHandler(PointerEvents.PointerWheelChangedEvent, _wheelSeen, handledEventsToo: true);
    }

    public SceneOverlay Overlay => _overlay;

    /// <summary>Whether this frame a press went down beside the controls: the game's.</summary>
    public bool PressedBeside { get; private set; }

    public void Read(PointerDevice pointers)
    {
        PressedBeside = false;
        var input = _output.Input;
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

        // A press the inspection took stays its own to the release, picking or not.
        if (_inspection.IsPicking || _holder == PressHolder.Inspection)
        {
            Pick(pointers, input);
            return;
        }

        _pointed = null;
        var taken = false;
        _wheelTaken = false;
        // A frame the game held a press in is the game's: its release too, wherever it was let go.
        var gameHeld = _holder == PressHolder.Game;
        foreach (var e in input.PointerEvents)
        {
            taken |= Hand(pointers, e);
            gameHeld |= _holder == PressHolder.Game;
        }

        // What is drawn on top came under a still pointer, or a drag of a control was let go on it: no control shows
        // hovered there.
        var resting = _holder == PressHolder.None && _isIn;
        if (resting && IsUnderTopLayer(_at))
        {
            Leave(pointers, InputModifiers.None, _time);
            resting = false;
        }

        // With nothing pressed, the pointer is the controls' while it is over one: no tool hovers what is under it.
        if (taken || _holder == PressHolder.Controls || (resting && !gameHeld && IsControlAt(pointers.MousePointer, _at)))
        {
            input.TakePointer();
        }

        // The wheel only where a control used it: over a button or a name, the camera zooms on.
        if (_wheelTaken)
        {
            input.TakeWheel();
        }
    }

    // While the inspection picks: the controls let go of the pointer, and its events frame and choose them instead.
    private void Pick(PointerDevice pointers, InputWormhole input)
    {
        if (_holder == PressHolder.Controls)
        {
            pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Cancel, _overlay, _at, InputModifiers.None, _time));
            _buttons = InputModifiers.None;
            _holder = PressHolder.None;
        }

        Leave(pointers, InputModifiers.None, _time);
        if (IsControl(pointers.MousePointer.Captured))
        {
            pointers.MousePointer.Capture(null);
        }

        var taken = false;
        foreach (var e in input.PointerEvents)
        {
            taken |= PickWith(e);
        }

        // Resting over a control, the pointer is the inspection's: no tool hovers what is under it.
        if (taken || _pointed != null || _holder == PressHolder.Inspection)
        {
            input.TakePointer();
        }
    }

    // One event while picking; whether it was the inspection's. Over the controls neither they nor the game see it.
    private bool PickWith(MouseInput e)
    {
        if (e.Position is { } pixel)
        {
            var scale = _output.PixelsPerPoint;
            _at = new Vector2<double>(pixel.X / scale, pixel.Y / scale);
        }

        _time = e.Timestamp;
        switch (e.InputType)
        {
            case InputType.Move when _holder == PressHolder.None:
                Point(ControlAt(_at));
                return _pointed != null;

            case InputType.Move:
                return _holder == PressHolder.Inspection;

            case InputType.Leave:
                Point(null);
                return _holder == PressHolder.Inspection;

            case InputType.Down when ButtonOf(e.Button) is var button and not MouseButtons.None:
                if (_holder == PressHolder.None)
                {
                    var control = ControlAt(_at);
                    _holder = control != null ? PressHolder.Inspection : PressHolder.Game;
                    PressedBeside = _holder == PressHolder.Game;
                    if (control != null && button == MouseButtons.Left)
                    {
                        _inspection.Choose(control);
                    }
                }

                _buttons |= Held(button);
                return _holder == PressHolder.Inspection;

            case InputType.Up when ButtonOf(e.Button) is var button and not MouseButtons.None:
                _buttons &= ~Held(button);
                var holder = _holder;
                if (_buttons == InputModifiers.None)
                {
                    _holder = PressHolder.None;
                }

                return holder == PressHolder.Inspection;

            default:
                return false;
        }
    }

    // The pointer framing the control, or none for null.
    private void Point(IUIComponent control)
    {
        if (!ReferenceEquals(control, _pointed))
        {
            _pointed = control;
            _inspection.Hover(control);
        }
    }

    // The control a press at the point would reach; null for none there, or under what is drawn on top.
    private IUIComponent ControlAt(Vector2<double> at) =>
        !IsUnderTopLayer(at) && PointerDevice.HitTestTopmost(_overlay, at) is { } hit && IsControl(hit) ? hit : null;

    // The overlay forgotten: the controls see the pointer gone, and one holding it lets go.
    public void LetGo(PointerDevice pointers)
    {
        _overlay.RemoveHandler(PointerEvents.PointerWheelChangedEvent, _wheelSeen);
        Point(null);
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
            pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Cancel, _overlay, _at, InputModifiers.None, _time));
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
            var scale = _output.PixelsPerPoint;
            _at = new Vector2<double>(pixel.X / scale, pixel.Y / scale);
        }

        _time = e.Timestamp;
        var keys = UniverseKeys.ModifiersOf(e.Modifiers);
        switch (e.InputType)
        {
            case InputType.Move:
                if (_holder == PressHolder.Game)
                {
                    return false;
                }

                // Under what is drawn on top, no control shows hovered: it is not seen there.
                if (_holder == PressHolder.None && IsUnderTopLayer(_at))
                {
                    Leave(pointers, keys, e.Timestamp);
                    return false;
                }

                pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Move, _overlay, _at, keys | _buttons, e.Timestamp));
                _isIn = true;
                return _holder == PressHolder.Controls;

            case InputType.Leave:
                Leave(pointers, keys, e.Timestamp);
                return _holder == PressHolder.Controls;

            case InputType.Down when ButtonOf(e.Button) is var button and not MouseButtons.None:
                if (_holder == PressHolder.None)
                {
                    _holder = IsControlAt(pointers.MousePointer, _at) ? PressHolder.Controls : PressHolder.Game;
                    PressedBeside = _holder == PressHolder.Game;
                }

                _buttons |= Held(button);
                if (_holder == PressHolder.Game)
                {
                    Leave(pointers, keys, e.Timestamp);
                    return false;
                }

                pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Down, _overlay, _at, keys | _buttons, e.Timestamp)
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
                    // The game's drag let go: the controls see the pointer back where it is, unless under what is on top.
                    if (_holder == PressHolder.None && !IsUnderTopLayer(_at))
                    {
                        pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Move, _overlay, _at, keys, e.Timestamp));
                        _isIn = true;
                    }

                    return false;
                }

                pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.Up, _overlay, _at, keys | _buttons, e.Timestamp)
                {
                    ChangedButton = button
                });
                return holder == PressHolder.Controls;

            case InputType.Wheel:
                // Under what is drawn on top the wheel is not the controls': a list hidden there does not scroll.
                if (_holder == PressHolder.Game || (_holder == PressHolder.None && IsUnderTopLayer(_at)))
                {
                    return false;
                }

                _wheelUsed = false;
                pointers.ProcessEvent(new RawPointerWheelEventArgs(e.WheelDelta, _overlay, _at, keys | _buttons, e.Timestamp));
                _wheelTaken |= _wheelUsed || _holder == PressHolder.Controls;
                return false;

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
        if (pointers.MousePointer.HoverRoot is { } over && !ReferenceEquals(over, _overlay))
        {
            return;
        }

        pointers.ProcessEvent(new RawPointerEventArgs(RawPointerEventType.LeaveWindow, _overlay, _at, keys | _buttons, timestamp));
    }

    // Whether a press at the point reaches a control: one holds the pointer, or one is under it and nothing drawn on top.
    private bool IsControlAt(Pointer pointer, Vector2<double> at) =>
        IsControl(pointer.Captured) || (!IsUnderTopLayer(at) && IsControl(PointerDevice.HitTestTopmost(_overlay, at)));

    // Whether what the universe draws over the controls - the orientation cube - covers the point: there it is its.
    private bool IsUnderTopLayer(Vector2<double> at)
    {
        if (_output.Universe is not { } universe)
        {
            return false;
        }

        var scale = _output.PixelsPerPoint;
        var pixel = new Vector2F((float)(at.X * scale), (float)(at.Y * scale));
        foreach (var layer in universe.EntityWorld.GetServices<ITopLayer>())
        {
            if (layer.Covers(_output, pixel))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsControl(IInputComponent element) => _overlay.Holds(element);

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
}
