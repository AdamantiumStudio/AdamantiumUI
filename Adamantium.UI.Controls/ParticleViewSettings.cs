using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;

namespace Adamantium.UI.Controls;

/// <summary>A <see cref="ParticleView"/>'s settings as they were when it recorded: read by the renderer off the view's
/// thread, so never changed once made. Lengths are in the view's units, not meters.</summary>
internal sealed class ParticleViewSettings : IParticleSettings
{
    public int Capacity { get; init; }
    public float Rate { get; init; }
    public ParticleShape Shape { get; init; }
    public Vector3F ShapeSize { get; init; }
    public ParticleSpace Space { get; init; }
    public Vector3F Direction { get; init; }
    public float Spread { get; init; }
    public bool IsFlat => true;
    public float SpeedMin { get; init; }
    public float SpeedMax { get; init; }
    public float LifeMin { get; init; }
    public float LifeMax { get; init; }
    public float SpinMin { get; init; }
    public float SpinMax { get; init; }
    public Vector3F Gravity { get; init; }
    public float Drag { get; init; }
    public float Turbulence { get; init; }
    public float TurbulenceScale { get; init; }
    public float SizeStart { get; init; }
    public float SizeMiddle { get; init; }
    public float SizeEnd { get; init; }
    public float SizeSpread { get; init; }
    public Vector3F ColorStart { get; init; }
    public Vector3F ColorMiddle { get; init; }
    public Vector3F ColorEnd { get; init; }
    public float OpacityStart { get; init; }
    public float OpacityMiddle { get; init; }
    public float OpacityEnd { get; init; }
    public float Middle { get; init; }
    public bool IsAdditive { get; init; }
    public float Softness { get; init; }

    public ParticleLook Look { get; init; }
    public uint Seed { get; init; }
}
