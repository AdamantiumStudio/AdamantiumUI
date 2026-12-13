using Adamantium.Core.Commands;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Audio;

/// <summary>A piano keyboard to play notes on, as instruments' editors have one: its <see cref="Keys"/> from
/// <see cref="LowestNote"/> to <see cref="HighestNote"/>, widened to white keys at both ends. A key pressed with the
/// pointer sounds - harder the lower on the key - and dragging along slides from key to key; <see cref="NotePressed"/>
/// and <see cref="NoteReleased"/> tell of it. <see cref="Press"/> and <see cref="Release"/> do the same for what plays
/// from elsewhere - a MIDI keyboard, the computer's keys - so it is lit there too.</summary>
public class PianoKeyboard : Control
{
    /// <summary>How hard automation presses a key.</summary>
    public const double AutomationVelocity = 0.8;

    private PianoKey _underPointer;
    // Whether the key under the pointer was lit by it.
    private bool _pointerPressed;
    private bool _isDragging;

    static PianoKeyboard()
    {
        AddStyleSetToThemes<Themes.PianoKeyboardStyleSet>();
    }

    public PianoKeyboard()
    {
        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += OnCaptureLost;
        MakeKeys();
    }

    public static readonly RoutedEvent NotePressedEvent = EventManager.RegisterRoutedEvent(nameof(NotePressed),
        RoutingStrategy.Bubble, typeof(EventHandler<PianoNoteEventArgs>), typeof(PianoKeyboard));

    public static readonly RoutedEvent NoteReleasedEvent = EventManager.RegisterRoutedEvent(nameof(NoteReleased),
        RoutingStrategy.Bubble, typeof(EventHandler<PianoNoteEventArgs>), typeof(PianoKeyboard));

    public static readonly AdamantiumProperty LowestNoteProperty = AdamantiumProperty.Register(nameof(LowestNote),
        typeof(int), typeof(PianoKeyboard), new PropertyMetadata(48, OnRangeChanged, CoerceNote));

    public static readonly AdamantiumProperty HighestNoteProperty = AdamantiumProperty.Register(nameof(HighestNote),
        typeof(int), typeof(PianoKeyboard), new PropertyMetadata(83, OnRangeChanged, CoerceNote));

    public static readonly AdamantiumProperty MarkedNoteProperty = AdamantiumProperty.Register(nameof(MarkedNote),
        typeof(int), typeof(PianoKeyboard), new PropertyMetadata(60, (a, _) => ((PianoKeyboard)a).Mark()));

    public static readonly AdamantiumProperty KeysProperty = AdamantiumProperty.RegisterReadOnly(nameof(Keys),
        typeof(IReadOnlyList<PianoKey>), typeof(PianoKeyboard), new PropertyMetadata(null));

    public static readonly AdamantiumProperty NotePressedCommandProperty = AdamantiumProperty.Register(
        nameof(NotePressedCommand), typeof(ICommand), typeof(PianoKeyboard), new PropertyMetadata(null));

    public static readonly AdamantiumProperty NoteReleasedCommandProperty = AdamantiumProperty.Register(
        nameof(NoteReleasedCommand), typeof(ICommand), typeof(PianoKeyboard), new PropertyMetadata(null));

    public event EventHandler<PianoNoteEventArgs> NotePressed
    {
        add => AddHandler(NotePressedEvent, value);
        remove => RemoveHandler(NotePressedEvent, value);
    }

    public event EventHandler<PianoNoteEventArgs> NoteReleased
    {
        add => AddHandler(NoteReleasedEvent, value);
        remove => RemoveHandler(NoteReleasedEvent, value);
    }

    /// <summary>The lowest MIDI note, 0 to 127: 48 is C3.</summary>
    public int LowestNote
    {
        get => GetValue<int>(LowestNoteProperty);
        set => SetValue(LowestNoteProperty, value);
    }

    /// <summary>The highest MIDI note, 0 to 127: 83 is B5.</summary>
    public int HighestNote
    {
        get => GetValue<int>(HighestNoteProperty);
        set => SetValue(HighestNoteProperty, value);
    }

    /// <summary>The note whose key is marked, to find one's way: 60, the middle C, unless set; none where outside.</summary>
    public int MarkedNote
    {
        get => GetValue<int>(MarkedNoteProperty);
        set => SetValue(MarkedNoteProperty, value);
    }

    /// <summary>The keys as the template shows them, from the lowest.</summary>
    public IReadOnlyList<PianoKey> Keys
    {
        get => GetValue<IReadOnlyList<PianoKey>>(KeysProperty);
        private set => SetReadOnlyValue(KeysProperty, value);
    }

    /// <summary>Run with the <see cref="PianoNoteEventArgs"/> of each key pressed, after <see cref="NotePressed"/>.</summary>
    public ICommand NotePressedCommand
    {
        get => GetValue<ICommand>(NotePressedCommandProperty);
        set => SetValue(NotePressedCommandProperty, value);
    }

    /// <summary>Run with the <see cref="PianoNoteEventArgs"/> of each key let go, after <see cref="NoteReleased"/>.</summary>
    public ICommand NoteReleasedCommand
    {
        get => GetValue<ICommand>(NoteReleasedCommandProperty);
        set => SetValue(NoteReleasedCommandProperty, value);
    }

    /// <summary>Lights the key of <paramref name="note"/> and tells of it, unless it is lit already or has no key.</summary>
    public void Press(int note, double velocity)
    {
        if (KeyOf(note) is not { IsPressed: false } key)
        {
            return;
        }

        key.IsPressed = true;
        Tell(new PianoNoteEventArgs(NotePressedEvent, this, note, Math.Clamp(velocity, 0, 1)), NotePressedCommand);
    }

    /// <summary>Puts out the key of <paramref name="note"/> and tells of it, unless it is not lit.</summary>
    public void Release(int note)
    {
        if (KeyOf(note) is not { IsPressed: true } key)
        {
            return;
        }

        key.IsPressed = false;
        Tell(new PianoNoteEventArgs(NoteReleasedEvent, this, note, 0), NoteReleasedCommand);
    }

    /// <summary>Puts out every lit key, telling of each.</summary>
    public void ReleaseAll()
    {
        foreach (var key in Keys)
        {
            Release(key.Note);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupAutomationPeer(this);

    // A note held when the keyboard goes would sound for good.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isDragging = false;
        _underPointer = null;
        _pointerPressed = false;
        ReleaseAll();
    }

    private void Tell(PianoNoteEventArgs args, ICommand command)
    {
        RaiseEvent(args);
        if (command?.CanExecute(args) == true)
        {
            command.Execute(args);
        }
    }

    private static object CoerceNote(AdamantiumComponent component, object value) =>
        value is int note ? Math.Clamp(note, 0, 127) : value;

    private static void OnRangeChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((PianoKeyboard)component).MakeKeys();

    private void MakeKeys()
    {
        if (Keys != null)
        {
            ReleaseAll();
        }

        var lowest = Math.Min(LowestNote, HighestNote);
        var highest = Math.Max(LowestNote, HighestNote);

        // White keys at the ends: a black one there would hang half outside.
        if (IsBlack(lowest))
        {
            lowest--;
        }

        if (IsBlack(highest))
        {
            highest++;
        }

        var keys = new PianoKey[highest - lowest + 1];
        for (var note = lowest; note <= highest; note++)
        {
            keys[note - lowest] = new PianoKey(this, note);
        }

        _underPointer = null;
        _pointerPressed = false;
        Keys = keys;
        Mark();
    }

    private static bool IsBlack(int note) => (note % 12) is 1 or 3 or 6 or 8 or 10;

    private void Mark()
    {
        foreach (var key in Keys ?? [])
        {
            key.IsMarked = key.Note == MarkedNote;
        }
    }

    private PianoKey KeyOf(int note)
    {
        var keys = Keys;
        if (keys == null || keys.Count == 0)
        {
            return null;
        }

        var index = note - keys[0].Note;
        return index >= 0 && index < keys.Count ? keys[index] : null;
    }

    // The black keys lie over the white ones, so they are asked first.
    private PianoKey KeyAt(Vector2<double> point, out double velocity) =>
        KeyAt(point, true, out velocity) ?? KeyAt(point, false, out velocity);

    private PianoKey KeyAt(Vector2<double> point, bool black, out double velocity)
    {
        velocity = 0;
        foreach (var key in Keys)
        {
            if (key.IsBlack != black || key.ActualWidth <= 0 || key.ActualHeight <= 0)
            {
                continue;
            }

            var local = this.TranslatePoint(point, key);
            if (local.X >= 0 && local.X < key.ActualWidth && local.Y >= 0 && local.Y < key.ActualHeight)
            {
                velocity = Math.Clamp(local.Y / key.ActualHeight, 0.1, 1);
                return key;
            }
        }

        return null;
    }

    private void OnPressed(object sender, PointerPressedEventArgs e)
    {
        if (e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        _isDragging = true;
        e.Pointer.Capture(this);
        Slide(e.GetPosition(this));
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerEventArgs e)
    {
        if (_isDragging)
        {
            Slide(e.GetPosition(this));
            e.Handled = true;
        }
    }

    private void OnReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging || e.ChangedButton != MouseButtons.Left)
        {
            return;
        }

        e.Pointer.Capture(null);
        LetGo();
        e.Handled = true;
    }

    private void OnCaptureLost(object sender, PointerEventArgs e) => LetGo();

    // From the key it held to the one under the pointer; off the keys, none sounds. A key lit by something else is
    // left to it: the pointer lets go only what it pressed.
    private void Slide(Vector2<double> point)
    {
        var key = KeyAt(point, out var velocity);
        if (key == _underPointer)
        {
            return;
        }

        LetGoOfKey();
        _underPointer = key;
        if (key is { IsPressed: false })
        {
            Press(key.Note, velocity);
            _pointerPressed = true;
        }
    }

    private void LetGo()
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        LetGoOfKey();
        _underPointer = null;
    }

    private void LetGoOfKey()
    {
        if (_pointerPressed && _underPointer != null)
        {
            Release(_underPointer.Note);
        }

        _pointerPressed = false;
    }
}
