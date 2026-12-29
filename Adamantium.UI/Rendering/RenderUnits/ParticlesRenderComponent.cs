using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.FX;

namespace Adamantium.UI.Rendering.RenderUnits;

/// <summary>Draws an element's particles: steps them out of the pass by as far as the element's clock went and the bursts
/// it asked for since, and draws them in it, in the element's units.</summary>
public sealed class ParticlesRenderComponent : UIRenderComponent
{
    // A frame long held up moves the particles no further than this, as a game's step does.
    private const double LongestStep = 0.1;

    private readonly IParticleSystem system;
    private double steppedAt;
    private long burstTaken;

    public ParticlesRenderComponent(IGraphicsDevice device, UIBasicEffect uiBasicEffect, GpuBufferManager bufferManager,
        ParticleMoment moment) : base(device, uiBasicEffect, null, bufferManager)
    {
        Moment = moment;
        steppedAt = moment.Time;
        system = ToDispose(IParticleSystem.Create(device, moment.Settings));
    }

    /// <summary>The moment the element last recorded.</summary>
    public ParticleMoment Moment { get; set; }

    public override void PreRender()
    {
        var moment = Moment;
        var deltaTime = Math.Clamp(moment.Time - steppedAt, 0, LongestStep);
        var burst = moment.Burst - burstTaken;
        steppedAt = moment.Time;
        burstTaken = moment.Burst;
        system.Settings = moment.Settings;
        if (burst > 0)
        {
            system.Burst((int)Math.Min(burst, int.MaxValue));
        }

        // Nothing living and nothing asked for: the last step's picture, which is empty, stands.
        if ((deltaTime > 0 || burst > 0) && !system.IsQuiet)
        {
            var center = moment.Area.Center;
            system.Step((float)deltaTime, Matrix4x4.CreateTranslation<float>((float)center.X, (float)center.Y, 0));
        }
    }

    public override void Render()
    {
        DepthTesting.Apply(GraphicsDevice, DepthTest);
        // Sizes are added after the element's transform: scaled as it scales the element's units.
        var transform = RenderData.TransformMatrix;
        var scale = new Vector3F(transform.M11, transform.M12, transform.M13).Length();
        system.Draw(transform, Matrix4x4.CreateScale(scale), RenderData.ProjectionMatrix);
    }
}
