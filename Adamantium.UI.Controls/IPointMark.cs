using Adamantium.Mathematics;

namespace Adamantium.UI.Controls;

/// <summary>A mark a <see cref="PointPicker"/> shows over its picture: where it stands, as a share of the picture's width
/// across from its left and of its height down from its top - nought to one. One that tells its
/// <see cref="Position"/> changed (<see cref="System.ComponentModel.INotifyPropertyChanged"/>) is moved there.</summary>
public interface IPointMark
{
    Vector2<double> Position { get; }
}
