using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering.Payloads;

namespace Adamantium.UI.Rendering.RenderUnits;

/// <summary>An element's particles, stored on the card by their own component from moment to moment.</summary>
public class ParticlesRenderUnit : RenderUnit<ParticlesPayload>
{
    // The same component as the geometry renderer, held as what it is so each moment can reach it.
    private readonly ParticlesRenderComponent particles;

    public ParticlesRenderUnit(IDrawCommand command, RenderUnitContext context) : base(command, context)
    {
        particles = new ParticlesRenderComponent(GraphicsDevice, UIBasicEffect, BufferManager, Payload.Moment)
        {
            RenderData = DrawCommand.RenderData,
            DepthTest = context.DepthTest,
        };
        GeometryRenderer = particles;
    }

    public override void UpdateWithDrawCommand(IDrawCommand drawCommand)
    {
        if (drawCommand.Payload is not ParticlesPayload inputPayload)
        {
            return;
        }

        DrawCommand = drawCommand;
        Payload = inputPayload;
        particles.RenderData = drawCommand.RenderData;
        particles.Moment = inputPayload.Moment;
    }
}
