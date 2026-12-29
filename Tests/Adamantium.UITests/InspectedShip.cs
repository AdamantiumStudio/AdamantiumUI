namespace Adamantium.UITests;

/// <summary>A view model an element's data context holds, as the inspector shows it.</summary>
public sealed class InspectedShip
{
    public double Speed { get; set; } = 12;

    public string Callsign { get; set; } = "Kestrel";
}
