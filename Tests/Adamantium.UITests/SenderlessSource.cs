using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>A source that raises PropertyChanged with no sender, as code forwarding another object's event may.</summary>
internal sealed class SenderlessSource : INotifyPropertyChanged
{
    private double _value;

    public event PropertyChangedEventHandler PropertyChanged;

    public double Value
    {
        get => _value;
        set
        {
            _value = value;
            PropertyChanged?.Invoke(null, new PropertyChangedEventArgs(nameof(Value)));
        }
    }
}
