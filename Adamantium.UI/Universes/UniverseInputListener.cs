using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;
using UniverseMouseButton = Adamantium.Multiverse.Input.MouseButton;
using UniverseModifierKeys = Adamantium.Multiverse.Input.ModifierKeys;

namespace Adamantium.UI.Universes;

/// <summary>Listens to the keys, text, mouse and gestures of the element a universe is shown in, translates them to the
/// engine's input and gives them to its <see cref="IUniverseInputTarget"/> - a universe in this process or in another.
/// </summary>
internal sealed class UniverseInputListener : IDisposable
{
    internal static readonly Dictionary<MouseButtons, UniverseMouseButton> MouseTranslationKeys;

    private readonly IInputComponent _component;
    private readonly IUniverseInputTarget _target;

    // Whether the mouse is in the universe now: over the element itself or held by it - not over an element laid on it.
    private bool _isMouseIn;
    private readonly HashSet<UniverseMouseButton> _pressed = [];

    static UniverseInputListener()
    {
        MouseTranslationKeys = new Dictionary<MouseButtons, UniverseMouseButton>();
        MouseTranslationKeys[MouseButtons.Left] = UniverseMouseButton.Left;
        MouseTranslationKeys[MouseButtons.Middle] = UniverseMouseButton.Middle;
        MouseTranslationKeys[MouseButtons.Right] = UniverseMouseButton.Right;
        MouseTranslationKeys[MouseButtons.None] = UniverseMouseButton.None;
        MouseTranslationKeys[MouseButtons.XButton1] = UniverseMouseButton.XButton1;
        MouseTranslationKeys[MouseButtons.XButton2] = UniverseMouseButton.XButton2;
    }

    public UniverseInputListener(IInputComponent component, IUniverseInputTarget target)
    {
        _component = component;
        _target = target;
        // Handled ones too: a modifier key is state the universe has to know - Alt with a drag orbits a camera - even
        // when the ribbon has taken the key for its key tips.
        component.AddHandler(Keyboard.KeyDownEvent, new KeyEventHandler(OnKeyDown), handledEventsToo: true);
        component.AddHandler(Keyboard.KeyUpEvent, new KeyEventHandler(OnKeyUp), handledEventsToo: true);
        component.TextInput += OnTextInput;
        component.AddHandler(Keyboard.TextCompositionStartedEvent, new TextCompositionEventHandler(OnCompositionStarted));
        component.AddHandler(Keyboard.TextCompositionChangedEvent, new TextCompositionEventHandler(OnCompositionChanged));
        component.AddHandler(Keyboard.TextCompositionEndedEvent, new TextCompositionEventHandler(OnCompositionEnded));
        component.PointerPressed += OnPointerPressed;
        // Handled ones too: a button the universe saw go down has to come up there, whatever else took its release.
        component.AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnPointerReleased),
            handledEventsToo: true);
        component.PointerWheelChanged += OnPointerWheelChanged;
        component.PointerMoved += OnPointerMoved;
        component.PointerExited += OnPointerExited;
        component.PointerCaptureLost += OnPointerCaptureLost;
        component.RawMouseMove += OnRawMouseMove;
        component.SetValue(Gestures.IsManipulationEnabledProperty, true, ValuePriority.Default);
        component.SetValue(Gestures.IsTrackpadPanEnabledProperty, true, ValuePriority.Default);
        component.AddHandler(Gestures.ManipulationEvent, new ManipulationEventHandler(OnManipulation));
        component.AddHandler(PointerEvents.PointerCanceledEvent, new PointerEventHandler(OnPointerCanceled),
            handledEventsToo: true);
    }

    public void Dispose()
    {
        _component.RemoveHandler(Keyboard.KeyDownEvent, new KeyEventHandler(OnKeyDown));
        _component.RemoveHandler(Keyboard.KeyUpEvent, new KeyEventHandler(OnKeyUp));
        _component.TextInput -= OnTextInput;
        _component.RemoveHandler(Keyboard.TextCompositionStartedEvent, new TextCompositionEventHandler(OnCompositionStarted));
        _component.RemoveHandler(Keyboard.TextCompositionChangedEvent, new TextCompositionEventHandler(OnCompositionChanged));
        _component.RemoveHandler(Keyboard.TextCompositionEndedEvent, new TextCompositionEventHandler(OnCompositionEnded));
        _component.PointerPressed -= OnPointerPressed;
        _component.RemoveHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnPointerReleased));
        _component.PointerWheelChanged -= OnPointerWheelChanged;
        _component.PointerMoved -= OnPointerMoved;
        _component.PointerExited -= OnPointerExited;
        _component.PointerCaptureLost -= OnPointerCaptureLost;
        _component.RawMouseMove -= OnRawMouseMove;
        _component.ClearValue(Gestures.IsManipulationEnabledProperty, ValuePriority.Default);
        _component.ClearValue(Gestures.IsTrackpadPanEnabledProperty, ValuePriority.Default);
        _component.RemoveHandler(Gestures.ManipulationEvent, new ManipulationEventHandler(OnManipulation));
        _component.RemoveHandler(PointerEvents.PointerCanceledEvent, new PointerEventHandler(OnPointerCanceled));
    }

    private void OnPointerCanceled(object sender, PointerEventArgs e)
    {
        _pressed.Clear();
        if (e.Properties.IsLeftButtonPressed)
        {
            _target.TakeMouseInput(Event(e, InputType.Up, UniverseMouseButton.Left));
        }

        if (e.Properties.IsRightButtonPressed)
        {
            _target.TakeMouseInput(Event(e, InputType.Up, UniverseMouseButton.Right));
        }
    }

    private void OnManipulation(object sender, ManipulationEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, _component))
        {
            return;
        }

        if (e.State != ManipulationState.Delta)
        {
            // Its last steps may have named a key let go meanwhile: nothing else would let it go now.
            if (e.State == ManipulationState.Completed)
            {
                LetGoModifiersBut(HeldOnTheKeyboard);
            }

            return;
        }

        if (e.Translation != Vector2<double>.Zero)
        {
            FollowModifiersOfAPan(e.Modifiers);
        }

        _target.TakeGestureInput(new GestureInput
        {
            Translation = new Vector2F((float)e.Translation.X, (float)e.Translation.Y) * _target.PixelsPerPoint,
            Scale = (float)e.Scale,
            Rotation = (float)e.Rotation
        });
        e.Handled = true;
    }

    // Alt with a pan orbits too, and Shift slides. A gesture does not press the view, so it is focused here, for their
    // release to come to it; in a window that is not active the keyboard is not its.
    private void FollowModifiersOfAPan(InputModifiers modifiers)
    {
        const InputModifiers steering = InputModifiers.LeftAlt | InputModifiers.RightAlt |
                                        InputModifiers.LeftShift | InputModifiers.RightShift;
        if ((modifiers & steering) != 0 && _component.RootVisual?.Window is { IsActive: true } &&
            (_component.IsKeyboardFocused || _component.Focus()))
        {
            HoldModifiers(modifiers);
        }

        LetGoModifiersBut(modifiers | HeldOnTheKeyboard);
    }

    private InputModifiers HeldOnTheKeyboard => _component.UIContext?.Keyboard.Modifiers ?? InputModifiers.None;

    private void OnRawMouseMove(object sender, UnboundMouseEventArgs e)
    {
        _target.TakeMouseInput(new MouseInput { InputType = InputType.RawDelta, Delta = e.Delta.As<float>() });
    }

    private void OnPointerWheelChanged(object sender, PointerWheelEventArgs e)
    {
        if (!_target.IsUniverseInput(e))
        {
            return;
        }

        _isMouseIn |= e.Pointer?.Type == PointerType.Mouse;
        _target.TakeMouseInput(Event(e, InputType.Wheel, UniverseMouseButton.None) with { WheelDelta = e.Delta });
    }

    // The mouse's moves and leaving: a finger's and a pen's are not the mouse's. Over an element laid on this one the
    // mouse is not in the universe: it leaves, and comes back as it moves off.
    private void OnPointerMoved(object sender, PointerEventArgs e)
    {
        if (e.Pointer?.Type != PointerType.Mouse)
        {
            return;
        }

        if (!_target.IsUniverseInput(e))
        {
            Leave(e);
            return;
        }

        _isMouseIn = true;
        _target.TakeMouseInput(Event(e, InputType.Move, UniverseMouseButton.None));
    }

    // Held by the element, the pointer still reaches the universe wherever it goes.
    private void OnPointerExited(object sender, PointerEventArgs e)
    {
        if (e.Pointer?.Type != PointerType.Mouse || ReferenceEquals(e.Pointer.Captured, _component))
        {
            return;
        }

        Leave(e);
    }

    // Let go where the element is no longer under it - out of the window, say: it left while held, so leaves now.
    private void OnPointerCaptureLost(object sender, PointerEventArgs e)
    {
        if (e.Pointer?.Type != PointerType.Mouse || _component.IsPointerDirectlyOver)
        {
            return;
        }

        Leave(e);
    }

    private void Leave(PointerEventArgs e)
    {
        if (!_isMouseIn)
        {
            return;
        }

        _isMouseIn = false;
        _target.TakeMouseInput(new MouseInput
        {
            InputType = InputType.Leave,
            Button = UniverseMouseButton.None,
            Modifiers = UniverseKeys.ModifierKeysOf(e.Modifiers),
            Timestamp = e.Timestamp
        });
    }

    private void OnPointerReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!MouseTranslationKeys.TryGetValue(e.ChangedButton, out var button))
        {
            return;
        }

        // One taken elsewhere comes only for a button the universe saw go down: a click on a button laid on it is not its.
        if (!_pressed.Remove(button) && e.Handled)
        {
            return;
        }

        _target.TakeMouseInput(Event(e, InputType.Up, button));
    }

    // Where it happened, in the surface's pixels: the universe reads the pointer a frame later, by when it may be
    // elsewhere - or, under automation, never moved there at all. Off the tree the element has no place to say.
    private MouseInput Event(PointerEventArgs e, InputType type, UniverseMouseButton button)
    {
        Vector2F? position = null;
        if (_component.IsAttachedToVisualTree)
        {
            var at = e.GetPosition(_component);
            position = new Vector2F((float)at.X, (float)at.Y) * _target.PixelsPerPoint;
        }

        return new MouseInput
        {
            InputType = type,
            Button = button,
            Position = position,
            Modifiers = UniverseKeys.ModifierKeysOf(e.Modifiers),
            Timestamp = e.Timestamp
        };
    }

    private void OnPointerPressed(object sender, PointerPressedEventArgs e)
    {
        if (!_target.IsUniverseInput(e) || !MouseTranslationKeys.TryGetValue(e.ChangedButton, out var button))
        {
            return;
        }

        HoldModifiers(e.Modifiers);
        LetGoModifiersBut(e.Modifiers | HeldOnTheKeyboard);
        _isMouseIn |= e.Pointer?.Type == PointerType.Mouse;
        _pressed.Add(button);
        _target.TakeMouseInput(Event(e, InputType.Down, button) with { ClickCount = e.ClickCount });
    }

    // The modifiers held as the button goes down reach the universe whoever had the keyboard when they went down - Alt
    // pressed over the hierarchy, then the right button over the view, orbits. The press focuses the view, so their
    // release comes to it.
    private void HoldModifiers(InputModifiers modifiers)
    {
        HoldModifier(modifiers, InputModifiers.LeftAlt, Keys.LeftAlt);
        HoldModifier(modifiers, InputModifiers.RightAlt, Keys.RightAlt);
        HoldModifier(modifiers, InputModifiers.LeftControl, Keys.LeftControl);
        HoldModifier(modifiers, InputModifiers.RightControl, Keys.RightControl);
        HoldModifier(modifiers, InputModifiers.LeftShift, Keys.LeftShift);
        HoldModifier(modifiers, InputModifiers.RightShift, Keys.RightShift);
    }

    private void HoldModifier(InputModifiers modifiers, InputModifiers modifier, Keys key)
    {
        if ((modifiers & modifier) != 0 && !_target.IsKeyDown(key))
        {
            _target.TakeKeyboardInput(new KeyboardInput { Key = key, InputType = InputType.Down });
        }
    }

    // A modifier the universe still holds that is up - its release went to another window, or the other side's key came
    // up for it - is let go: Alt left down would turn every pan into an orbit.
    private void LetGoModifiersBut(InputModifiers held)
    {
        LetGoModifier(held, InputModifiers.LeftAlt, Keys.LeftAlt);
        LetGoModifier(held, InputModifiers.RightAlt, Keys.RightAlt);
        LetGoModifier(held, InputModifiers.LeftControl, Keys.LeftControl);
        LetGoModifier(held, InputModifiers.RightControl, Keys.RightControl);
        LetGoModifier(held, InputModifiers.LeftShift, Keys.LeftShift);
        LetGoModifier(held, InputModifiers.RightShift, Keys.RightShift);
    }

    private void LetGoModifier(InputModifiers held, InputModifiers modifier, Keys key)
    {
        if ((held & modifier) == 0 && _target.IsKeyDown(key))
        {
            _target.TakeKeyboardInput(new KeyboardInput { Key = key, InputType = InputType.Up });
        }
    }

    // A key as the universe's input carries it: its place and what the layout makes of it, the modifiers held, whether
    // the system repeats it, and when.
    private static KeyboardInput KeyEvent(KeyEventArgs e, Keys key, InputType type) => new()
    {
        Key = key,
        LayoutKey = UniverseKeys.Translations.TryGetValue(e.Key, out var layoutKey) ? layoutKey : Keys.None,
        InputType = type,
        Modifiers = UniverseKeys.ModifierKeysOf(e.Modifiers),
        IsRepeat = type == InputType.Down && e.IsRepeated,
        Timestamp = e.Timestamp
    };

    // A key let go reaches the universe whoever handled it: one it saw go down would otherwise stay down there.
    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (!UniverseKeys.TryTranslate(e.Key, e.PhysicalKey, out var key))
        {
            return;
        }

        _target.TakeKeyboardInput(KeyEvent(e, key, InputType.Up));
        if (e.Key.IsModifier())
        {
            // Not this one again: the universe takes its release on its next frame, and says till then it is down.
            LetGoModifiersBut(e.Modifiers | HeldOnTheKeyboard | ModifierOf(key));
        }
    }

    private static InputModifiers ModifierOf(Keys key) => key switch
    {
        Keys.LeftAlt => InputModifiers.LeftAlt,
        Keys.RightAlt => InputModifiers.RightAlt,
        Keys.LeftControl => InputModifiers.LeftControl,
        Keys.RightControl => InputModifiers.RightControl,
        Keys.LeftShift => InputModifiers.LeftShift,
        Keys.RightShift => InputModifiers.RightShift,
        _ => InputModifiers.None
    };

    private void OnTextInput(object sender, TextInputEventArgs e)
    {
        if (!_target.IsUniverseInput(e))
        {
            return;
        }

        _target.TakeText(e.Text);
    }

    private void OnCompositionStarted(object sender, TextCompositionEventArgs e) =>
        TakeComposition(e, InputType.CompositionStarted);

    private void OnCompositionChanged(object sender, TextCompositionEventArgs e) =>
        TakeComposition(e, InputType.CompositionChanged);

    private void OnCompositionEnded(object sender, TextCompositionEventArgs e) =>
        TakeComposition(e, InputType.CompositionEnded);

    // What an input method composes goes in with the keys, in order, for a field of the universe to show.
    private void TakeComposition(TextCompositionEventArgs e, InputType type)
    {
        if (!_target.IsUniverseInput(e))
        {
            return;
        }

        _target.TakeKeyboardInput(new KeyboardInput
        {
            InputType = type, Text = e.Text, CursorPosition = e.CursorPosition, IsShownBySystem = e.IsShownBySystem
        });
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if ((e.Handled && !e.Key.IsModifier()) || !_target.IsUniverseInput(e) || !UniverseKeys.TryTranslate(e.Key, e.PhysicalKey, out var key))
        {
            return;
        }

        _target.TakeKeyboardInput(KeyEvent(e, key, InputType.Down));
        if (_target.IsKeyboardTakenInside || (_target.TakesKeyboard && _target.SpendsKey(e)))
        {
            e.Handled = true;
        }
    }
}
