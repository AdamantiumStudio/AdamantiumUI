using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Canvases;

namespace Adamantium.UI.Sandbox.Canvases.ViewModels;

/// <summary>A frame of this page's graph: the application's <see cref="ICanvasFrame"/> data, made through the page's
/// catalog of frame kinds - a frame drawn round the selection arrives here.</summary>
[ViewModel]
public partial class CanvasFrameViewModel : ICanvasFrame
{
    /// <summary>Where it stands on the plane and how big it is, in world units.</summary>
    [Bindable] private double _left;

    [Bindable] private double _top;

    [Bindable] private double _width;

    [Bindable] private double _height;

    /// <summary>Its sort, as a word the page's catalog looks up.</summary>
    [Bindable] private string _kind = string.Empty;

    /// <summary>What it says along the top.</summary>
    [Bindable] private string _title = string.Empty;

    /// <summary>A longer note about it.</summary>
    [Bindable] private string _comment = string.Empty;

    /// <summary>Its outline color, or null for its sort's.</summary>
    [Bindable] private Color? _accent;
}
