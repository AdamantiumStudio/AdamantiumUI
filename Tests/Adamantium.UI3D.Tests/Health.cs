using Adamantium.ECS.Components;

namespace Adamantium.UI3D.Tests;

/// <summary>A game's component a plate shows: how much health its entity has left.</summary>
public sealed class Health : Component
{
    private double _current;

    public double Current
    {
        get => _current;
        set => SetProperty(ref _current, value);
    }
}
