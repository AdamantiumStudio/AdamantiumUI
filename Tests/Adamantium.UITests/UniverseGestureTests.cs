using System;
using Adamantium.Core.Events;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Extensions;
using Adamantium.UI.Universes;
using NUnit.Framework;
using GestureEvent = Adamantium.UI.Core.Input.Gestures;

namespace Adamantium.UITests;

/// <summary>A gesture of fingers on the element a universe is shown in reaches the universe's input as the engine reads
/// it: the move in the output's units, the pinch in doublings, the turn in degrees.</summary>
[TestFixture]
public class UniverseGestureTests
{
    private const uint FirstId = 120;

    private Window _window;
    private RenderTargetUniverseOutput _output;
    private TimeSpan _holdingTime;

    [SetUp]
    public void SetUp()
    {
        _holdingTime = GestureEvent.HoldingTime;
        GestureEvent.HoldingTime = TimeSpan.FromHours(1);

        var view = new RenderTargetPanel { Background = Brushes.Gray };
        _window = new Window { UIContext = TreeLoop.Context, Width = 1000, Height = 600, Content = view };
        for (var i = 0; i < 5; i++)
        {
            WindowExtension.UpdateTree(_window);
        }

        var events = new EventAggregator();
        _output = new RenderTargetUniverseOutput(events, new OutputContext(view));
        _output.Input = new InputWormhole(_output, new GamepadHub(new NoGamepadBackend(), events));
    }

    [TearDown]
    public void TearDown()
    {
        Pan(RawTrackpadEventType.Completed, InputModifiers.None);
        TreeLoop.Context.Pointers.MousePointer.Capture(null);
        LetGo(Key.LeftAlt);
        LetGo(Key.RightAlt);
        LetGo(Key.LeftShift);
        _output.Dispose();
        GestureEvent.HoldingTime = _holdingTime;
        TreeLoop.Animations.Reset();
    }

    [Test]
    public void FingersSpreading_ReachTheUniverse_AsAPinch()
    {
        Send(RawPointerEventType.Down, 0, new Vector2<double>(400, 300));
        Send(RawPointerEventType.Down, 1, new Vector2<double>(600, 300));
        for (var step = 1; step <= 5; step++)
        {
            Send(RawPointerEventType.Move, 0, new Vector2<double>(400 - 20 * step, 300));
            Send(RawPointerEventType.Move, 1, new Vector2<double>(600 + 20 * step, 300));
        }

        _output.Input.Update(default);
        Send(RawPointerEventType.Up, 0, new Vector2<double>(300, 300));
        Send(RawPointerEventType.Up, 1, new Vector2<double>(700, 300));

        Assert.Multiple(() =>
        {
            Assert.That(_output.Input.GesturePinch, Is.EqualTo(1).Within(0.02),
                "from 200 apart to 400, recognized on the first step: one doubling");
            Assert.That(_output.Input.GesturePan.Length(), Is.LessThan(1e-3));
            Assert.That(_output.Input.GestureRotation, Is.Zero);
        });
    }

    [Test]
    public void FingersMovingTogether_ReachTheUniverse_AsAPan()
    {
        Send(RawPointerEventType.Down, 0, new Vector2<double>(400, 300));
        Send(RawPointerEventType.Down, 1, new Vector2<double>(600, 300));
        for (var step = 1; step <= 4; step++)
        {
            Send(RawPointerEventType.Move, 0, new Vector2<double>(400 + 10 * step, 300));
            Send(RawPointerEventType.Move, 1, new Vector2<double>(600 + 10 * step, 300));
        }

        _output.Input.Update(default);
        var pan = _output.Input.GesturePan;
        var over = _output.IsPointerOver;
        Send(RawPointerEventType.Up, 0, new Vector2<double>(440, 300));
        Send(RawPointerEventType.Up, 1, new Vector2<double>(640, 300));
        _output.Input.Update(default);

        Assert.Multiple(() =>
        {
            Assert.That(pan, Is.EqualTo(new Vector2F(40, 0) * _output.PixelsPerPoint));
            Assert.That(over, Is.True, "the output holds the fingers, the mouse anywhere");
            Assert.That(_output.Input.IsMouseButtonDown(MouseButton.Left), Is.False,
                "the press the fingers made before the gesture took them is let go");
        });
    }

    // The gesture still says Alt after the key has come up: Alt goes with the gesture, or as the next comes without it.
    [TestCase(true)]
    [TestCase(false)]
    public void AltLetGoWhileTheFingersGoOn_IsNotLeftHeld(bool endIsTold)
    {
        Focus();
        Press(Key.LeftAlt, InputModifiers.LeftAlt);
        Pan(RawTrackpadEventType.Started, InputModifiers.LeftAlt);
        Pan(RawTrackpadEventType.Delta, InputModifiers.LeftAlt);
        _output.Input.Update(default);
        var held = _output.Input.IsKeyDown(Keys.Alt);

        LetGo(Key.LeftAlt);
        _output.Input.Update(default);
        Pan(RawTrackpadEventType.Delta, InputModifiers.LeftAlt);
        _output.Input.Update(default);
        if (endIsTold)
        {
            Pan(RawTrackpadEventType.Completed, InputModifiers.LeftAlt);
        }
        else
        {
            Press(Key.LeftShift, InputModifiers.LeftShift);
            Pan(RawTrackpadEventType.Delta, InputModifiers.LeftShift);
        }

        _output.Input.Update(default);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(_output.Input.IsKeyDown(Keys.Alt), Is.False);
            Assert.That(_output.Input.IsKeyDown(Keys.Shift), Is.EqualTo(!endIsTold));
        });
    }

    // A modifier latched, or set on the event by another program, is no key held on the keyboard: the pan has it still.
    [Test]
    public void AltThatOnlyTheGestureNames_IsHeldWhileItPans()
    {
        _window.SetIsActive(true);
        Pan(RawTrackpadEventType.Started, InputModifiers.LeftAlt);
        Pan(RawTrackpadEventType.Delta, InputModifiers.LeftAlt);
        _output.Input.Update(default);
        var held = _output.Input.IsKeyDown(Keys.Alt);

        Pan(RawTrackpadEventType.Completed, InputModifiers.None);
        _output.Input.Update(default);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(_output.Input.IsKeyDown(Keys.Alt), Is.False);
        });
    }

    [Test]
    public void AModifierLetGo_IsLetGoOnce()
    {
        Focus();
        Press(Key.LeftShift, InputModifiers.LeftShift);
        _output.Input.Update(default);

        LetGo(Key.LeftShift);
        _output.Input.Update(default);

        Assert.That(_output.Input.KeyboardEvents, Has.Exactly(1).Matches<KeyboardInput>(
            input => input.InputType == InputType.Up && input.Key == Keys.LeftShift));
    }

    // An event that does not say which side is the left one's; the key that comes up is the right one.
    [TestCase(false)]
    [TestCase(true)]
    public void TheRightAltLetGo_LeavesNoAltHeld_ThoughTheEventSaidTheLeft(bool byAPress)
    {
        Focus();
        Press(Key.RightAlt, InputModifiers.RightAlt);
        if (byAPress)
        {
            PressTheRightButton(InputModifiers.LeftAlt);
        }
        else
        {
            Pan(RawTrackpadEventType.Started, InputModifiers.LeftAlt);
            Pan(RawTrackpadEventType.Delta, InputModifiers.LeftAlt);
        }

        _output.Input.Update(default);
        LetGo(Key.RightAlt);
        _output.Input.Update(default);

        Assert.That(_output.Input.IsKeyDown(Keys.Alt), Is.False);
    }

    // Alt whose release never came - it went to another window - is let go as the next pan or press comes without it.
    [TestCase(false)]
    [TestCase(true)]
    public void AltWhoseReleaseWasLost_IsLetGo_ByWhatComesNext(bool byAPress)
    {
        Focus();
        _output.Input.OnKeyboardInput(new KeyboardInput { Key = Keys.LeftAlt, InputType = InputType.Down });
        _output.Input.Update(default);
        var held = _output.Input.IsKeyDown(Keys.Alt);

        if (byAPress)
        {
            PressTheRightButton(InputModifiers.None);
        }
        else
        {
            Pan(RawTrackpadEventType.Started, InputModifiers.None);
            Pan(RawTrackpadEventType.Delta, InputModifiers.None);
        }

        _output.Input.Update(default);

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(_output.Input.IsKeyDown(Keys.Alt), Is.False);
        });
    }

    // Shift pressed while another element had the keyboard slides the camera as Alt so pressed orbits it.
    [TestCase(Key.LeftShift, InputModifiers.LeftShift, Keys.Shift)]
    [TestCase(Key.LeftAlt, InputModifiers.LeftAlt, Keys.Alt)]
    public void AModifierPressedElsewhere_IsHeldInTheUniverse_AsTheFingersPan(Key key, InputModifiers modifier,
        Keys held)
    {
        _window.SetIsActive(true);
        Press(key, modifier);
        Pan(RawTrackpadEventType.Started, modifier);
        Pan(RawTrackpadEventType.Delta, modifier);
        _output.Input.Update(default);

        Assert.That(_output.Input.IsKeyDown(held), Is.True);
    }

    private void Focus()
    {
        _window.SetIsActive(true);
        Assert.That(((RenderTargetPanel)_window.Content).Focus(), Is.True);
    }

    private void Press(Key key, InputModifiers modifiers) => SendKey(key, RawKeyboardEventType.KeyDown, modifiers);

    private void LetGo(Key key) => SendKey(key, RawKeyboardEventType.KeyUp, InputModifiers.None);

    private void SendKey(Key key, RawKeyboardEventType type, InputModifiers modifiers) =>
        TreeLoop.Context.Keyboard.ProcessEvent(
            new RawKeyboardEventArgs(key, type, new KeyPressInfo(), modifiers, 0, KeyPressOrigin.Application), _window);

    private void Pan(RawTrackpadEventType type, InputModifiers modifiers) =>
        TreeLoop.Context.Pointers.ProcessTrackpad(new RawTrackpadEventArgs(type, ManipulationKinds.Pan, _window,
            new Vector2<double>(500, 300), modifiers, 0)
        {
            Translation = type == RawTrackpadEventType.Delta ? new Vector2<double>(5, 0) : default
        });

    private void PressTheRightButton(InputModifiers modifiers) =>
        ((RenderTargetPanel)_window.Content).RaiseEvent(new PointerPressedEventArgs(
            TreeLoop.Context.Pointers.MousePointer, MouseButtons.Right, modifiers | InputModifiers.RightMouseButton,
            default)
        {
            RoutedEvent = PointerEvents.PointerPressedEvent
        });

    private void Send(RawPointerEventType type, int finger, Vector2<double> at) =>
        TreeLoop.Context.Pointers.ProcessEvent(new RawPointerEventArgs(type, _window, at, InputModifiers.None, 0)
        {
            PointerId = FirstId + (uint)finger,
            PointerType = PointerType.Touch,
            IsPrimary = finger == 0
        });
}
