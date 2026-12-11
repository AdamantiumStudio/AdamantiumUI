using System.ComponentModel;

namespace Adamantium.UITests;

/// <summary>Holds a <see cref="NamedModel"/>, none at first, and tells when it is replaced.</summary>
internal sealed class ModelHolder : INotifyPropertyChanged
{
    private NamedModel _model;

    public NamedModel Model
    {
        get => _model;
        set
        {
            _model = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Model)));
        }
    }

    public event PropertyChangedEventHandler PropertyChanged;
}
