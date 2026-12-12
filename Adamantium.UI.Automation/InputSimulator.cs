using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Input.Raw;
using Adamantium.UI.Platforms;

namespace Adamantium.UI.Automation;

internal static class InputSimulator
{
    public static void Click(UIComponent element, string label, MouseButtons button) =>
        Click(element, label, button, Middle(element));

    /// <summary>A click at <paramref name="local"/>, a point in the element's own units.</summary>
    public static void Click(UIComponent element, string label, MouseButtons button, Vector2<double> local)
    {
        SimulatedPointer.Take();
        var (window, point) = HoverAt(element, label, local);
        var (changed, held) = button == MouseButtons.Right
            ? (MouseButtons.Right, InputModifiers.RightMouseButton)
            : (MouseButtons.Left, InputModifiers.LeftMouseButton);

        Send(RawPointerEventType.Down, window, point, held, changed);
        Send(RawPointerEventType.Up, window, point, InputModifiers.None, changed);
    }

    /// <summary>Two left clicks at <paramref name="local"/>, a point in the element's own units - its middle where null -,
    /// one right after the other: a double click.</summary>
    public static void DoubleClick(UIComponent element, string label, Vector2<double>? local)
    {
        SimulatedPointer.Take();
        var (window, point) = HoverAt(element, label, local ?? Middle(element));
        for (var click = 0; click < 2; click++)
        {
            Send(RawPointerEventType.Down, window, point, InputModifiers.LeftMouseButton, MouseButtons.Left);
            Send(RawPointerEventType.Up, window, point, InputModifiers.None, MouseButtons.Left);
        }
    }

    public static void Hover(UIComponent element, string label) => Hover(element, label, Middle(element));

    /// <summary>The pointer brought over <paramref name="local"/>, a point in the element's own units.</summary>
    public static void Hover(UIComponent element, string label, Vector2<double> local)
    {
        SimulatedPointer.Take();
        HoverAt(element, label, local);
    }

    /// <summary>The wheel turned over the element's middle - or <paramref name="at"/>, in its own units - a notch at a
    /// time with a layout pass between, as a hand's notches come a frame or more apart: positive away from the user, as
    /// the system counts it.</summary>
    public static void Wheel(UIComponent element, string label, int notches, Vector2<double>? at = null)
    {
        const int notch = 120;
        SimulatedPointer.Take();
        var (window, point) = HoverAt(element, label, at ?? Middle(element));
        var layout = LayoutManager.GetOrCreate((IUIComponent)window);
        for (var i = 0; i < Math.Abs(notches); i++)
        {
            window.UIContext.Pointers.ProcessEvent(new RawPointerWheelEventArgs(Math.Sign(notches) * notch,
                (IInputComponent)window, point, InputModifiers.None, Now()));
            layout.ExecuteLayoutPass();
        }
    }

    /// <summary>A drag from <paramref name="from"/> to <paramref name="to"/>, points in the element's own units, as a hand
    /// makes it: the press, a move at a time, the release - an event at each step taken, each giving how long the hand
    /// takes before the next: it rests a moment after the press and before the release, and moves a step a frame. The
    /// caller lets that time pass. One left before the end - a step failed - lets go of the button where it got to.
    /// </summary>
    public static IEnumerable<TimeSpan> Drag(UIComponent element, string label, Vector2<double> from, Vector2<double> to,
        bool middle)
    {
        const int steps = 8;
        var (button, held) = middle
            ? (MouseButtons.Middle, InputModifiers.MiddleMouseButton)
            : (MouseButtons.Left, InputModifiers.LeftMouseButton);
        var frame = TimeSpan.FromMilliseconds(16);
        var rest = TimeSpan.FromMilliseconds(100);
        SimulatedPointer.Take();
        var (window, start) = HoverAt(element, label, from);
        var end = InWindow(element, to);
        var at = start;
        var released = false;
        Send(RawPointerEventType.Down, window, start, held, button);
        try
        {
            yield return rest;
            at = LeadIn(start, end);
            Send(RawPointerEventType.Move, window, at, held);
            yield return frame;
            for (var step = 1; step <= steps; step++)
            {
                at = start + (end - start) * (step / (double)steps);
                Send(RawPointerEventType.Move, window, at, held);
                yield return step < steps ? frame : rest;
            }

            released = true;
            Send(RawPointerEventType.Up, window, end, InputModifiers.None, button);
        }
        finally
        {
            if (!released)
                Send(RawPointerEventType.Up, window, at, InputModifiers.None, button);
        }
    }

    /// <summary>Contacts - a pen, or fingers - put down together, each at its path's start, and lifted together.</summary>
    public static void Tap(IReadOnlyList<ContactPath> paths, IReadOnlyList<Contact> contacts)
    {
        var at = Now();
        Lift(PutDown(paths, contacts, at), contacts, at);
    }

    /// <summary>Contacts put down together, each at its path's start, and left there; <see cref="Lift"/> ends them.
    /// Every place is checked before the first goes down.</summary>
    public static (IWindow Window, Vector2<double> Point)[] PutDown(IReadOnlyList<ContactPath> paths, IReadOnlyList<Contact> contacts,
        uint? timestamp = null)
    {
        var down = paths.Select(path => ContactAt(path.Element, path.Label, path.From)).ToArray();
        for (var i = 0; i < down.Length; i++)
        {
            Send(RawPointerEventType.Down, down[i].Window, down[i].Point, contacts[i], timestamp ?? Now());
        }

        return down;
    }

    public static void Lift(IReadOnlyList<(IWindow Window, Vector2<double> Point)> down, IReadOnlyList<Contact> contacts,
        uint? timestamp = null)
    {
        for (var i = 0; i < down.Count; i++)
        {
            Send(RawPointerEventType.Up, down[i].Window, down[i].Point, contacts[i], timestamp ?? Now());
            OutOfRange(down[i].Window, contacts[i], timestamp ?? Now());
        }
    }

    /// <summary>Contacts put down together, drawn along their paths a step of each at a time, as a hand's fingers move at
    /// once, and lifted at their ends.</summary>
    public static void Stroke(IReadOnlyList<ContactPath> paths, IReadOnlyList<Contact> contacts)
    {
        const int steps = 8;
        var at = Now();
        var targets = paths.Select(path => InWindow(path.Element, path.To ?? path.From)).ToArray();
        var down = PutDown(paths, contacts, at);
        var ends = down.Select((start, i) => (start.Window, Point: targets[i])).ToArray();

        for (var i = 0; i < down.Length; i++)
        {
            Send(RawPointerEventType.Move, down[i].Window, LeadIn(down[i].Point, ends[i].Point), contacts[i], at);
        }

        for (var step = 1; step <= steps; step++)
        {
            for (var i = 0; i < down.Length; i++)
            {
                var (start, end) = (down[i].Point, ends[i].Point);
                var t = step / (double)steps;
                Send(RawPointerEventType.Move, down[i].Window, start + (end - start) * t, contacts[i].Along(t), at);
            }
        }

        Lift(ends, [.. contacts.Select(contact => contact.Along(1))], at);
    }

    /// <summary>Contacts already down drawn, without lifting, each from where it rests to the middle of
    /// <paramref name="destinations"/>' element of the same index, a step of each at a time; returns where they rest
    /// then, to be lifted there.</summary>
    public static (IWindow Window, Vector2<double> Point)[] Slide(IReadOnlyList<(IWindow Window, Vector2<double> Point)> down,
        IReadOnlyList<Contact> contacts, IReadOnlyList<(UIComponent Element, Vector2<double> Local)> destinations)
    {
        const int steps = 8;
        var at = Now();
        var ends = new (IWindow Window, Vector2<double> Point)[down.Count];
        for (var i = 0; i < down.Count; i++)
        {
            var (element, local) = destinations[i];
            if (!ReferenceEquals(element.RootVisual?.Window, down[i].Window))
            {
                throw new AutomationException("The contact slides within its window: the element to slide to is in another.");
            }

            ends[i] = (down[i].Window, InWindow(element, local));
            Send(RawPointerEventType.Move, down[i].Window, LeadIn(down[i].Point, ends[i].Point), contacts[i], at);
        }

        for (var step = 1; step <= steps; step++)
        {
            for (var i = 0; i < down.Count; i++)
            {
                var (start, end) = (down[i].Point, ends[i].Point);
                Send(RawPointerEventType.Move, down[i].Window, start + (end - start) * (step / (double)steps), contacts[i], at);
            }
        }

        return ends;
    }

    // How far apart the system's frames come, as ISyntheticPointerInput plays them.
    private static readonly TimeSpan SystemFrameGap = TimeSpan.FromMilliseconds(16);

    /// <summary>Contacts tapped together, or stroked along their paths, as desktop frames for the system's own input, all
    /// on one window; a tap that rests <paramref name="hold"/> before it lifts is a long press.</summary>
    public static (IWindow Window, SyntheticPointerFrame[][] Frames) SystemFrames(IReadOnlyList<ContactPath> paths,
        IReadOnlyList<Contact> contacts, TimeSpan hold = default)
    {
        const int steps = 8;

        IWindow window = null;
        var tracks = new List<List<Vector2<double>>>();
        foreach (var path in paths)
        {
            var (at, start) = ContactAt(path.Element, path.Label, path.From);
            if (window != null && !ReferenceEquals(at, window))
            {
                throw new AutomationException($"{path.Label} is in another window than the first contact; the system's contacts land on one.");
            }

            window = at;
            // A held contact keeps reporting where it rests, a frame apart, as a digitizer does.
            var points = new List<Vector2<double>> { start };
            points.AddRange(Enumerable.Repeat(start, (int)Math.Ceiling(hold / SystemFrameGap)));
            if (path.To is { } local)
            {
                var end = InWindow(path.Element, local);
                points.Add(LeadIn(start, end));
                for (var step = 1; step <= steps; step++)
                {
                    points.Add(start + (end - start) * (step / (double)steps));
                }
            }

            tracks.Add(points);
        }

        SyntheticPointerFrame[] Frame(RawPointerEventType kind, int at) =>
        [
            .. tracks.Select((points, i) => new SyntheticPointerFrame(kind, window.ClientToScreen(points[at]),
                contacts[i].Along(points.Count > 1 ? at / (double)(points.Count - 1) : 1).Properties))
        ];

        var length = tracks[0].Count;
        var frames = new List<SyntheticPointerFrame[]>();
        for (var at = 0; at < length; at++)
        {
            frames.Add(Frame(at == 0 ? RawPointerEventType.Down : RawPointerEventType.Move, at));
        }

        frames.Add(Frame(RawPointerEventType.Up, length - 1));
        if (contacts[0].Type == PointerType.Pen)
        {
            frames.Add(Frame(RawPointerEventType.LeaveWindow, length - 1));
        }

        return (window, [.. frames]);
    }

    // Where a contact lands, refused if something else is there: a finger has no hover to find out with first.
    private static (IWindow Window, Vector2<double> Point) ContactAt(UIComponent element, string label, Vector2<double> local)
    {
        if (element.RootVisual?.Window is not { } window)
        {
            throw new AutomationException($"{label} is not in a window.");
        }

        var point = InWindow(element, local);
        var over = PointerDevice.HitTestTopmost((IInputComponent)window, point, boundsForContent: true);
        if (!IsWithin(over as IUIComponent, element))
        {
            throw new AutomationException(
                $"{label} is covered at ({point.X:0}, {point.Y:0}) by {over?.GetType().Name ?? "nothing"}; the contact would not reach it.");
        }

        return (window, point);
    }

    // A pen goes out of range once it is lifted away; a finger is gone with its lift already.
    private static void OutOfRange(IWindow window, Contact contact, uint timestamp)
    {
        if (contact.Type == PointerType.Pen)
        {
            Send(RawPointerEventType.LeaveWindow, window, Vector2<double>.Zero, contact, timestamp);
        }
    }

    // No button is named: which one a finger or a pen presses is the pointer device's to say.
    private static void Send(RawPointerEventType type, IWindow window, Vector2<double> point, Contact contact, uint timestamp) =>
        window.UIContext.Pointers.ProcessEvent(new RawPointerEventArgs(type, (IInputComponent)window, point, InputModifiers.None, timestamp)
        {
            PointerId = contact.Id,
            PointerType = contact.Type,
            IsPrimary = contact.IsPrimary,
            Properties = contact.Properties with { IsLeftButtonPressed = type is RawPointerEventType.Down or RawPointerEventType.Move }
        });

    /// <summary>Takes <paramref name="source"/> at <paramref name="from"/> and lets it go over <paramref name="at"/> of
    /// <paramref name="target"/> - a point that has to be on <paramref name="within"/> - as a hand carrying one onto
    /// the other would. The point is where the target stands before anything moves: a list that opens a gap for the
    /// carried row places it by that, not by where the gap pushes its rows.</summary>
    public static void DragOnto(UIComponent source, string sourceLabel, Vector2<double> from, UIComponent target, string targetLabel,
        Vector2<double> at, UIComponent within)
    {
        if (source.RootVisual?.Window is not IUIComponent root || target.RootVisual?.Window is not { } targetWindow)
        {
            throw new AutomationException($"{sourceLabel} or {targetLabel} is not in a window.");
        }

        if (!Reaches(target, at, within))
        {
            var point = InWindow(target, at);
            throw new AutomationException(
                $"{targetLabel} cannot be reached at ({point.X:0}, {point.Y:0}): it is off screen or covered - by another window, too.");
        }

        const int steps = 8;
        SimulatedPointer.Take();
        var (window, start) = HoverAt(source, sourceLabel, from);

        // The events stay with the window the gesture began in, as a captured pointer's do; a target in another window is
        // reached by the same desktop point, said in this window's terms, and the pointer is over that window once the
        // point is in it - which the desktop cannot say when another application's window lies over both.
        var end = ReferenceEquals(targetWindow, window)
            ? InWindow(target, at)
            : window.PointToClient(targetWindow.PointToScreen(InWindow(target, at)));
        IWindow Over(Vector2<double> point) => !ReferenceEquals(targetWindow, window) && Holds(targetWindow, window.PointToScreen(point))
            ? targetWindow
            : window;

        // The hand moves over the desktop: a window carried along with it (taken by its caption) has its points said from
        // where it is now, so the pointer stays on its way across the desktop rather than going along with the window.
        var origin = window.PointToScreen(Vector2<double>.Zero);
        Vector2<double> Now(Vector2<double> point) => point + window.PointToClient(origin);

        var layout = LayoutManager.GetOrCreate(root);
        Send(RawPointerEventType.Down, window, start, InputModifiers.LeftMouseButton, MouseButtons.Left);
        Send(RawPointerEventType.Move, window, Now(LeadIn(start, end)), InputModifiers.LeftMouseButton);
        for (var step = 1; step <= steps; step++)
        {
            // A layout pass between moves, as a frame would come between them.
            layout.ExecuteLayoutPass();
            var point = Now(start + (end - start) * (step / (double)steps));
            Send(RawPointerEventType.Move, window, point, InputModifiers.LeftMouseButton, over: Over(point));
        }

        var last = Now(end);
        Send(RawPointerEventType.Up, window, last, InputModifiers.None, MouseButtons.Left, Over(last));
    }

    private static bool Holds(IWindow window, PixelPoint screen)
    {
        var client = window.PointToClient(screen);
        return client.X >= 0 && client.Y >= 0 && client.X <= window.ClientWidth && client.Y <= window.ClientHeight;
    }

    // The first few pixels of a hand's stroke, still over what it pressed: a drag starts once the pointer has gone past
    // the threshold over its source, and a first step an eighth of a long way across would leave the source before that.
    private static Vector2<double> LeadIn(Vector2<double> start, Vector2<double> end)
    {
        const double least = 8;
        var threshold = PlatformSettings.DragThreshold;
        var way = end - start;
        var length = way.Length();
        if (length <= least)
        {
            return end;
        }

        var share = Math.Max(least / length,
            Math.Min(PastThreshold(threshold.Width, way.X), PastThreshold(threshold.Height, way.Y)));
        return share >= 1 ? end : start + way * (float)share;
    }

    private static double PastThreshold(double threshold, double along) =>
        along == 0 ? 1 : (threshold + 1) / Math.Abs(along);

    /// <summary>Whether a pointer at <paramref name="local"/> of <paramref name="element"/> would be on
    /// <paramref name="within"/> - on screen, and not under something else, another of the application's windows
    /// included.</summary>
    public static bool Reaches(UIComponent element, Vector2<double> local, UIComponent within)
    {
        if (element.RootVisual?.Window is not { } window || window is not IUIComponent root)
        {
            return false;
        }

        var point = InWindow(element, local);
        if (!IsWithin(root.HitTest(point) as IUIComponent, within))
        {
            return false;
        }

        var app = UIApplication.Current;
        if (app?.Container is not { } container || !container.IsRegistered<IApplicationPlatform>())
        {
            return true;
        }

        var top = container.Resolve<IApplicationPlatform>().WindowFromScreenPoint(window.PointToScreen(point));
        return app.Windows.FirstOrDefault(w => w.Handle == top) is not { } ours || ReferenceEquals(ours, window);
    }

    private static (IWindow Window, Vector2<double> Point) HoverAt(UIComponent element, string label, Vector2<double> local)
    {
        if (element.RootVisual?.Window is not { } window)
        {
            throw new AutomationException($"{label} is not in a window.");
        }

        var point = InWindow(element, local);
        Send(RawPointerEventType.Move, window, point, InputModifiers.None);
        var over = window.UIContext.Pointers.MousePointer.DirectlyOver;
        if (!IsWithin(over, element))
        {
            throw new AutomationException(
                $"{label} is covered at ({point.X:0}, {point.Y:0}) by {over?.GetType().Name ?? "nothing"}; the pointer did not reach it.");
        }

        return (window, point);
    }

    // One character per event, a surrogate pair whole, as the platform's window hands them on.
    public static void Type(string text, KeyboardDevice keyboard)
    {
        foreach (var character in text.EnumerateRunes())
        {
            keyboard.ProcessEvent(
                new RawTextInputEventArgs(character.ToString(), InputModifiers.None, Now()));
        }
    }

    public static void Press(string chord, IInputComponent window)
    {
        var keys = chord.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (keys.Length == 0)
        {
            throw new AutomationException("No key named.");
        }

        var held = InputModifiers.None;
        foreach (var name in keys[..^1])
        {
            var modifier = KeyOf(name);
            var flag = ModifierOf(modifier) ?? throw new AutomationException($"'{name}' in '{chord}' is not Ctrl, Alt or Shift.");
            SendKey(modifier, RawKeyboardEventType.KeyDown, held, window);
            held |= flag;
        }

        var key = KeyOf(keys[^1]);
        SendKey(key, RawKeyboardEventType.KeyDown, held, window);
        if (CharacterOf(key, held) is { } character)
        {
            window.UIContext.Keyboard.ProcessEvent(new RawTextInputEventArgs(character.ToString(), held, Now()), window);
        }

        SendKey(key, RawKeyboardEventType.KeyUp, held, window);
        foreach (var name in keys[..^1].Reverse())
        {
            var modifier = KeyOf(name);
            held &= ~ModifierOf(modifier).Value;
            SendKey(modifier, RawKeyboardEventType.KeyUp, held, window);
        }
    }

    private static Key KeyOf(string name) => name.ToLowerInvariant() switch
    {
        "ctrl" or "control" => Key.Ctrl,
        "alt" => Key.Alt,
        "shift" => Key.Shift,
        "esc" => Key.Escape,
        "up" => Key.UpArrow,
        "down" => Key.DownArrow,
        "left" => Key.LeftArrow,
        "right" => Key.RightArrow,
        _ when name.Length == 1 && char.IsDigit(name[0]) => (Key)((int)Key.D0 + name[0] - '0'),
        _ => Enum.TryParse<Key>(name, true, out var key)
            ? key
            : throw new AutomationException($"'{name}' is not a key: a letter, a digit, Enter, Tab, Escape, F1, Ctrl, Alt...")
    };

    private static InputModifiers? ModifierOf(Key key) => key switch
    {
        Key.Ctrl or Key.LeftCtrl => InputModifiers.LeftControl,
        Key.Alt or Key.LeftAlt => InputModifiers.LeftAlt,
        Key.Shift or Key.LeftShift => InputModifiers.LeftShift,
        _ => null
    };

    private static char? CharacterOf(Key key, InputModifiers held)
    {
        if ((held & (InputModifiers.LeftControl | InputModifiers.LeftAlt)) != 0)
        {
            return null;
        }

        var shifted = (held & InputModifiers.LeftShift) != 0;
        return key switch
        {
            >= Key.A and <= Key.Z => (char)((shifted ? 'A' : 'a') + ((int)key - (int)Key.A)),
            >= Key.D0 and <= Key.D9 when !shifted => (char)('0' + ((int)key - (int)Key.D0)),
            Key.Space => ' ',
            _ => null
        };
    }

    private static void SendKey(Key key, RawKeyboardEventType type, InputModifiers modifiers, IInputComponent window)
    {
        var press = new KeyPressInfo { PreviousState = type == RawKeyboardEventType.KeyDown ? KeyState.Up : KeyState.Down };
        window.UIContext.Keyboard.ProcessEvent(new RawKeyboardEventArgs(key, type, press, modifiers, Now()), window);
    }

    // The event goes to window; the pointer is over the window named, another one only while a captured gesture is over it.
    private static void Send(RawPointerEventType type, IWindow window, Vector2<double> point, InputModifiers modifiers,
        MouseButtons changed = MouseButtons.None, IWindow over = null)
    {
        if (Mouse.Platform is SimulatedPointer pointer)
        {
            pointer.Position = window.PointToScreen(point);
            pointer.Window = over ?? window;
        }

        window.UIContext.Pointers.ProcessEvent(new RawPointerEventArgs(type, (IInputComponent)window, point, modifiers, Now())
        {
            ChangedButton = changed
        });
    }

    /// <summary>The middle of what shows of <paramref name="element"/>, in its own coordinates - see <see cref="Shown"/>.</summary>
    public static Vector2<double> Middle(UIComponent element)
    {
        var shown = Shown(element);
        return new Vector2<double>(shown.X + shown.Width / 2, shown.Y + shown.Height / 2);
    }

    /// <summary>What the clipping ancestors leave of <paramref name="element"/> to see, in its own coordinates; all of
    /// it when nothing shows.</summary>
    public static Rect Shown(UIComponent element)
    {
        var whole = new Rect(0, 0, element.RenderSize.Width, element.RenderSize.Height);
        var shown = InWindow(element);
        for (var node = element.VisualParent as UIComponent; node != null; node = node.VisualParent as UIComponent)
        {
            if (node.ClipToBounds || node.VisualParent == null)
            {
                shown = shown.Intersect(InWindow(node));
            }
        }

        if (shown.Width <= 0 || shown.Height <= 0)
        {
            return whole;
        }

        // Turned in depth, the window's rectangle is another shape on the element: all four corners bound it.
        var toWindow = element.WorldTransform;
        var a = ElementPlane.PointUnder(toWindow, new Vector2<double>(shown.X, shown.Y));
        var b = ElementPlane.PointUnder(toWindow, new Vector2<double>(shown.Right, shown.Y));
        var c = ElementPlane.PointUnder(toWindow, new Vector2<double>(shown.X, shown.Bottom));
        var d = ElementPlane.PointUnder(toWindow, new Vector2<double>(shown.Right, shown.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    private static Rect InWindow(UIComponent element)
    {
        var topLeft = InWindow(element, Vector2<double>.Zero);
        var bottomRight = InWindow(element, new Vector2<double>(element.RenderSize.Width, element.RenderSize.Height));
        return new Rect(topLeft, bottomRight);
    }

    private static Vector2<double> InWindow(UIComponent element, Vector2<double> local)
    {
        var point = Vector3F.TransformCoordinate(new Vector3F((float)local.X, (float)local.Y, 0), element.WorldTransform);
        return new Vector2<double>(point.X, point.Y);
    }

    private static bool IsWithin(IUIComponent node, IUIComponent element)
    {
        for (; node != null; node = node.VisualParent)
        {
            if (ReferenceEquals(node, element))
            {
                return true;
            }
        }

        return false;
    }

    private static uint Now() => (uint)Environment.TickCount;
}
