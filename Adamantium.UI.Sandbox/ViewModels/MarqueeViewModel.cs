using Adamantium.MVVM;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Marquee tab: running text too long for its place, and text that fits and stands still, at a speed chosen.
/// </summary>
[ViewModel]
public partial class MarqueeViewModel : TabPageViewModel
{
    [Bindable] private double _speed = 30;

    public MarqueeViewModel() : base("Marquee")
    {
    }
}
