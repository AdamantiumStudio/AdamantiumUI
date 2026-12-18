namespace Adamantium.UI.Controls;

/// <summary>An element that draws particles and can be asked to burst them, as <see cref="EmitParticlesAction"/> does.
/// </summary>
public interface IParticleView
{
    /// <summary>Emits <paramref name="count"/> particles at once, on top of any stream.</summary>
    void Burst(int count);
}
