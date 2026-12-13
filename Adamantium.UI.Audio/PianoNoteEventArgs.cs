namespace Adamantium.UI.Audio;

/// <summary>A key of a <see cref="PianoKeyboard"/> pressed or let go.</summary>
public class PianoNoteEventArgs : RoutedEventArgs
{
    public PianoNoteEventArgs(RoutedEvent routedEvent, object source, int note, double velocity)
    {
        RoutedEvent = routedEvent;
        Source = source;
        OriginalSource = source;
        Note = note;
        Velocity = velocity;
    }

    /// <summary>The MIDI note: 60 is the middle C, C4.</summary>
    public int Note { get; }

    /// <summary>How hard it was pressed, 0 to 1; 0 when let go.</summary>
    public double Velocity { get; }
}
