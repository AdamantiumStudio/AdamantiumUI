using Adamantium.UI.Core.Resources.Triggers;

namespace Adamantium.UI.Controls;

/// <summary>A trigger action that bursts <see cref="Count"/> particles out of the <see cref="ParticleView"/> named by
/// <see cref="TargetName"/> - sparks round a button as it is clicked, the view laid over it.</summary>
public class EmitParticlesAction : ITargetedTriggerAction
{
    /// <summary>How many particles burst out at once.</summary>
    public int Count { get; set; } = 40;

    /// <summary>Name of the particle view, an element or a template part; empty means the trigger's host.</summary>
    public string TargetName { get; set; }

    public void Invoke(ITriggerExecutionContext context)
    {
        if (context.FindTarget(TargetName) is IParticleView view)
        {
            view.Burst(Count);
        }
    }
}
