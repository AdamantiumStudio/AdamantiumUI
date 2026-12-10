using System.ComponentModel;

namespace Adamantium.UI3D.Tests;

/// <summary>A plate's view model: the name it shows.</summary>
public sealed class PlateModel : INotifyPropertyChanged
{
    private string _name;

    public string Name
    {
        get => _name;
        set
        {
            if (_name == value)
            {
                return;
            }

            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    public event PropertyChangedEventHandler PropertyChanged;
}
