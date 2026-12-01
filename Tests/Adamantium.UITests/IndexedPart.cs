using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>A part whose mass a path reaches through an index: <c>Parts[1].Mass</c>.</summary>
internal sealed class IndexedPart : INotifyPropertyChanged
{
    private double _mass;

    public event PropertyChangedEventHandler PropertyChanged;

    public double Mass
    {
        get => _mass;
        set
        {
            _mass = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Mass)));
        }
    }
}
