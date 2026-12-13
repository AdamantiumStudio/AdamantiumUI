using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Universes;

namespace Adamantium.UI3D;

/// <summary>What the scene's roots are laid out and drawn in, as a window's content is: one tree, one layout, one
/// drawing for all of them. As big as the camera's view, in points; each root as big as what it holds, at its corner -
/// where it stands on the screen and how deep is its own <see cref="UIRoot3D.Place"/>, so the camera moving changes no
/// layout.</summary>
internal sealed class SceneOverlay : Panel, IRootVisualComponent
{
    /// <summary>Lays the roots out at a view of <paramref name="width"/> by <paramref name="height"/> points: the styles
    /// and templates they have yet to take, then each measured without bounds. On the thread the scene's controls live
    /// on.</summary>
    public void UpdateLayout(double width, double height)
    {
        ClientWidth = width;
        ClientHeight = height;
        LayoutManager.GetOrCreate(this).ExecuteLayoutPass();
        var size = new Size<double>(width, height);
        Measure(size);
        Arrange(new Rect(size));
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(Size<double>.Infinity);
        }

        return new Size<double>(ClientWidth, ClientHeight);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(new Rect(child.DesiredSize));
        }

        return finalSize;
    }

    public double ClientWidth { get; set; }

    public double ClientHeight { get; set; }

    public double Left { get; set; }

    public double Top { get; set; }

    public string Title { get; set; }

    public PixelPoint Position { get; set; }

    public void AttachContextAndInitialize(IUIContext context) => UIContext = context;

    /// <summary>The universe's output it is drawn over (<see cref="SceneControlsInput"/>): what shows its cursor.</summary>
    internal UniverseOutput Output { get; set; }

    /// <summary>The cursor its controls ask for, shown by its output - over the panel the universe is shown in, or as a
    /// game's own output shows one. Off them, over the overlay itself, the output's own comes back: the game's.</summary>
    public void ShowCursor(Cursor cursor, IUIComponent askedBy)
    {
        if (Output is not { } output)
        {
            return;
        }

        if (ReferenceEquals(askedBy, this))
        {
            if (_showsControlsCursor)
            {
                _showsControlsCursor = false;
                output.Cursor = _gamesCursor;
            }

            return;
        }

        if (!_showsControlsCursor)
        {
            _gamesCursor = output.Cursor;
            _showsControlsCursor = true;
        }

        output.Cursor = cursor.ToOutputCursor();
    }

    // The output's cursor before its controls asked for theirs, given back as the pointer leaves them.
    private OutputCursor _gamesCursor;
    private bool _showsControlsCursor;

    /// <summary>Whether <paramref name="element"/> is one of the controls laid out here: under it, not the overlay itself.
    /// </summary>
    internal bool Holds(IInputComponent element)
    {
        for (var parent = (element as IUIComponent)?.VisualParent; parent != null; parent = parent.VisualParent)
        {
            if (ReferenceEquals(parent, this))
            {
                return true;
            }
        }

        return false;
    }

    // No window of the system: its points are the camera's view.
    public Vector2<double> PointToClient(PixelPoint point) => new(point.X, point.Y);

    public PixelPoint PointToScreen(Vector2<double> point) => new(point.X, point.Y);
}
