using System.ComponentModel;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;

namespace Adamantium.XamlTests;

/// <summary>A mark for a <see cref="PointPicker"/> that tells when it moves.</summary>
internal sealed class PointMarkSample(Vector2<double> position) : IPointMark, INotifyPropertyChanged
{
    private Vector2<double> _position = position;

    public event PropertyChangedEventHandler PropertyChanged;

    public bool IsFollowed => PropertyChanged != null;

    public Vector2<double> Position
    {
        get => _position;
        set
        {
            _position = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Position)));
        }
    }
}
