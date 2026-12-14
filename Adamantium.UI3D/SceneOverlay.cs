using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Universes;

namespace Adamantium.UI3D;

/// <summary>What the scene's roots are laid out and drawn in, as a window's content is: one tree, one layout, one
/// drawing for all of them. As big as the camera's view, in points; each root as big as what it holds, at its corner -
/// where it stands on the screen and how deep is its own <see cref="UIRoot3D.Place"/>, so the camera moving changes no
/// layout.</summary>
internal sealed class SceneOverlay : Panel, IRootVisualComponent
{
    private UIRoot3D _dragGhost;

    // Esc cancels a drag in the scene, as it does in a window: the keys of its plates pass through it first.
    static SceneOverlay() =>
        Keyboard.PreviewKeyDownEvent.RegisterClassHandler<SceneOverlay>(new KeyEventHandler(
            static (sender, e) => (sender as IUIComponent)?.UIContext?.Drag.KeyDown(e)));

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

    /// <summary>Lays out the popups of each plate shown in its plane, kept inside the camera's view as the plate's plane
    /// has it - a window's client area for them. After the plates stood where the camera sees them this frame.</summary>
    public void LayoutPopups()
    {
        foreach (var child in Children)
        {
            if (child is UIRoot3D { Visibility: Visibility.Visible, PopupLayer.HasPopups: true } plate)
            {
                plate.PopupLayer.UpdateLayout(ViewOn(plate));
            }
        }
    }

    /// <summary>The popups of its plates shown, back to front: a nearer plate's over a farther one's, as the plates are
    /// drawn.</summary>
    public IReadOnlyList<IUIComponent> PopupRoots
    {
        get
        {
            var plates = new List<UIRoot3D>();
            foreach (var child in Children)
            {
                if (child is UIRoot3D { Visibility: Visibility.Visible, PopupLayer.HasPopups: true } plate)
                {
                    plates.Add(plate);
                }
            }

            if (plates.Count == 0)
            {
                return [];
            }

            plates.Sort(static (one, other) => one.ZIndex.CompareTo(other.ZIndex));
            var roots = new List<IUIComponent>();
            foreach (var plate in plates)
            {
                roots.AddRange(plate.PopupLayer.Roots);
            }

            return roots;
        }
    }

    /// <summary>A press in the scene beside all its controls - the game's: the plates' popups a stray press takes away
    /// close, as a press beside them in a window closes them.</summary>
    public void PressedOutside()
    {
        foreach (var child in Children)
        {
            if (child is UIRoot3D plate)
            {
                plate.PopupLayer.PressedOutside();
            }
        }
    }

    // The camera's view - this overlay - on the plate's plane: its corners found there along the line of sight, and the
    // box around them.
    private Rect ViewOn(UIRoot3D plate)
    {
        var toOverlay = plate.WorldTransform;
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        Take(0, 0);
        Take(ClientWidth, 0);
        Take(0, ClientHeight);
        Take(ClientWidth, ClientHeight);
        return new Rect(left, top, right - left, bottom - top);

        void Take(double x, double y)
        {
            var onPlate = ElementPlane.PointUnder(toOverlay, new Vector2<double>(x, y));
            left = Math.Min(left, onPlate.X);
            top = Math.Min(top, onPlate.Y);
            right = Math.Max(right, onPlate.X);
            bottom = Math.Max(bottom, onPlate.Y);
        }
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

    /// <summary>The caret of a field of a plate, given to its output in the output's pixels: the box around its corners
    /// where the camera shows them.</summary>
    public void ShowInputMethodCaret(Rect bounds, IUIComponent askedBy)
    {
        _caretBounds = bounds;
        _caretOf = askedBy;
        PutCaret();
    }

    /// <summary>Puts the focused field's caret again where the camera shows it now: the plate or the camera moved while
    /// it is typed into. After the plates stood where the camera sees them this frame.</summary>
    public void FollowCaret()
    {
        if (_caretOf == null)
        {
            return;
        }

        if (!IsFocusedHere(_caretOf))
        {
            _caretOf = null;
            return;
        }

        PutCaret();
    }

    // The caret last asked for and the element it is in, followed while that element has the focus.
    private Rect _caretBounds;
    private IUIComponent _caretOf;

    private bool IsFocusedHere(IUIComponent element)
    {
        if (UIContext?.Focus.Focused is not IUIComponent focused || !element.IsAttachedToVisualTree)
        {
            return false;
        }

        for (var parent = element; parent != null; parent = parent.VisualParent)
        {
            if (ReferenceEquals(parent, focused))
            {
                return true;
            }
        }

        return false;
    }

    private void PutCaret()
    {
        if (Output is not { } output)
        {
            return;
        }

        var askedBy = _caretOf;
        var bounds = _caretBounds;
        var a = askedBy.TranslatePoint(new Vector2<double>(bounds.X, bounds.Y), this);
        var b = askedBy.TranslatePoint(new Vector2<double>(bounds.Right, bounds.Y), this);
        var c = askedBy.TranslatePoint(new Vector2<double>(bounds.X, bounds.Bottom), this);
        var d = askedBy.TranslatePoint(new Vector2<double>(bounds.Right, bounds.Bottom), this);
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        var scale = output.PixelsPerPoint;
        var caret = new Rectangle<float>((float)(left * scale), (float)(top * scale), (float)((right - left) * scale),
            (float)((bottom - top) * scale));
        if (caret != output.InputMethodCaret)
        {
            output.InputMethodCaret = caret;
        }
    }

    /// <summary>A password field of a plate turns its output's input method off, and back on.</summary>
    public void EnableInputMethod(bool enabled)
    {
        if (Output is { } output)
        {
            output.IsInputMethodEnabled = enabled;
        }
    }

    // The output's cursor before its controls asked for theirs, given back as the pointer leaves them.
    private OutputCursor _gamesCursor;
    private bool _showsControlsCursor;

    /// <summary>Whether <paramref name="element"/> is one of the controls laid out here: under it, not the overlay itself -
    /// in a plate's popup too, drawn in the plate.</summary>
    internal bool Holds(IInputComponent element)
    {
        for (var parent = (element as IUIComponent)?.RenderParent; parent != null; parent = parent.RenderParent)
        {
            if (ReferenceEquals(parent, this))
            {
                return true;
            }
        }

        return false;
    }

    // Its plates are not on the desktop: a drag started on one finds its target among them.
    public bool KeepsDrags => true;

    // The ghost: a plate of its own facing the camera at the nearest depth, over every other, past the pointer's reach.
    public void ShowDragGhost(IUIComponent dragged, Vector2<double> corner)
    {
        if (_dragGhost == null)
        {
            // An element of no tree - a drag template - is shown itself; one standing in a plate, painted again.
            object picture = dragged.VisualParent == null
                ? dragged
                : new Border
                {
                    Width = dragged.RenderSize.Width, Height = dragged.RenderSize.Height, Background = new VisualBrush(dragged)
                };
            _dragGhost = new UIRoot3D { IsHitTestVisible = false, ZIndex = int.MaxValue, Content = picture };
            Children.Add(_dragGhost);
        }

        _dragGhost.StandAt(corner.X, corner.Y, ControlProcessor.NearestDepthIn(this.GetProjectionMatrix()),
            Matrix4x4<double>.Identity);
    }

    public void HideDragGhost()
    {
        if (_dragGhost == null)
        {
            return;
        }

        Children.Remove(_dragGhost);
        _dragGhost.Content = null;
        _dragGhost = null;
    }

    // No window of the system: its points are the camera's view.
    public Vector2<double> PointToClient(PixelPoint point) => new(point.X, point.Y);

    public PixelPoint PointToScreen(Vector2<double> point) => new(point.X, point.Y);
}
