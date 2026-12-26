using System.Collections.Specialized;
using Adamantium.Graphics.Fonts;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

// HOW THE PLANE IS LOOKED AT: the camera, the stack of layers the scene is cut into, what the canvas itself draws, and
// the chrome standing over it.
public partial class InfiniteCanvas : ICanvasCamera
{
    /// <summary>How long <see cref="FlyTo"/> and <see cref="FlyToCamera"/> take, in seconds; 0 puts the camera there at
    /// once.</summary>
    public static readonly AdamantiumProperty FlightSecondsProperty = AdamantiumProperty.Register(nameof(FlightSeconds),
        typeof(Double), typeof(InfiniteCanvas), new PropertyMetadata(0.4, null,
            static (_, value) => value is Double seconds && Double.IsFinite(seconds) ? Math.Max(0, seconds) : 0.4));

    private static readonly IEasingFunction EaseInOutFlight = new CubicEasing();
    private static readonly IEasingFunction EaseOutFlight = new CubicEasing { Mode = EasingMode.Out };

    private readonly TimedEase _flight;
    private Vector2<double> _flightFrom;
    private Vector2<double> _flightTo;
    private Double _flightFromScale;
    private Double _flightToScale;
    private int _flightRun;
    private bool _flying;
    private IInputComponent _viewportPart;

    bool ICanvasCamera.SnapsToPixels => true;

    /// <summary>What the plane is looked at through: the template's <c>PART_Viewport</c>, or the canvas itself when its
    /// template names none. Screen points are measured from its corner and the viewport is its size, so a template can
    /// stand other things beside the plane - a side panel - without the camera, the pointer or the chrome reaching under
    /// them.</summary>
    public IInputComponent ViewportElement => _viewportPart ?? this;

    /// <summary>How big the viewport is: the size of <see cref="ViewportElement"/>.</summary>
    public Size<double> ViewportSize => ViewportElement.RenderSize;

    /// <summary>Where <see cref="ViewportElement"/> stands in the canvas, from the canvas's corner.</summary>
    public Vector2<double> ViewportOrigin
    {
        get
        {
            var origin = Vector2<double>.Zero;
            for (IUIComponent element = _viewportPart; element != null && !ReferenceEquals(element, this);
                 element = element.VisualParent)
            {
                origin += new Vector2<double>(element.Bounds.X, element.Bounds.Y);
            }

            return origin;
        }
    }

    public Double FlightSeconds
    {
        get => GetValue<Double>(FlightSecondsProperty);
        set => SetValue(FlightSecondsProperty, value);
    }

    /// <summary>The world step actually being drawn - <see cref="GridSpacing"/> coarsened to whatever the camera makes
    /// readable. What a ruler or a snap has to agree with, so it is asked for rather than recomputed.</summary>
    public Double EffectiveGridSpacing => Coarsened(GridSpacing);

    /// <summary>The piece of the world the viewport is showing.</summary>
    public Rect VisibleWorld => WorldAcross(ViewportSize);

    /// <summary>The piece of the world a viewport THAT SIZE would show - asked for by whoever knows the size before the
    /// canvas does, which is the arrange pass that sets <see cref="IUIComponent.RenderSize"/> in the first place.
    /// </summary>
    public Rect WorldAcross(Size<double> viewport)
    {
        var topLeft = ScreenToWorld(Vector2<double>.Zero);
        var bottomRight = ScreenToWorld(new Vector2<double>(viewport.Width, viewport.Height));

        return new Rect(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
    }

    /// <summary>Where a world point lands on screen. Public because no drawing tool can be written without it.</summary>
    public Vector2<double> WorldToScreen(Vector2<double> world) => world * Scale + Offset;

    /// <summary>What a screen point is in the world.</summary>
    public Vector2<double> ScreenToWorld(Vector2<double> screen) => (screen - Offset) * (1.0 / Scale);

    /// <summary>A length measured on SCREEN, said in world units. Every tolerance - what counts as a hit, how close a
    /// snap pulls - is a screen distance: at 20x nobody can hit a thin line given in world units.</summary>
    public Double ScreenToWorldLength(Double screenPixels) => screenPixels / Scale;

    /// <summary>Moves the camera by a distance measured on screen.</summary>
    public void PanBy(Vector2<double> screenDelta)
    {
        StopCoasting();
        SetCurrentValue(OffsetProperty, Offset + screenDelta);
    }

    /// <summary>The part of the viewport a person can actually see the plane through: everything a DOCKED pane has
    /// taken is gone from it. The honest answer to "where is the middle", which a minimap or a ruler wants and
    /// <see cref="ViewportSize"/> does not give.</summary>
    public Rect UsableBounds
    {
        get
        {
            var size = ViewportSize;
            var taken = _chromeLayer?.Inset() ?? new Thickness(0);

            var width = Math.Max(1, size.Width - taken.Left - taken.Right);
            var height = Math.Max(1, size.Height - taken.Top - taken.Bottom);

            return new Rect(taken.Left, taken.Top, width, height);
        }
    }

    /// <summary>Puts the camera where the given piece of world fills the USABLE viewport, with room to spare: a docked
    /// panel is a wall, and fitting behind one puts half the drawing where nobody can look at it.</summary>
    public void ScaleToFit(Rect world, Double padding = 24)
    {
        var room = UsableBounds;
        if (world.Width <= 0 || world.Height <= 0 || room.Width <= 0 || room.Height <= 0) return;

        var usable = new Size<double>(Math.Max(1, room.Width - padding * 2), Math.Max(1, room.Height - padding * 2));
        var scale = Math.Clamp(Math.Min(usable.Width / world.Width, usable.Height / world.Height), MinScale, MaxScale);

        StopZoom();
        SetCurrentValue(ScaleProperty, scale);
        CenterOn(new Vector2<double>(world.X + world.Width / 2, world.Y + world.Height / 2));
    }

    /// <summary>Puts the camera on ONE item: centered, and zoomed so it fills the usable viewport. A flat item - a line
    /// has no height - is looked at through the square that holds it, since fitting to a box with a zero side does
    /// nothing at all.</summary>
    public void ZoomTo(ICanvasItem item, Double padding = 40)
    {
        if (item == null) return;

        var box = item.Bounds;
        if (box.Width > 0 && box.Height > 0)
        {
            ScaleToFit(box, padding);
            return;
        }

        var span = Math.Max(Math.Max(box.Width, box.Height), 1);
        ScaleToFit(new Rect(box.X + box.Width / 2 - span / 2, box.Y + box.Height / 2 - span / 2, span, span), padding);
    }

    /// <summary>Moves the camera - and only the camera - so a piece of world is on screen. Does not zoom: something
    /// already the right size does not need resizing to be looked at. Something partly in view is moved just far
    /// enough to be whole; something wholly out of view is brought to the middle - pressed against the edge it could
    /// stand just outside it, a node not yet built has no size to be measured in by.</summary>
    public void BringIntoView(Rect world)
    {
        var size = ViewportSize;
        if (size.Width <= 0 || size.Height <= 0) return;

        var topLeft = WorldToScreen(new Vector2<double>(world.X, world.Y));
        var bottomRight = WorldToScreen(new Vector2<double>(world.X + world.Width, world.Y + world.Height));

        if (bottomRight.X <= 0 || topLeft.X >= size.Width || bottomRight.Y <= 0 || topLeft.Y >= size.Height)
        {
            CenterOn(new Vector2<double>(world.X + world.Width / 2, world.Y + world.Height / 2));
            return;
        }

        var dx = Shift(topLeft.X, bottomRight.X, size.Width);
        var dy = Shift(topLeft.Y, bottomRight.Y, size.Height);

        if (dx != 0 || dy != 0) PanBy(new Vector2<double>(dx, dy));
    }

    /// <summary>Flies the camera, over <see cref="FlightSeconds"/>, until a piece of world is wholly in the usable
    /// viewport: not at all when it already is, just far enough when it is partly, its middle to the middle when it is
    /// not in view. The zoom only goes down, for a piece too big to be seen whole - a small one stays small. The plane's
    /// edges hold; a hand on the camera, the wheel, or the camera placed by code ends the flight where it is.</summary>
    public void FlyTo(Rect world)
    {
        if (ViewportSize.Width <= 0 || ViewportSize.Height <= 0 || !Double.IsFinite(world.X) || !Double.IsFinite(world.Y) ||
            !Double.IsFinite(world.Width) || !Double.IsFinite(world.Height))
        {
            return;
        }

        var restarted = _flight.IsActive;
        StopZoom();

        var room = HasPlaneBounds ? Room(Scale, out _, out _) : UsableBounds;
        var margin = Math.Clamp(FitMargin, 0, 0.45);
        var scale = Scale;
        if (world.Width > 1e-9) scale = Math.Min(scale, room.Width * (1 - margin * 2) / world.Width);
        if (world.Height > 1e-9) scale = Math.Min(scale, room.Height * (1 - margin * 2) / world.Height);
        scale = Math.Min(Math.Clamp(scale, MinScale, MaxScale), Scale);
        if (scale < Scale && HasPlaneBounds) room = Room(scale, out _, out _);

        var roomMiddle = new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2);
        var offset = scale < Scale
            ? roomMiddle - new Vector2<double>(world.X + world.Width / 2, world.Y + world.Height / 2) * scale
            : Offset + IntoView(world, room);
        Fly(offset, scale, restarted);
    }

    /// <summary>Flies the camera, over <see cref="FlightSeconds"/>, to stand at <paramref name="offset"/> and
    /// <paramref name="scale"/> - a place gone to and gone back to, such as a link's or the one before it. The scale is
    /// held to the zoom's limits and the plane's edges hold; a hand on the camera ends the flight where it is.</summary>
    public void FlyToCamera(Vector2<double> offset, double scale)
    {
        if (ViewportSize.Width <= 0 || ViewportSize.Height <= 0 || !Double.IsFinite(offset.X) ||
            !Double.IsFinite(offset.Y) || !Double.IsFinite(scale) || scale <= 0)
        {
            return;
        }

        var restarted = _flight.IsActive;
        StopZoom();
        var allowed = Math.Clamp(scale, MinScale, MaxScale);
        if (allowed != scale)
        {
            var usable = UsableBounds;
            var middle = new Vector2<double>(usable.X + usable.Width / 2, usable.Y + usable.Height / 2);
            var looked = (middle - offset) * (1.0 / scale);
            offset = middle - looked * allowed;
        }

        Fly(offset, allowed, restarted);
    }

    private void Fly(Vector2<double> offset, Double scale, bool restarted)
    {
        offset = ClampToPlane(offset, scale);
        if (scale == Scale && (offset - Offset).Length() < 0.01) return;

        var usable = UsableBounds;
        var middle = new Vector2<double>(usable.X + usable.Width / 2, usable.Y + usable.Height / 2);
        _flightFrom = ScreenToWorld(middle);
        _flightTo = (middle - offset) * (1.0 / scale);
        _flightFromScale = Scale;
        _flightToScale = scale;
        _flightRun++;
        _flight.Easing = restarted ? EaseOutFlight : EaseInOutFlight;
        _flight.Start(FlightSeconds);
    }

    private Vector2<double> IntoView(Rect world, Rect room)
    {
        var topLeft = WorldToScreen(new Vector2<double>(world.X, world.Y));
        var bottomRight = WorldToScreen(new Vector2<double>(world.X + world.Width, world.Y + world.Height));
        if (bottomRight.X <= room.X || topLeft.X >= room.Right || bottomRight.Y <= room.Y || topLeft.Y >= room.Bottom)
        {
            var middle = new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2);
            return middle - (topLeft + bottomRight) * 0.5;
        }

        return new Vector2<double>(Shift(topLeft.X - room.X, bottomRight.X - room.X, room.Width),
            Shift(topLeft.Y - room.Y, bottomRight.Y - room.Y, room.Height));
    }

    private void StepFlight(Double along)
    {
        var run = _flightRun;
        var room = UsableBounds;
        var middle = new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2);
        var looking = _flightFrom + (_flightTo - _flightFrom) * along;
        _flying = true;

        try
        {
            if (_flightFromScale != _flightToScale)
            {
                var scale = along >= 1
                    ? _flightToScale
                    : Math.Exp(Math.Log(_flightFromScale) + (Math.Log(_flightToScale) - Math.Log(_flightFromScale)) * along);
                _holdingPoint = true;

                try
                {
                    SetCurrentValue(ScaleProperty, Math.Clamp(scale, MinScale, MaxScale));
                }
                finally
                {
                    _holdingPoint = false;
                }

                if (run != _flightRun) return;
            }

            SetCurrentValue(OffsetProperty, middle - looking * Scale);
        }
        finally
        {
            _flying = false;
        }
    }

    /// <summary>The world point in the middle of the usable viewport - the one thing about the camera that means the
    /// same in a window of another size, which is why it and not the origin in pixels is what gets written down.
    /// </summary>
    public Vector2<double> Looking
    {
        get
        {
            var room = UsableBounds;

            return ScreenToWorld(new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2));
        }
    }

    private Vector2<double>? _lookWanted;
    private Thickness _lastInset = new(-1);
    private Thickness _clampedInset = new(-1);

    private static bool Same(Thickness one, Thickness other) =>
        Math.Abs(one.Left - other.Left) < 0.01 && Math.Abs(one.Top - other.Top) < 0.01
        && Math.Abs(one.Right - other.Right) < 0.01 && Math.Abs(one.Bottom - other.Bottom) < 0.01;

    /// <summary>Look at a world point - now, or as soon as the canvas is on screen: a saved setup arrives before the
    /// first layout, and a viewport of nothing has no middle.</summary>
    public void Look(Vector2<double> world)
    {
        if (ViewportSize is { Width: > 0, Height: > 0 })
        {
            CenterOn(world);
            return;
        }

        _lookWanted = world;
        InvalidateArrange();
    }

    /// <summary>Puts a world point in the middle of the USABLE viewport - the middle of what is not behind a docked
    /// panel.</summary>
    public void CenterOn(Vector2<double> world)
    {
        StopCoasting();
        CenterOn(world, ViewportSize);
    }

    // ...against a viewport SAID rather than read. Inside an arrange pass RenderSize is still what the canvas used to
    // be - this pass is what sets it - and centering then lands against a size of nothing.
    private void CenterOn(Vector2<double> world, Size<double> viewport)
    {
        var taken = _chromeLayer?.Inset() ?? new Thickness(0);
        var width = Math.Max(1, viewport.Width - taken.Left - taken.Right);
        var height = Math.Max(1, viewport.Height - taken.Top - taken.Bottom);
        var middle = new Vector2<double>(taken.Left + width / 2, taken.Top + height / 2);

        SetCurrentValue(OffsetProperty, middle - world * Scale);
    }

    /// <summary>How much of the viewport a fit leaves empty round what it is showing, as a fraction. A drawing pressed
    /// against the edges of the screen reads as one that has been cut off.</summary>
    public static readonly AdamantiumProperty FitMarginProperty = AdamantiumProperty.Register(nameof(FitMargin),
        typeof(Double), typeof(InfiniteCanvas), new PropertyMetadata(0.08));

    public Double FitMargin
    {
        get => GetValue<Double>(FitMarginProperty);
        set => SetValue(FitMarginProperty, value);
    }

    /// <summary>Points the camera at a box in the WORLD and zooms so the whole of it is in view. A box with no size is
    /// CENTERED at the zoom already in hand rather than zoomed to infinity.</summary>
    public void Fit(Rect world)
    {
        var room = UsableBounds;
        if (room.Width <= 1 || room.Height <= 1) return;

        StopZoom();

        var middle = new Vector2<double>(world.X + world.Width / 2, world.Y + world.Height / 2);
        var margin = Math.Clamp(FitMargin, 0, 0.45);

        if (world.Width > 1e-6 && world.Height > 1e-6)
        {
            var wide = room.Width * (1 - margin * 2) / world.Width;
            var tall = room.Height * (1 - margin * 2) / world.Height;

            SetCurrentValue(ScaleProperty, Math.Clamp(Math.Min(wide, tall), MinScale, MaxScale));
        }

        CenterOn(middle);
    }

    /// <summary>Brings what is SELECTED into view. Nothing selected is not a failure - there is nothing to look at, and
    /// moving the camera would answer a question nobody asked.</summary>
    public bool FitSelection()
    {
        if (SelectionBounds is not { } bounds) return false;

        Fit(bounds);
        return true;
    }

    /// <summary>Brings the WHOLE of what is on the plane into view - of the current mode, because what the other mode
    /// holds is not being looked at.</summary>
    public bool FitAll()
    {
        var any = false;
        double left = 0, top = 0, right = 0, bottom = 0;

        foreach (var item in ShownItems())
        {
            var box = item.Bounds;
            if (box.Width <= 0 && box.Height <= 0 && !any) continue;

            if (!any)
            {
                left = box.X;
                top = box.Y;
                right = box.X + box.Width;
                bottom = box.Y + box.Height;
                any = true;
                continue;
            }

            left = Math.Min(left, box.X);
            top = Math.Min(top, box.Y);
            right = Math.Max(right, box.X + box.Width);
            bottom = Math.Max(bottom, box.Y + box.Height);
        }

        if (!any) return false;

        Fit(new Rect(left, top, right - left, bottom - top));
        return true;
    }

    /// <summary>Back to the view that was saved - the world's origin at one to one until a bookmark says otherwise. The
    /// plane has no edges and therefore no corner to scroll back to, so getting lost on it has to have a way out.
    /// </summary>
    public void ResetCamera()
    {
        StopZoom();
        SetCurrentValue(ScaleProperty, Math.Clamp(HomeScale, MinScale, MaxScale));
        CenterOn(HomeAt);
    }

    /// <summary>Zooms about the middle of what can be seen - what a plus or a minus button means, as against the wheel,
    /// which zooms about the pointer. Writing <see cref="Scale"/> instead would zoom about the world's ORIGIN, usually
    /// not on screen at all.</summary>
    public void ZoomBy(Double factor)
    {
        var room = UsableBounds;

        ZoomAt(new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2), factor);
    }

    /// <summary>Zooms about a point ON SCREEN, keeping the world under it still - what the wheel does.</summary>
    public void ZoomAt(Vector2<double> screen, Double factor)
    {
        StopCoasting();
        _zoomAnchorScreen = screen;
        _zoomAnchorWorld = ScreenToWorld(screen);

        _zoom.Rate = ZoomSmoothRate;
        _zoom.EaseBy(Math.Log(factor), Math.Log(MinScale), Math.Log(MaxScale));
    }

    /// <summary>Sets the scale straight, with no easing, keeping a screen point still.</summary>
    public void SetScaleAt(Vector2<double> screen, Double scale)
    {
        StopZoom();
        ScaleHolding(screen, scale);
    }

    // Whoever HOLDS a point while the scale is written says so - the wheel, the buttons, SetScaleAt. Nobody holding one
    // means the middle of the viewport is held instead.
    private bool _holdingPoint;

    private void KeepTheMiddle(Double was)
    {
        if (_holdingPoint || _zoom.IsActive || was <= 0 || !_cameraPlaced)
        {
            return;
        }

        var room = UsableBounds;
        var middle = new Vector2<double>(room.X + room.Width / 2, room.Y + room.Height / 2);
        var world = (middle - Offset) * (1.0 / was);

        SetCurrentValue(OffsetProperty, middle - world * Scale);

        // A number typed into the panel is a finished gesture by itself.
        RememberLayout();
    }

    private void ApplyZoomLevel(Double level)
    {
        _holdingPoint = true;

        try
        {
            SetCurrentValue(ScaleProperty, Math.Clamp(Math.Exp(level), MinScale, MaxScale));
        }
        finally
        {
            _holdingPoint = false;
        }

        SetCurrentValue(OffsetProperty, _zoomAnchorScreen - _zoomAnchorWorld * Scale);
    }

    private void StopZoom()
    {
        _zoom.Stop();
        StopCoasting();
    }

    // Stopped where it is - but never left past an edge: a spring-back cut short, or a flick's band, lands on it.
    private void StopCoasting()
    {
        _coast.Stop();
        _zoomCoast.Stop();
        _glide.Stop();
        _edgeCoast.Stop();
        _flight.Stop();
        Reclamp();
    }

    private static void OnInertiaSwitched(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not InfiniteCanvas canvas || e.NewValue is true) return;

        var moving = canvas._coast.IsActive || canvas._zoomCoast.IsActive || canvas._edgeCoast.IsActive;
        canvas.StopCoasting();
        if (moving) canvas.RememberLayout();
    }

    private void CatchCamera()
    {
        var moving = _zoom.IsActive || _coast.IsActive || _zoomCoast.IsActive || _glide.IsActive || _edgeCoast.IsActive ||
                     _flight.IsActive;

        StopZoom();
        if (moving) RememberLayout();
    }

    private void Travel(Vector2<double> to)
    {
        var by = to - _travel;

        // What the edge let through is what the camera traveled: a step it stops is no step, and a coast ends there.
        var before = Offset;
        SetCurrentValue(OffsetProperty, Offset + by);
        _travel += Offset - before;
    }

    private void ApplyCoastedZoom(Double level) => ScaleHolding(_zoomCoastAt, Math.Exp(level));

    private void ScaleHolding(Vector2<double> screen, Double scale)
    {
        var world = ScreenToWorld(screen);
        _holdingPoint = true;

        try
        {
            SetCurrentValue(ScaleProperty, Math.Clamp(scale, MinScale, MaxScale));
        }
        finally
        {
            _holdingPoint = false;
        }

        SetCurrentValue(OffsetProperty, screen - world * Scale);
    }

    // The step the camera makes readable: GridSpacing multiplied or divided by whole powers of GridCoarsening until two
    // marks are at least MinGridPitch apart on screen. Powers, so what is read off the grid stays round.
    private Double Coarsened(Double spacing)
    {
        if (spacing <= 0) return 0;

        var coarsening = Math.Max(2, GridCoarsening);
        var pitch = Math.Max(1, MinGridPitch);
        var step = spacing;

        while (step * Scale < pitch) step *= coarsening;
        while (step * Scale >= pitch * coarsening) step /= coarsening;

        return step;
    }

    // WHAT IS ON THE PLANE IS NOT DRAWN HERE, and neither is the chrome over it: the canvas's own pass is one place in
    // paint order - underneath everything - and the plane has many. The items are drawn by the stack of layers cut from
    // the scene's order; the frame round what is selected goes with the layer that holds it.
    protected override void OnRender(IDrawingContext context)
    {
        base.OnRender(context);

        var size = ViewportSize;
        if (size.Width <= 0 || size.Height <= 0) return;

        var session = context.ForControl(this);

        // GLASS: no ground at all, so whatever the canvas is laid over shows through. Skipped rather than painted
        // transparent - the ground is one quad over the whole viewport, and a mark-up layer should not pay for a
        // surface it does not have.
        if (GridStyle != CanvasGridStyle.Transparent) DrawGround(session, new Rect(ViewportOrigin.X, ViewportOrigin.Y,
            size.Width, size.Height));
    }

    // What the canvas draws is drawn in TWO places - here and in the layers - so the two are marked together. Anything
    // that changes the picture goes through this rather than InvalidateRender.
    internal void Repaint()
    {
        InvalidateRender(false);

        Drawn(layer => layer.Repaint());

        RepaintGlass();
    }

    /// <summary>Draws the glass again - what the tool is making and the pointer's marks - leaving the layers under it as
    /// they are. The canvas does it after each pointer event a tool handled and after a tool is canceled.</summary>
    public void RepaintGlass() => _front?.InvalidateRender(false);

    /// <summary>Everything on the plane, wherever it is - what a whole graph is, as against what can be seen of one.
    /// Saving a document is the case: a node left three screens away is still in it.</summary>
    public IEnumerable<ICanvasItem> ItemsHere() => Scene?.Items ?? (IEnumerable<ICanvasItem>)Array.Empty<ICanvasItem>();

    /// <summary>What is shown on the plane inside a world rectangle: what is drawn there, and what a press, a band, a
    /// rubber or a tool can reach - an item <see cref="IsShown"/> hides is left out.</summary>
    public IEnumerable<ICanvasItem> ItemsHere(Rect world)
    {
        if (Scene is not { } scene)
        {
            return Array.Empty<ICanvasItem>();
        }

        _isShown ??= IsShown;
        return scene.ItemsIn(world).Where(_isShown);
    }

    /// <summary>Everything shown on the plane, wherever it is: <see cref="ItemsHere()"/> less what <see cref="IsShown"/>
    /// hides - what fitting the view to the drawing, a frame catching what lies in it and the map count.</summary>
    public IEnumerable<ICanvasItem> ShownItems()
    {
        _isShown ??= IsShown;
        return ItemsHere().Where(_isShown);
    }

    /// <summary>Whether an item of the scene is shown on the plane now; every item by default. An item hidden stays in
    /// the scene - its place in the paint order, the history's steps that name it - but is not drawn, not reached by a
    /// press, a band or a tool, and is neither selected nor left selected: what a view shows of a document, not an edit
    /// of it. Asked of the scene's own items; a group's children go with their group. A derived canvas that hides some
    /// calls <see cref="RefreshShown"/> whenever what it hides changes.</summary>
    protected virtual bool IsShown(ICanvasItem item) => true;

    /// <summary>What <see cref="IsShown"/> says changed: the items it hides now are let go of by the selection, the plane
    /// is drawn again, <see cref="PlaneChanged"/> is raised and the commands that answer from what is shown ask again.
    /// </summary>
    protected void RefreshShown()
    {
        Forget();
        SyncElements();
        Repaint();
        PlaneChanged?.Invoke(this, EventArgs.Empty);
        Refresh();
    }

    /// <summary>Draws what the TOOL is making but has not put on the plane yet - a stroke still under the pen, a shape
    /// being dragged out, the selection band. On top of everything, which is where it is going.</summary>
    public void DrawInProgress(IDrawingSession session)
    {
        Tool?.Render(session, this);
        if (_erasing != null) _penEraser.Render(session, this);
    }

    /// <summary>Draws an item that is on no layer - what a tool is making - on the glass, the way a layer would draw it.
    /// Only while the glass is being drawn, from a tool's <see cref="ICanvasTool.Render"/>.</summary>
    public void DrawLoose(IDrawingSession session, ICanvasItem item)
    {
        if (item != null && DrawingOnGlass(session, item) is { } drawing) item.Render(drawing);
    }

    /// <summary>The drawing <see cref="DrawLoose"/> hands an item - for a tool that draws it with something more, the
    /// point under the pointer. Null when the canvas has no glass.</summary>
    public CanvasDrawing DrawingOnGlass(IDrawingSession session, ICanvasItem item) =>
        _front?.Places.For(session, this, item);

    /// <summary>A drawing on the glass for something that is not an item - a wire still being pulled - stored under
    /// <paramref name="key"/> and stated from <paramref name="origin"/>, in world units. Null when the canvas has no
    /// glass. Only while the glass is being drawn.</summary>
    public CanvasDrawing DrawingOnGlass(IDrawingSession session, object key, Vector2<double> origin) =>
        _front?.Places.For(session, this, key, origin, CanvasTransform.None, default);

    /// <summary>The world rectangle an item is cut to as it is drawn, or <see cref="Rect.Empty"/> - the default - for none:
    /// a mark confined to the sheet it was made on. The cut follows the camera without the item being drawn again.
    /// </summary>
    protected internal virtual Rect ClipOf(ICanvasItem item) => Rect.Empty;

    /// <summary>Whether the frame belongs straight AFTER this item - true for the topmost selected thing that a layer
    /// draws itself. Asked by the layers as they paint.</summary>
    public bool ChromeGoesAfter(ICanvasItem item) => _chromeAfter != null && ReferenceEquals(item, _chromeAfter);

    /// <summary>Whether the frame belongs BEFORE this item - true when what is held is a CONTROL, which no layer draws:
    /// the frame then goes at the start of the first drawn run above it.</summary>
    public bool ChromeGoesBefore(ICanvasItem item) => _chromeBefore != null && ReferenceEquals(item, _chromeBefore);

    /// <summary>Whether the frame has nowhere on the plane to be drawn and falls to the glass - what happens when what
    /// is held is at the very top, or off the screen entirely.</summary>
    public bool ChromeGoesOnGlass => _chromeOnGlass;

    /// <summary>Draws the frame round what is selected, with placements held by <paramref name="places"/>.</summary>
    internal void DrawChrome(IDrawingSession session, CanvasPlacements places)
    {
        // Not while the controls are being USED: nothing on the plane can be edited in that mode, and a frame drawn
        // there is a handle that does not work.
        if (!IsDesignMode || SelectionBounds is not { } bounds || SelectionBrush == null) return;

        DrawManipulation(places.For(session, this, _chromeKey, default, CanvasTransform.None, default), bounds);
    }

    private readonly object _chromeKey = new();

    /// <summary>Draws what belongs to the POINTER rather than to the plane - the snap mark it has caught and the plate
    /// saying where it is. Always on the glass: a plate read through the drawing it measures is no plate at all.
    /// </summary>
    public void DrawPointer(IDrawingSession session)
    {
        if (_snap is not { } at || SnapMarkBrush == null || SnapMarkSize <= 0) return;

        var mark = WorldToScreen(at);
        var half = SnapMarkSize / 2;

        session.DrawEllipse(new Rect(mark.X - half, mark.Y - half, SnapMarkSize, SnapMarkSize),
            SnapMarkBrush, 0, 360, EllipseType.Sector);

        DrawReadout(session, at);
    }

    // WHERE THE FRAME GOES, worked out once whenever the stack or the selection changes rather than per item as the
    // layers paint.
    private void MarkChrome()
    {
        _chromeAfter = null;
        _chromeBefore = null;
        _chromeOnGlass = false;

        if (Held is not { } held) return;

        var found = false;

        foreach (var (hosted, items) in _runs)
        {
            if (!found)
            {
                foreach (var item in items)
                {
                    if (!ReferenceEquals(item, held)) continue;

                    found = true;
                    break;
                }

                if (!found) continue;

                // Drawn by its own layer, so the frame follows it there. A control is not drawn by anybody, and the
                // search goes on: the frame belongs at the start of the first run that IS drawn above it.
                if (!hosted)
                {
                    _chromeAfter = held;
                    return;
                }

                continue;
            }

            if (hosted || items.Count == 0) continue;

            _chromeBefore = items[0];
            return;
        }

        // Nothing is drawn over it - or it is not on the screen at all, in which case the frame is what says so.
        _chromeOnGlass = true;
    }

    // THE TOPMOST OF WHAT IS HELD. One frame is drawn round the whole selection, so it stands at the place of the one
    // furthest forward - anywhere lower and it would be cut by something the selection itself contains.
    private ICanvasItem Held
    {
        get
        {
            if (!IsDesignMode || _selection.Count == 0) return null;

            var top = _selection[0];

            for (var i = 1; i < _selection.Count; i++)
            {
                if (_selection[i].Order > top.Order) top = _selection[i];
            }

            return top;
        }
    }

    // ONE rectangle for the whole ground: the shader decides per pixel, from the world coordinate under it, whether it
    // is on a mark. A rectangle per mark was about a thousand a frame at 1:1 and could anti-alias none of them.
    private void DrawGround(IDrawingSession session, Rect viewport)
    {
        _ground.Marks = (CanvasGridMarks)GridStyle;
        _ground.Offset = Offset + new Vector2<double>(viewport.X, viewport.Y);
        _ground.Scale = Scale;
        // The step ALREADY coarsened - the same number EffectiveGridSpacing reports, so a ruler and a snap agree with
        // what is actually drawn.
        _ground.Spacing = EffectiveGridSpacing;
        _ground.Coarsening = GridCoarsening;
        _ground.MinPitch = MinGridPitch;
        _ground.MarkSize = GridStyle == CanvasGridStyle.Dots ? GridDotSize : GridThickness;
        ColorGround();

        session.DrawRectangle(_ground, viewport);
    }

    private void ColorGround()
    {
        _ground.Background = ColorOf(Background, new Color(0, 0, 0, 0));
        _ground.Color = ColorOf(GridBrush, new Color(0, 0, 0, 0));
        _ground.AxisColor = ColorOf(AxisBrush, new Color(0, 0, 0, 0));
    }

    private static void OnGroundBrushSet(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        (component as InfiniteCanvas)?.FollowGroundBrush(e.Property, e.NewValue as Brush);

    private void FollowGroundBrush(AdamantiumProperty property, Brush brush)
    {
        if (brush == null)
        {
            Follow(property, null);
            return;
        }

        brush.Changed += OnGroundBrushChanged;
        Follow(property, () => brush.Changed -= OnGroundBrushChanged);
    }

    private void OnGroundBrushChanged(object sender, EventArgs e)
    {
        ColorGround();
    }

    // The plate that says where the pointer is, BESIDE it: a number drawn where the mark is would cover the very
    // crossing it is about.
    private void DrawReadout(IDrawingSession session, Vector2<double> world)
    {
        // A point of the drawing caught says what kind it is, whether or not the plate shows where the pointer is.
        var kind = string.IsNullOrEmpty(_snapKind) ? null : _snapKind;
        if ((!ShowsPointerReadout && kind == null) || !_pointerInside || ReadoutSize <= 0) return;
        if (HandleBrush is not { } plate || SelectionBrush is not SolidColorBrush ink) return;

        // Invariant, so the decimal separator is a point whatever the machine's language is: under a comma locale the
        // pair read as one number with too many digits.
        var where = ShowsPointerReadout
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.##}; {1:0.##}", world.X, world.Y)
            : null;
        var text = kind == null ? where : where == null ? kind : kind + "   " + where;
        var size = ShapeReadout(text);
        if (size.Width <= 0 || size.Height <= 0) return;

        const double padding = 5;
        const double away = 14;

        var room = ViewportSize;
        var box = new Rect(_pointer.X + away, _pointer.Y + away,
            size.Width + padding * 2, size.Height + padding * 2);

        // Flipped to the other side of the pointer rather than merely clamped: a plate that slid along the edge would
        // sit under the pointer at the corner, which is the one place it must not be.
        if (box.X + box.Width > room.Width) box = new Rect(_pointer.X - away - box.Width, box.Y, box.Width, box.Height);
        if (box.Y + box.Height > room.Height) box = new Rect(box.X, _pointer.Y - away - box.Height, box.Width, box.Height);

        session.DrawRectangle(plate, box, PenOf(SelectionBrush, ref _selectionPen, ref _selectionPenBrush));

        session.DrawText(
            new TextRenderingParameters
            {
                HorizontalTextAlignment = HorizontalTextAlignment.Left,
                VerticalTextAlignment = VerticalTextAlignment.Top,
                TextTrimming = TextTrimming.None,
                TextWrapping = TextWrapping.NoWrap,
                Color = ink.Color,
                TextArea = new Rectangle<int>(
                    new Vector2F((float)(box.X + padding), (float)(box.Y + padding)).As<int>(), size.As<int>())
            },
            size, _readout, SelectionBrush, Brushes.Transparent, Brushes.Transparent);
    }

    // Shaped only when the digits actually change - the pointer moves far more often than the numbers it is over do.
    private Size<double> ShapeReadout(string text)
    {
        var font = DefaultFontFamily;
        if (font == null) return default;

        if (_readout == null || !ReferenceEquals(_readoutFont, font))
        {
            _readout = new TextLayout(font.Typeface, font.Fonts[0]);
            _readoutFont = font;
            _readoutText = null;
        }

        if (_readoutText == text) return _readoutSize;

        _readoutSize = _readout.ProcessText(text, ReadoutSize, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap,
            TextTrimming.None, HorizontalTextAlignment.Left, VerticalTextAlignment.Top, false);
        _readoutText = text;

        return _readoutSize;
    }

    // The manipulation frame: one box round everything selected, with eight grips on it. Drawn in SCREEN pixels and
    // never scaled - a grip that grew with the zoom would be part of the drawing, which is exactly what it is not. Every
    // piece rides a placement worked out from the camera, so a pan or a zoom carries the frame without drawing it again.
    private void DrawManipulation(CanvasDrawing drawing, Rect bounds)
    {
        if (!SharesFrame(_selection))
        {
            DrawOutlines(drawing);
            return;
        }

        var session = drawing.Session;
        var pen = PenOf(SelectionBrush, ref _selectionPen, ref _selectionPenBrush);
        var turn = SelectionTurn;
        var grip = HandleBrush ?? SelectionBrush;

        // Only the grips that would ANSWER: one drawn where nothing can be dragged is an invitation to a gesture that
        // does nothing.
        var offered = OfferedHandles;
        var corners = offered.HasFlag(CanvasHandles.Corners);
        var sides = offered.HasFlag(CanvasHandles.Sides);

        // A frame round ONE thing whose own shape says where it is - a line, a curve - is the same mistake one size
        // larger: the box of a diagonal is mostly nowhere near the shape. SEVERAL things at once are the exception:
        // a band round five says nothing by itself, and its box is the only mark that says what was caught. TURNED,
        // the frame is always drawn: it is what says the shape is turned.
        if (turn != null || corners || sides || _selection.Count > 1)
        {
            // Each edge a unit square stretched along it: the edge's length on screen is not a world length - the
            // frame is held off by half a grip in pixels - so no one scale carries it.
            for (var edge = 0; edge < 4; edge++)
            {
                var side = edge;
                DrawEdge(drawing, () => Edge(bounds, turn, side));
            }
        }
        else if (_selection.Count == 1 && _selection[0].SelectionOutlines is { } outlines)
        {
            DrawSelectionOutlines(drawing, outlines);
        }

        if (HandleSize <= 0) return;

        // BEFORE the frame's own grips: an item reshaped by its points usually offers no frame grips at all, and its
        // points would then be hidden on exactly the items that have nothing else.
        if (turn == null) DrawPointHandles(drawing, pen, grip);

        var half = HandleSize / 2;
        var box = new Rect(-half, -half, HandleSize, HandleSize);

        for (var at = 0; at < 8; at++)
        {
            // Grips come round the frame, so they ALTERNATE: corner, middle, corner, middle. A turned frame has its
            // corners only.
            var wanted = at % 2 == 0 ? corners : sides && turn == null;
            if (!wanted) continue;

            var which = at;
            session.DrawRectangle(grip, box, ProceduralGeometry.CornerRadius.Empty, pen,
                drawing.PartBy(() => Pin(GripAt(bounds, turn, which))));
        }
    }

    private void DrawOutlines(CanvasDrawing drawing)
    {
        foreach (var item in _selection)
        {
            if (!item.IsPlaced) continue;

            var box = item.Bounds;
            CanvasTransform? turn = item is ICanvasTransformed { Transform.IsSomething: true } turned
                ? turned.Transform
                : null;

            // An item with outlines of its own is marked by them here too, unless it is turned.
            if (turn == null && item.Handles == CanvasHandles.None && item.SelectionOutlines is { } outlines)
            {
                DrawSelectionOutlines(drawing, outlines);
                continue;
            }

            for (var edge = 0; edge < 4; edge++)
            {
                var side = edge;
                DrawEdge(drawing, () => Edge(box, turn, side));
            }
        }
    }

    private static readonly Rect UnitEdge = new(0, -0.5, 1, 1);

    // One edge of the selection's marks, a pixel wide, carried by the placement it is given.
    private void DrawEdge(CanvasDrawing drawing, Func<Matrix4x4F> where) =>
        drawing.Session.DrawRectangle(SelectionBrush, UnitEdge, ProceduralGeometry.CornerRadius.Empty, null,
            drawing.PartBy(where));

    // The POINTS of a single selected item that has them, in screen pixels like every other grip.
    private void DrawPointHandles(CanvasDrawing drawing, Pen pen, Brush brush)
    {
        if (IsReadOnly || _selection.Count != 1 || _selection[0] is not ICanvasPoints shaped) return;

        var half = HandleSize / 2;
        var box = new Rect(-half, -half, HandleSize, HandleSize);

        foreach (var point in shaped.Points)
        {
            var world = point;
            drawing.Session.DrawEllipse(box, brush, pen, drawing.PartBy(() => Pin(WorldToScreen(world))));
        }
    }

    private static Matrix4x4F Pin(Vector2<double> screen) =>
        Matrix4x4.CreateTranslation<float>((float)screen.X, (float)screen.Y, 0);

    private Vector2<double> FrameCorner(Rect bounds, CanvasTransform? turn, int corner)
    {
        var frame = FrameOf(bounds);
        var point = corner switch
        {
            0 => new Vector2<double>(frame.X, frame.Y),
            1 => new Vector2<double>(frame.X + frame.Width, frame.Y),
            2 => new Vector2<double>(frame.X + frame.Width, frame.Y + frame.Height),
            _ => new Vector2<double>(frame.X, frame.Y + frame.Height)
        };

        if (turn is not { } turned) return point;

        var about = WorldToScreen(new Vector2<double>(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
        return turned.Apply(point, about);
    }

    // An item with no frame marked by its own outlines, each edge a pixel wide wherever the camera puts it.
    private void DrawSelectionOutlines(CanvasDrawing drawing, IReadOnlyList<IReadOnlyList<Vector2<double>>> outlines)
    {
        foreach (var outline in outlines)
        {
            if (outline == null || outline.Count < 2)
            {
                continue;
            }

            // Closed round, but two points are one edge, not the same edge twice.
            var edges = outline.Count > 2 ? outline.Count : 1;
            for (var corner = 0; corner < edges; corner++)
            {
                var from = outline[corner];
                var to = outline[(corner + 1) % outline.Count];
                DrawEdge(drawing, () => Segment(WorldToScreen(from), WorldToScreen(to)));
            }
        }
    }

    private Matrix4x4F Edge(Rect bounds, CanvasTransform? turn, int edge) =>
        Segment(FrameCorner(bounds, turn, edge), FrameCorner(bounds, turn, (edge + 1) % 4));

    // A unit edge stretched from one screen point to another.
    private Matrix4x4F Segment(Vector2<double> from, Vector2<double> to)
    {
        var along = to - from;
        var length = Math.Sqrt(along.X * along.X + along.Y * along.Y);

        return Matrix4x4.CreateScale<float>((float)length, 1, 1)
               * Matrix4x4.CreateRotationZ<float>((float)Math.Atan2(along.Y, along.X))
               * Pin(from);
    }

    private Vector2<double> GripAt(Rect bounds, CanvasTransform? turn, int grip)
    {
        var from = FrameCorner(bounds, turn, grip / 2);
        if (grip % 2 == 0) return from;

        var to = FrameCorner(bounds, turn, (grip / 2 + 1) % 4);
        return new Vector2<double>((from.X + to.X) / 2, (from.Y + to.Y) / 2);
    }

    /// <summary>A world rectangle as it lands on screen.</summary>
    public Rect ToScreen(Rect world)
    {
        var topLeft = WorldToScreen(new Vector2<double>(world.X, world.Y));
        var bottomRight = WorldToScreen(new Vector2<double>(world.X + world.Width, world.Y + world.Height));

        return new Rect(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
    }

    /// <summary>The manipulation frame of a selection, in screen pixels: its box held OFF by half a grip, so the grips
    /// stand against what is selected rather than half-buried in it.</summary>
    public Rect FrameOf(Rect bounds)
    {
        var clear = Math.Max(0, HandleSize) / 2;
        var frame = ToScreen(bounds);

        return new Rect(frame.X - clear, frame.Y - clear, frame.Width + clear * 2, frame.Height + clear * 2);
    }

    // A pen per brush, cached: these are drawn on every frame there is a selection, and a pen built per frame allocates
    // for every framed thing on screen.
    private static Pen PenOf(Brush brush, ref Pen pen, ref Brush was)
    {
        if (brush == null) return null;
        if (pen != null && ReferenceEquals(was, brush)) return pen;

        was = brush;
        pen = new Pen(brush);

        return pen;
    }

    // The grid is a shader, and a shader wants COLORS: anything that is not a plain color falls back to nothing
    // rather than being approximated into something the theme did not ask for.
    private static Color ColorOf(Brush brush, Color fallback) =>
        brush is SolidColorBrush solid ? solid.Color : fallback;

    // The stack the canvas fills itself: how many layers there are and what sort each is depends on the order of the
    // scene, so a template cannot state them - it states the place they go.
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _viewportPart = GetTemplateChild("PART_Viewport") as IInputComponent;
        // What the plane is looked at through cuts what it holds, whatever the template: beside a panel of the
        // template's own, a sheet wider than the view was drawn over the panel.
        if (_viewportPart is UIComponent viewport)
        {
            viewport.ClipToBounds = true;
        }

        _layers = GetTemplateChild("PART_Layers") as Panel;

        _front = GetTemplateChild("PART_Front") as CanvasFrontLayer;
        if (_front != null) _front.Owner = this;

        _chromeLayer = GetTemplateChild("PART_Chrome") as CanvasChromeLayer;
        if (_chromeLayer != null) _chromeLayer.Owner = this;

        ShowAppPanes();
        SyncChrome();

        ApplyDesignMode();
        SyncElements();

        _overlay = GetTemplateChild("PART_Overlay") as ContentPresenter;

        // The BLOCK that is placed and dragged: the grip and the panel travel together, because a grip that stayed put
        // while its panel moved would not be that panel's grip any more.
        _overlayRoot = GetTemplateChild("PART_OverlayRoot") as InputUIComponent ?? _overlay;
        _overlayGrip = GetTemplateChild("PART_OverlayGrip") as ButtonBase;

        // The inset the THEME asked for, saved before placing overwrites the margin.
        _inset = _overlayRoot?.Margin ?? new Thickness(0);

        if (_overlayRoot != null)
        {
            _overlayRoot.AddHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler(OnOverlayPressed), true);
            _overlayRoot.AddHandler(PointerEvents.PointerMovedEvent, new PointerEventHandler(OnOverlayMoved), true);
            _overlayRoot.AddHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnOverlayReleased), true);
        }

        if (_overlayGrip != null) _overlayGrip.Click += OnGripClicked;

        PlaceOverlay();
        TakeScrollBars();
        TakeInspector();
    }

    public override void OnRemoveTemplate()
    {
        base.OnRemoveTemplate();

        if (_overlayRoot != null)
        {
            _overlayRoot.RemoveHandler(PointerEvents.PointerPressedEvent, new PointerPressedEventHandler(OnOverlayPressed));
            _overlayRoot.RemoveHandler(PointerEvents.PointerMovedEvent, new PointerEventHandler(OnOverlayMoved));
            _overlayRoot.RemoveHandler(PointerEvents.PointerReleasedEvent, new PointerReleasedEventHandler(OnOverlayReleased));
        }

        if (_overlayGrip != null) _overlayGrip.Click -= OnGripClicked;

        LeaveScrollBars();
        LeaveInspector();
        Hosts(host => host.Owner = null);
        Drawn(drawn => drawn.Owner = null);

        if (_chromeLayer != null)
        {
            // Out of the old layer before it lets go, so the next template's layer can take them.
            HideAppPanes();
            _chromeLayer.Release();
            _chromeLayer.Owner = null;
        }

        _viewportPart = null;
        _layers = null;
        _chromeLayer = null;
        _overlay = null;
        _overlayRoot = null;
        _overlayGrip = null;
    }

    // The grip both opens the panel and carries it, and one press cannot be both: the press starts a drag and the
    // CLICK toggles, and a press that turned into a drag is not a click.
    private void OnGripClicked(object sender, RoutedEventArgs e)
    {
        if (_overlayMoved) return;

        SetCurrentValue(IsOverlayOpenProperty, !IsOverlayOpen);
    }

    private void OnOverlayPressed(object sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _overlayMoved = false;

        if (!IsOverlayDraggable || e.ChangedButton != MouseButtons.Left || _overlayRoot == null) return;

        var onGrip = OnGrip(e.OriginalSource);
        if (!onGrip && !IsChrome(e.OriginalSource)) return;

        _overlayFrom = e.GetPosition(ViewportElement);
        _overlayAt = OverlayPlacement == CanvasOverlayPlacement.Free
            ? OverlayOffset
            : new Vector2<double>(_overlayRoot.Bounds.X, _overlayRoot.Bounds.Y);

        _draggingOverlay = true;

        _overlayCaptured = !onGrip;
        if (_overlayCaptured)
        {
            e.Pointer.Capture(_overlayRoot);
        }
    }

    private bool OnGrip(object source)
    {
        if (_overlayGrip == null) return false;

        for (var at = source as IUIComponent; at != null; at = at.VisualParent)
        {
            if (ReferenceEquals(at, _overlayGrip)) return true;
            if (ReferenceEquals(at, _overlayRoot)) return false;
        }

        return false;
    }

    // What else the panel may be PICKED UP by: its own chrome - the edge, the padding, the background. Not the button
    // under the pointer: a panel dragged out from under a control takes away the capture that control just took.
    private bool IsChrome(object source)
    {
        var content = _overlay?.Content;

        for (var at = source as IUIComponent; at != null && !ReferenceEquals(at, _overlayRoot); at = at.VisualParent)
        {
            if (at is Control && !ReferenceEquals(at, content)) return false;
        }

        return true;
    }

    private void OnOverlayMoved(object sender, PointerEventArgs e)
    {
        if (!_draggingOverlay || _overlayRoot == null) return;

        var wanted = _overlayAt + (e.GetPosition(ViewportElement) - _overlayFrom);
        var room = ViewportSize;
        var size = _overlayRoot.RenderSize;

        // A press that has actually MOVED is a drag and no longer a click.
        if ((e.GetPosition(ViewportElement) - _overlayFrom).Length() > 3)
            _overlayMoved = true;

        // Held INSIDE the canvas: a panel dragged off the edge is a panel nobody can get back.
        SetCurrentValue(OverlayPlacementProperty, CanvasOverlayPlacement.Free);
        SetCurrentValue(OverlayOffsetProperty, new Vector2<double>(
            Math.Clamp(wanted.X, 0, Math.Max(0, room.Width - size.Width)),
            Math.Clamp(wanted.Y, 0, Math.Max(0, room.Height - size.Height))));

        e.Handled = true;
    }

    private void OnOverlayReleased(object sender, PointerReleasedEventArgs e)
    {
        e.Handled = true;
        if (!_draggingOverlay)
        {
            return;
        }

        _draggingOverlay = false;
        if (_overlayCaptured && ReferenceEquals(e.Pointer.Captured, _overlayRoot))
        {
            e.Pointer.Capture(null);
        }

        _overlayCaptured = false;
    }

    // The placement is the CANVAS's, so the control puts it on the part: a template cannot map one to the other, and
    // saying it in the theme would mean three themes having to agree about it.
    private void PlaceOverlay()
    {
        if (_overlay != null)
        {
            _overlay.Content = Overlay;

            // Closed, the content is COLLAPSED and not merely hidden: hidden it would still take its place, and the
            // grip would sit where it sat with the panel open, having got nothing out of the way.
            _overlay.Visibility = IsOverlayOpen ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_overlayRoot == null) return;

        // Gone ENTIRELY - grip and all - when nobody wants it or there is nothing in it: a grip with no panel behind
        // it is a handle that opens nothing.
        var wanted = IsOverlayVisible && Overlay != null;
        _overlayRoot.Visibility = wanted ? Visibility.Visible : Visibility.Collapsed;

        // Put somewhere by hand: held by its own margin from the top-left, the only placement that can say "here".
        if (OverlayPlacement == CanvasOverlayPlacement.Free)
        {
            _overlayRoot.HorizontalAlignment = HorizontalAlignment.Left;
            _overlayRoot.VerticalAlignment = VerticalAlignment.Top;
            _overlayRoot.Margin = new Thickness(OverlayOffset.X, OverlayOffset.Y, 0, 0);
            return;
        }

        _overlayRoot.Margin = _inset;
        _overlayRoot.HorizontalAlignment = OverlayPlacement switch
        {
            CanvasOverlayPlacement.TopRight or CanvasOverlayPlacement.BottomRight => HorizontalAlignment.Right,
            CanvasOverlayPlacement.TopCenter or CanvasOverlayPlacement.BottomCenter => HorizontalAlignment.Center,
            _ => HorizontalAlignment.Left
        };

        _overlayRoot.VerticalAlignment = OverlayPlacement switch
        {
            CanvasOverlayPlacement.BottomLeft or CanvasOverlayPlacement.BottomRight
                or CanvasOverlayPlacement.BottomCenter => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Top
        };
    }

    // THE CANVAS'S OWN PANELS, which the template brought - plus any the canvas puts up while it is running.
    // THE APPLICATION'S PANES, in the layer after the template's own, in the collection's order - their drawing order and
    // their order in a shared corner.
    private void OnAppPanesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        ShowAppPanes();
        SyncChrome();
    }

    // Only what changed comes out or goes in: a pane taken out of the layer and put back loses the keyboard and the
    // pointer, and one the person is typing in must not because another was added beside it.
    private void ShowAppPanes()
    {
        if (_chromeLayer == null) return;

        var layer = _chromeLayer.Children;

        for (var i = _appPanesShown.Count - 1; i >= 0; i--)
        {
            if (AppPanes.Contains(_appPanesShown[i])) continue;

            layer.Remove(_appPanesShown[i]);
            _appPanesShown.RemoveAt(i);
        }

        for (var k = 0; k < AppPanes.Count; k++)
        {
            var pane = AppPanes[k];
            if (k < _appPanesShown.Count && ReferenceEquals(_appPanesShown[k], pane)) continue;

            // Moved: out from where it was, in where it now goes.
            if (_appPanesShown.Remove(pane)) layer.Remove(pane);

            var at = k < _appPanesShown.Count
                ? layer.IndexOf(_appPanesShown[k])
                : _appPanesShown.Count > 0 ? layer.IndexOf(_appPanesShown[^1]) + 1 : layer.Count;

            layer.Insert(at, pane);
            _appPanesShown.Insert(k, pane);
        }
    }

    private void HideAppPanes()
    {
        foreach (var pane in _appPanesShown) _chromeLayer?.Children.Remove(pane);

        _appPanesShown.Clear();
    }

    private void SyncChrome()
    {
        if (_chromeLayer == null) return;

        _chromeLayer.Sync();
        _chromeLayer.InvalidateMeasure();
        _chromeLayer.InvalidateArrange();
    }

    private void SyncElements() => SyncElements(ViewportSize);

    /// <summary>Every group opened out, in place. A group holds things - it is moved, resized and selected as one - but
    /// it is not a way of drawing them: each thing draws through its own placement, with its own turn.</summary>
    internal static IEnumerable<ICanvasItem> Laid(IEnumerable<ICanvasItem> items)
    {
        foreach (var item in items)
        {
            if (item is not GroupItem group)
            {
                yield return item;
                continue;
            }

            foreach (var child in Laid(group.Children)) yield return child;
        }
    }

    // Cuts layers from the one paint order, a layer per run of same-sort items, for the viewport passed in (not RenderSize,
    // which this pass is setting).
    private void SyncElements(Size<double> viewport)
    {
        if (_layers == null || _sceneTaken) return;

        // Cut for every edit so far, and for this viewport: neither the next measure nor this arrange cuts again.
        _layersStale = false;
        _cutForViewport = viewport;
        _runs.Clear();

        List<ICanvasItem> run = null;
        var hosted = false;

        foreach (var item in Laid(ItemsHere(CutFor(WorldAcross(viewport)))))
        {
            var control = item is ElementItem;

            if (run == null || control != hosted)
            {
                run = new List<ICanvasItem>();
                hosted = control;
                _runs.Add((control, run));
            }

            run.Add(item);
        }

        // The frame's place is a place in THESE runs, so it is settled here rather than looked for as the layers paint.
        MarkChrome();

        Restack(viewport);
    }

    private Rect CutFor(Rect view)
    {
        var fresh = view.Inflate(Math.Max(view.Width, view.Height) * CutMargin);

        // Measured against the cut it would make now, not against the view: a strip of a view is tiny beside its own
        // margin, and measured against the view it was cut afresh on every step.
        if (_cut.Width > 0 && Contains(_cut, view) &&
            _cut.Width * _cut.Height <= fresh.Width * fresh.Height * CutMostOfFresh)
        {
            return _cut;
        }

        _cut = fresh;
        return _cut;
    }

    private static bool Contains(Rect outer, Rect inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y &&
        inner.X + inner.Width <= outer.X + outer.Width && inner.Y + inner.Height <= outer.Y + outer.Height;

    private Size<double> _cutForViewport;

    private const double CutMargin = 0.5;
    private const double CutMostOfFresh = 4;

    private Rect _cut;

    // MATCHED BY SORT, and only then rebuilt: a layer that is already the right kind keeps the controls it is holding.
    // Emptying the stack and filling it again would take every control off the plane and put it back - re-templated,
    // re-recorded, and with whatever it was in the middle of gone.
    private void Restack(Size<double> viewport)
    {
        var changed = false;

        for (var i = 0; i < _runs.Count; i++)
        {
            var (hosted, items) = _runs[i];
            var standing = i < _layers.Children.Count ? _layers.Children[i] : null;

            if (hosted && standing is CanvasElementLayer host)
            {
                _hosted.Clear();
                foreach (var item in items) _hosted.Add((ElementItem)item);
                host.Sync(_hosted);
                continue;
            }

            if (!hosted && standing is CanvasDrawLayer drawn)
            {
                drawn.Sync(items);
                continue;
            }

            var made = Layer(hosted, items);

            if (standing != null)
            {
                Release(standing);
                _layers.Children.RemoveAt(i);
            }

            _layers.Children.Insert(i, made);

            // Placed NOW, at the size the canvas has this moment: the stack is filled from inside the canvas's own
            // arrange, so a layer left for the next pass would stand at no size at all, and a thing of no size draws
            // nothing.
            if (viewport is { Width: > 0, Height: > 0 })
            {
                made.Measure(viewport);
                made.Arrange(new Rect(0, 0, viewport.Width, viewport.Height));
            }

            changed = true;
        }

        while (_layers.Children.Count > _runs.Count)
        {
            var last = _layers.Children.Count - 1;

            Release(_layers.Children[last]);
            _layers.Children.RemoveAt(last);
            changed = true;
        }

        if (!changed) return;

        _layers.InvalidateMeasure();
        _layers.InvalidateArrange();

        // ...AND THE WHOLE STACK RECORDED AGAIN, not patched: a layer appearing or going means controls have changed
        // parents, and what stays of a frame stays per element - patched, such an element simply stops being
        // drawn. Only when the stack itself changed, which is rare.
        InvalidateRender(true);
    }

    // A layer taken off the stack LETS GO of the controls it still holds. Left in it, a control still had the dead layer as its
    // parent - out of the tree, yet not free - and the layer lived on through it.
    private static void Release(IMeasurableComponent layer)
    {
        if (layer is CanvasElementLayer host)
        {
            host.Owner = null;
            host.Sync([]);
        }

        if (layer is CanvasDrawLayer drawn) drawn.Owner = null;
    }

    // EVERY layer of a sort, because there is no longer one of each.
    private void Hosts(Action<CanvasElementLayer> what)
    {
        if (_layers == null) return;

        foreach (var child in _layers.Children)
        {
            if (child is CanvasElementLayer host) what(host);
        }
    }

    private void Drawn(Action<CanvasDrawLayer> what)
    {
        if (_layers == null) return;

        foreach (var child in _layers.Children)
        {
            if (child is CanvasDrawLayer drawn) what(drawn);
        }
    }

    private IMeasurableComponent Layer(bool hosted, List<ICanvasItem> items)
    {
        if (!hosted)
        {
            var drawn = new CanvasDrawLayer { Owner = this };

            drawn.Sync(items);
            return drawn;
        }

        var host = new CanvasElementLayer { Owner = this };

        _hosted.Clear();
        foreach (var item in items) _hosted.Add((ElementItem)item);
        host.Sync(_hosted);

        return host;
    }

    // The plane's edits are laid out before what is on it is measured.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        LimitInspector(Double.IsFinite(availableSize.Width) ? availableSize.Width : 0);
        LayOutEdits();
        return base.MeasureOverride(availableSize);
    }

    // The world's origin starts in the MIDDLE of the viewport: a plane whose origin sits off in a corner reads as one
    // that has been scrolled away from, which on something with no edges is the one impression to avoid.
    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        SearchOnceLaidOut();
        var viewport = _viewportPart?.RenderSize ?? finalSize;
        var resized = _viewport != viewport;
        _viewport = viewport;

        // The ground covers the viewport: moved or resized - a panel beside it folded away - it is drawn again there.
        // The camera's move does not draw a plain ground again, so nothing else would.
        var ground = new Rect(ViewportOrigin, viewport);
        if (ground != _groundAt)
        {
            _groundAt = ground;
            InvalidateRender(false);
        }

        if (!_cameraPlaced && viewport is { Width: > 0, Height: > 0 })
        {
            _cameraPlaced = true;
            SetCurrentValue(OffsetProperty, new Vector2<double>(viewport.Width / 2, viewport.Height / 2));
        }

        // A view asked for before there was a viewport - and only once the panels have stopped moving: the middle is
        // measured against the room the docked ones leave, and one folded away by the same saved setup is still at its
        // old size on this pass.
        if (_lookWanted is { } wanted && viewport is { Width: > 0, Height: > 0 })
        {
            var inset = _chromeLayer?.Inset() ?? new Thickness(0);

            if (Same(inset, _lastInset))
            {
                _lookWanted = null;
                CenterOn(wanted, viewport);
            }
            else
            {
                _lastInset = inset;
                InvalidateArrange();
            }
        }

        // A plane with edges stays on screen against the viewport as it now is - and against the panels docked over it.
        if (HasPlaneBounds && (resized || !Same(_chromeLayer?.Inset() ?? new Thickness(0), _clampedInset)))
        {
            _clampedInset = _chromeLayer?.Inset() ?? new Thickness(0);
            Reclamp();
        }

        SyncScrollBars();

        // The controls on the plane are asked for again HERE: "which of them can be seen" is answered from the
        // viewport, and until this pass there is none to answer from - unless they were for this very viewport since the
        // last edit and camera move, which cut them themselves.
        if (_layersStale || viewport != _cutForViewport) SyncElements(viewport);

        return size;
    }
}
