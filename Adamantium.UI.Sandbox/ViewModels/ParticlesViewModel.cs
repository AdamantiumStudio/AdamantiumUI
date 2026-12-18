using Adamantium.MVVM;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Particles tab: sparks round a button on its click, and a fire at a rate chosen, out at none.</summary>
[ViewModel]
public partial class ParticlesViewModel : TabPageViewModel
{
    [Bindable] private double _fireRate = 90;

    public ParticlesViewModel() : base("Particles")
    {
    }
}
