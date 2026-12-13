using System;
using Adamantium.Pulsar;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>The keyboard's sound on the audio page: a soft tone of one note, with its octave above, made as it plays.
/// </summary>
internal sealed class ToneSound : GeneratedSound
{
    private readonly double _frequency;

    /// <param name="note">The MIDI note: 69 is the A of 440 Hz.</param>
    public ToneSound(int note) : base(AudioFormat.Default)
    {
        _frequency = 440 * Math.Pow(2, (note - 69) / 12.0);
    }

    protected override ISoundGenerator Start(AudioEngine engine) => new ToneGenerator(_frequency, Format);
}
