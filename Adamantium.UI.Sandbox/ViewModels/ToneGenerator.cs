using System;
using Adamantium.Pulsar;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>The samples of one <see cref="ToneSound"/> voice: a sine and, quieter, the sine an octave above.</summary>
internal sealed class ToneGenerator : ISoundGenerator
{
    private readonly double _step;
    private readonly int _channels;
    private double _phase;

    public ToneGenerator(double frequency, AudioFormat format)
    {
        _step = 2 * Math.PI * frequency / format.SampleRate;
        _channels = format.Channels;
    }

    public bool Generate(AudioBlock block)
    {
        var samples = block.Samples;
        for (var frame = 0; frame < block.Frames; frame++)
        {
            var sample = (float)(0.8 * Math.Sin(_phase) + 0.2 * Math.Sin(2 * _phase));
            for (var channel = 0; channel < _channels; channel++)
            {
                samples[frame * _channels + channel] = sample;
            }

            _phase += _step;
            if (_phase > 2 * Math.PI)
            {
                _phase -= 2 * Math.PI;
            }
        }

        return true;
    }

    public void Dispose()
    {
    }
}
