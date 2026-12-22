using Adamantium.MVVM;

namespace Adamantium.UI.BrowserTests.Page.ViewModels;

/// <summary>What the user makes of a flight: a rocket's name, its stages and where it goes.</summary>
[ViewModel]
public partial class FlightViewModel
{
    [Bindable] private string _rocket = string.Empty;

    [Bindable] private int _stages;

    [Bindable] private bool? _hasCrew = false;

    [Bindable] private string _destination;

    public string[] Destinations { get; } =
    [
        "Mercury", "Venus", "Moon", "Mars", "Phobos", "Deimos", "Ceres", "Vesta", "Jupiter", "Io", "Europa",
        "Ganymede", "Callisto", "Saturn", "Enceladus", "Titan", "Iapetus", "Uranus", "Titania", "Neptune", "Triton",
        "Pluto", "Charon"
    ];

    [Command] private void AddStage() => Stages++;
}
