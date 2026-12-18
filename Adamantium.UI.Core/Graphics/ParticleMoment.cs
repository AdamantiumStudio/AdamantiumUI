using Adamantium.Graphics.Particles;

namespace Adamantium.UI.Core.Graphics;

/// <summary>An element's particles as it records them: what they do and look like, the box they are emitted over, how far
/// its clock has gone and how many particles bursts have asked for so far. The renderer steps them by what changed.</summary>
public sealed class ParticleMoment(IParticleSettings settings, Rect area, double time, long burst)
{
    /// <summary>What the particles do and look like, a copy taken as they changed: read off the element's thread.</summary>
    public IParticleSettings Settings { get; } = settings;

    /// <summary>The box they are emitted over, in the element's units: its shape is stretched across it.</summary>
    public Rect Area { get; } = area;

    /// <summary>How far the element's particle clock has gone, in seconds.</summary>
    public double Time { get; } = time;

    /// <summary>How many particles bursts have asked for since the element began.</summary>
    public long Burst { get; } = burst;
}
