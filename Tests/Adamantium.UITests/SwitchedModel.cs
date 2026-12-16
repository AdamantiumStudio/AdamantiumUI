using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>What <see cref="SwitchedModelBindingTests"/> show one after another in the same elements.</summary>
internal sealed class SwitchedModel : INotifyPropertyChanged
{
    private SwitchedModel _shown;

    public double Low { get; init; }

    public double High { get; set; }

    public string[] Names { get; init; }

    public string Picked { get; set; }

    public SwitchedModel Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shown)));
        }
    }

    public event PropertyChangedEventHandler PropertyChanged;
}
