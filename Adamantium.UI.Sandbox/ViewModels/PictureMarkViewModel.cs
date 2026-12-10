using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>A mark on the Image page's picture to point at: where it stands, a share of the picture's width and height.
/// </summary>
[ViewModel]
public partial class PictureMarkViewModel : IPointMark
{
    public PictureMarkViewModel(Vector2<double> position) => _position = position;

    [Bindable] private Vector2<double> _position;
}
