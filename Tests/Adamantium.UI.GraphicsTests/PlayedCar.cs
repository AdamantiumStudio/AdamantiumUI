using Adamantium.ECS.Components;

namespace Adamantium.UI.GraphicsTests;

/// <summary>What a test puts the player in charge of: it comes with a HUD of the tests' own.</summary>
public sealed class PlayedCar : ActivatableComponent, IPlayerControlled
{
    public bool IsPlayerControlled { get; set; }

    public string Hud { get; set; }

    public string StandardHud => typeof(HudSceneTests.TopHud).AssemblyQualifiedName;
}
