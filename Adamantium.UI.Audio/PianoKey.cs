using Adamantium.UI.Audio.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Audio;

/// <summary>One key of a <see cref="PianoKeyboard"/>, made by it: white or black, lit while pressed, the marked one -
/// the middle C unless told otherwise - marked. Its keyboard takes the pointer; the template draws it.</summary>
public class PianoKey : Control
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public static readonly AdamantiumProperty NoteProperty = AdamantiumProperty.RegisterReadOnly(nameof(Note),
        typeof(int), typeof(PianoKey), new PropertyMetadata(0));

    public static readonly AdamantiumProperty IsBlackProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsBlack),
        typeof(bool), typeof(PianoKey), new PropertyMetadata(false));

    public static readonly AdamantiumProperty LabelProperty = AdamantiumProperty.RegisterReadOnly(nameof(Label),
        typeof(string), typeof(PianoKey), new PropertyMetadata(null));

    public static readonly AdamantiumProperty IsPressedProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsPressed),
        typeof(bool), typeof(PianoKey), new PropertyMetadata(false, OnIsPressedChanged));

    public static readonly AdamantiumProperty IsMarkedProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsMarked),
        typeof(bool), typeof(PianoKey), new PropertyMetadata(false));

    internal PianoKey(PianoKeyboard keyboard, int note)
    {
        Keyboard = keyboard;
        Note = note;
        var name = Names[((note % 12) + 12) % 12];
        IsBlack = name.Length == 2;
        var octave = (int)Math.Floor(note / 12.0) - 1;
        Label = name == "C" ? $"C{octave}" : null;
        AutomationProperties.SetName(this, $"{name}{octave}");

        // Over the white keys beside it.
        if (IsBlack)
        {
            SetValue(ZIndexProperty, 1, ValuePriority.TypeDefault);
        }
    }

    /// <summary>The MIDI note: 60 is the middle C, C4.</summary>
    public int Note
    {
        get => GetValue<int>(NoteProperty);
        private set => SetReadOnlyValue(NoteProperty, value);
    }

    public bool IsBlack
    {
        get => GetValue<bool>(IsBlackProperty);
        private set => SetReadOnlyValue(IsBlackProperty, value);
    }

    /// <summary>The octave's name on its C - "C4" - and null on the other keys.</summary>
    public string Label
    {
        get => GetValue<string>(LabelProperty);
        private set => SetReadOnlyValue(LabelProperty, value);
    }

    public bool IsPressed
    {
        get => GetValue<bool>(IsPressedProperty);
        internal set => SetReadOnlyValue(IsPressedProperty, value);
    }

    /// <summary>Whether it is the keyboard's <see cref="PianoKeyboard.MarkedNote"/>.</summary>
    public bool IsMarked
    {
        get => GetValue<bool>(IsMarkedProperty);
        internal set => SetReadOnlyValue(IsMarkedProperty, value);
    }

    internal PianoKeyboard Keyboard { get; }

    protected override AutomationPeer OnCreateAutomationPeer() => new PianoKeyAutomationPeer(this);

    // A key lit or put out is told, as a toggle button's state is.
    private static void OnIsPressedChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        // The first change comes from the unset value, not a bool.
        if (AutomationEvents.IsListening && e.NewValue is bool now)
        {
            var old = e.OldValue as bool? ?? false;
            AutomationEvents.RaisePropertyChanged((PianoKey)component, AutomationProperty.ToggleState,
                old ? ToggleState.On : ToggleState.Off, now ? ToggleState.On : ToggleState.Off);
        }
    }
}
