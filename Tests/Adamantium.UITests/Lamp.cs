using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>A source of data that tells of its changes and knows whether anyone listens.</summary>
internal sealed class Lamp : INotifyPropertyChanged
{
    private double _reach;

    public event PropertyChangedEventHandler PropertyChanged;

    public bool IsWatched => PropertyChanged != null;

    public double Reach
    {
        get => _reach;
        set
        {
            _reach = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Reach)));
        }
    }
}
