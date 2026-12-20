namespace Adamantium.UI3D;

/// <summary>The HUD (<see cref="Hud"/>) a game starts with in a scene that names none of its own: written on the game's
/// assembly, as the editor writes it once the HUD is made the game's startup one.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class StartupHudAttribute(Type hud) : Attribute
{
    /// <summary>The HUD's type.</summary>
    public Type Hud { get; } = hud;
}
