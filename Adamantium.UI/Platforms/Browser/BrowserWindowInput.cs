using System;
using System.Runtime.Versioning;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Internals;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>What the user does in one window of the page, handed to its elements while the page waits.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserWindowInput : IDisposable
{
    private static readonly MouseButtons[] Buttons =
        [MouseButtons.Left, MouseButtons.Right, MouseButtons.Middle, MouseButtons.XButton1, MouseButtons.XButton2];

    private readonly IWindow _window;
    private readonly IUIContext _context;
    private readonly BrowserInput _input;
    private readonly BrowserWindowWorker _worker;
    private readonly int _canvas;
    private MouseButtons _pressed;
    private bool _isMouseCaptured;
    private bool? _takesText;
    private Rect _caret;

    public BrowserWindowInput(IWindow window, IUIContext context, BrowserInput input, BrowserWindowWorker worker,
        int canvas)
    {
        _window = window;
        _context = context;
        _input = input;
        _worker = worker;
        _canvas = canvas;
        context.Focus.Moved += OnFocusMoved;
    }

    public void Dispose()
    {
        _context.Focus.Moved -= OnFocusMoved;

        // The canvas will not hear of them coming up: the key that closed the window among them.
        _input.ReleaseAll();
    }

    /// <summary>Hands on what the page tells of; true when an element took it.</summary>
    public bool Take(PageInput input)
    {
        var numbers = BrowserPage.ReadNumbers();
        var words = BrowserPage.ReadWords();
        var isTaken = false;
        _context.Dispatcher.Post(() => isTaken = Hand(input, numbers, words));

        // Moving the page's focus tells of itself and of a composition it ended, though an element or a frame did it.
        if (_input.IsBusy || input is PageInput.FocusGot or PageInput.FocusLost)
        {
            return false;
        }

        _input.IsBusy = true;
        try
        {
            _context.RunAsTheLoop(_context.Dispatcher.Drain);
        }
        finally
        {
            _input.IsBusy = false;
        }

        return isTaken;
    }

    private bool Hand(PageInput input, double[] numbers, string words)
    {
        if (_window.IsClosed)
        {
            return false;
        }

        var isTaken = input switch
        {
            PageInput.Pointer => HandPointer(numbers),
            PageInput.Wheel => HandWheel(numbers),
            PageInput.KeyDown => HandKey(numbers, words, true),
            PageInput.KeyUp => HandKey(numbers, words, false),
            PageInput.Text => HandText(numbers, words),
            PageInput.CompositionStarted => HandComposition(RawTextCompositionEventType.Started, numbers, words),
            PageInput.CompositionChanged => HandComposition(RawTextCompositionEventType.Changed, numbers, words),
            PageInput.CompositionEnded => HandComposition(RawTextCompositionEventType.Ended, numbers, words),
            PageInput.FocusGot => TakeFocus((int)numbers[0]),
            _ => LoseFocus()
        };
        FollowText();
        return isTaken;
    }

    private bool HandPointer(double[] numbers)
    {
        var phase = (PagePointerPhase)(int)numbers[0];
        var type = (PointerType)(int)numbers[5];
        var position = new Vector2<double>(numbers[1], numbers[2]);
        var modifiers = _input.Read((PageModifiers)(int)numbers[3]);
        var time = TimeOf(numbers[4]);
        if (type == PointerType.Mouse)
        {
            HandMouse(phase, position, modifiers, time, (MouseButtons)(int)numbers[7]);
            return false;
        }

        // The mouse has the first number, whatever the browser gave the others.
        var id = unchecked(PointerDevice.MouseId + 1 + (uint)(int)numbers[6]);
        const int barrel = 2;
        const int eraser = 32;
        var held = (int)numbers[7];
        _context.Pointers.ProcessEvent(new RawPointerEventArgs(TypeOf(phase), _window, position, modifiers, time)
        {
            PointerId = id,
            PointerType = type,
            IsPrimary = numbers[12] > 0,
            Properties = new PointerPointProperties
            {
                Pressure = (float)numbers[8],
                XTilt = (float)numbers[9],
                YTilt = (float)numbers[10],
                Twist = (float)numbers[11],
                IsBarrelButtonPressed = type == PointerType.Pen && (held & barrel) != 0,
                IsEraser = type == PointerType.Pen && (held & eraser) != 0,
                ContactRect = type == PointerType.Touch ? new Rect(0, 0, numbers[13], numbers[14]) : Rect.Empty
            }
        });
        foreach (var pointer in _context.Pointers.Pointers)
        {
            if (pointer.Id == id)
            {
                return pointer.Captured != null || pointer.IsManipulating;
            }
        }

        return false;
    }

    private void HandMouse(PagePointerPhase phase, Vector2<double> position, InputModifiers modifiers, uint time,
        MouseButtons pressed)
    {
        _input.MoveMouse(_window.PointToScreen(position), _window.DpiScale.X);
        _input.Held = pressed;
        var carried = _input.Carried;
        if (carried != null && phase != PagePointerPhase.Cancel && pressed.HasFlag(MouseButtons.Left))
        {
            carried.Follow(_input.Position);
            return;
        }

        _input.Carried = null;

        // One pressed outside and brought in is the page's; so are all once the browser takes the mouse away.
        if (_pressed == MouseButtons.None && phase != PagePointerPhase.Down)
        {
            pressed = MouseButtons.None;
        }
        else if (phase == PagePointerPhase.Cancel)
        {
            _pressed = pressed;
        }

        // The page tells of a press while another button is held as of a move: the buttons say what changed.
        var isPressChanged = false;
        foreach (var button in Buttons)
        {
            if ((_pressed & button) == (pressed & button))
            {
                continue;
            }

            isPressChanged = true;
            _pressed ^= button;
            var type = (_pressed & button) != 0 ? RawPointerEventType.Down : RawPointerEventType.Up;
            Raise(type, button);
        }

        if (!isPressChanged || phase is PagePointerPhase.Leave or PagePointerPhase.Cancel)
        {
            Raise(phase == PagePointerPhase.Up ? RawPointerEventType.Move : TypeOf(phase), MouseButtons.None);
        }

        _context.Pointers.SyncOsMouseCapture(_worker, ref _isMouseCaptured);
        carried?.End();

        void Raise(RawPointerEventType type, MouseButtons button) => _context.Pointers.ProcessEvent(
            new RawPointerEventArgs(type, _window, position, modifiers | ModifiersOf(_pressed), time)
            {
                ChangedButton = button
            });
    }

    private bool HandWheel(double[] numbers)
    {
        var position = new Vector2<double>(numbers[0], numbers[1]);
        var modifiers = _input.Read((PageModifiers)(int)numbers[2]) | ModifiersOf(_pressed);
        var time = TimeOf(numbers[3]);

        // To the right is a positive turn here, and a negative one there.
        return Turn(-(int)Math.Round(numbers[4]), true) | Turn((int)Math.Round(numbers[5]), false);

        bool Turn(int delta, bool isHorizontal)
        {
            if (delta == 0)
            {
                return false;
            }

            var turned = new RawPointerWheelEventArgs(delta, _window, position, modifiers, time, isHorizontal);
            _context.Pointers.ProcessEvent(turned);
            return turned.IsHandled;
        }
    }

    private bool HandKey(double[] numbers, string words, bool isDown)
    {
        var end = words.IndexOf('\n');
        var (code, name) = (words[..end], words[(end + 1)..]);
        var key = isDown ? _input.Press(code, name) : _input.Release(code, name);
        var modifiers = _input.Read((PageModifiers)(int)numbers[0]);
        var time = TimeOf(numbers[1]);
        var isRepeated = numbers[2] > 0;
        var pressed = new RawKeyboardEventArgs(key, isDown ? RawKeyboardEventType.KeyDown : RawKeyboardEventType.KeyUp,
            new KeyPressInfo
            {
                PreviousState = isDown && !isRepeated ? KeyState.Up : KeyState.Down,
                CurrentState = isDown ? KeyState.Down : KeyState.Up,
                RepeatCount = 1,
                PhysicalKey = BrowserKeys.UsageOf(code),
                PressTime = time
            }, modifiers, time);
        _context.Keyboard.ProcessEvent(pressed, _window);
        return pressed.IsHandled;
    }

    private bool HandText(double[] numbers, string text)
    {
        var typed = new RawTextInputEventArgs(text, InputModifiers.None, TimeOf(numbers[1]));
        _context.Keyboard.ProcessEvent(typed, _window);
        return typed.IsHandled;
    }

    private bool HandComposition(RawTextCompositionEventType type, double[] numbers, string text)
    {
        _context.Keyboard.ProcessEvent(new RawTextCompositionEventArgs(type, text, text.Length, InputModifiers.None,
            TimeOf(numbers[1])), _window);
        return true;
    }

    private bool TakeFocus(int from)
    {
        _worker.BecomeActive();
        if (from != 0)
        {
            KeyboardNavigation.MoveInto(_window,
                direction: from > 0 ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous);
            // Becoming active the window may have put the focus there already, without a ring.
            _context.Focus.Reveal();
        }

        return false;
    }

    private bool LoseFocus()
    {
        _input.ReleaseAll();
        _takesText = null;
        if (_window.IsActive)
        {
            _window.StopBeingActive(_context.UIApplication);
        }

        return false;
    }

    private void OnFocusMoved(object sender, FocusMovedEventArgs e) => FollowText();

    private void FollowText()
    {
        // Told before the window is active too: a phone shows its keyboard only within the tap itself.
        var focused = _context.Focus.Focused as IUIComponent;
        var takesText = ReferenceEquals(focused?.RootVisual?.Window, _window) &&
                        CommandManager.EntryAround(focused) != null;
        var caret = takesText ? _window.InputMethodCaret : default;
        if (takesText == _takesText && caret == _caret)
        {
            return;
        }

        _takesText = takesText;
        _caret = caret;
        BrowserPage.TakeText(_canvas, takesText, caret.X, caret.Y, caret.Height);
    }

    private static uint TimeOf(double age) => unchecked((uint)(Environment.TickCount64 - (long)age));

    private static InputModifiers ModifiersOf(MouseButtons pressed) =>
        (InputModifiers)((int)pressed * (int)InputModifiers.LeftMouseButton);

    private static RawPointerEventType TypeOf(PagePointerPhase phase) => phase switch
    {
        PagePointerPhase.Down => RawPointerEventType.Down,
        PagePointerPhase.Up => RawPointerEventType.Up,
        PagePointerPhase.Leave => RawPointerEventType.LeaveWindow,
        PagePointerPhase.Cancel => RawPointerEventType.Cancel,
        _ => RawPointerEventType.Move
    };
}
