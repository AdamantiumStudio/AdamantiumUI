using System.ComponentModel;
using Adamantium.Core.Collections;

namespace Adamantium.UITests;

/// <summary>A node whose children are ships.</summary>
internal sealed class Fleet(params Ship[] ships) : INotifyPropertyChanged
{
    private TrackingCollection<Ship> _ships = [.. ships];

    public event PropertyChangedEventHandler PropertyChanged;

    public TrackingCollection<Ship> Ships
    {
        get => _ships;
        set
        {
            _ships = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Ships)));
        }
    }
}
