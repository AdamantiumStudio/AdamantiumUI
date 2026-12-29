using System;
using Adamantium.UI.Core.Graphics;

namespace Adamantium.UI.Rendering.Payloads;

/// <summary>Particles an element draws, at the moment it recorded them; the unit keeps them on the card across moments.
/// </summary>
public sealed class ParticlesPayload(ParticleMoment moment) : IEquatable<ParticlesPayload>, IRenderCachePolicy
{
    public ParticleMoment Moment { get; } = moment;

    /// <summary>Never: the particles live on in the unit, each moment only steps them.</summary>
    public bool RequiresBufferRebuild(IRenderCachePolicy newState) => false;

    public bool Equals(ParticlesPayload other) => other is not null && ReferenceEquals(Moment, other.Moment);

    public override bool Equals(object obj) => obj is ParticlesPayload other && Equals(other);

    public override int GetHashCode() => Moment.GetHashCode();
}
