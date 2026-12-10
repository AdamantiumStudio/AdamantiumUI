using Adamantium.ECS.Components;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's component plates show: the share of hit points left, 0 to 1.</summary>
public sealed class Hitpoints : Component
{
    private double _left;

    public double Left
    {
        get => _left;
        set => SetProperty(ref _left, value);
    }
}
