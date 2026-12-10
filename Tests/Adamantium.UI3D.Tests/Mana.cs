using Adamantium.ECS.Components;

namespace Adamantium.UI3D.Tests;

/// <summary>Another component of a game's entity a plate shows beside the one it is bound to: mana left.</summary>
public sealed class Mana : Component
{
    private double _left;

    public double Left
    {
        get => _left;
        set => SetProperty(ref _left, value);
    }
}
