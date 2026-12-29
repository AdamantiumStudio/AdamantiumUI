using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The screen-space layer that places an <see cref="InfiniteCanvas"/>'s <see cref="CanvasPane"/>s by their
/// <see cref="CanvasPane.Placement"/>; <see cref="Inset"/> says what docked panes take away. A pane in a top corner is
/// measured with the height left above the panes in the bottom corner under it, so it never runs into them - what does
/// not fit is the pane's to scroll. Never less than its <c>MinHeight</c>, which keeps its grip within reach on a canvas
/// too short for both. A press between the panes reaches the plane.</summary>
public class CanvasChromeLayer : Panel
{
    // The panes declared in the canvas's template; their template order is their drawing order.
    private readonly List<CanvasPane> _panes = new();

    static CanvasChromeLayer() =>
        IsSelfHitTestVisibleProperty.OverrideMetadata(typeof(CanvasChromeLayer), new PropertyMetadata(false));

    public static readonly AdamantiumProperty PaneInsetProperty = AdamantiumProperty.Register(nameof(PaneInset),
        typeof(Thickness), typeof(CanvasChromeLayer),
        new PropertyMetadata(new Thickness(10), PropertyMetadataOptions.AffectsArrange));

    public static readonly AdamantiumProperty PaneGapProperty = AdamantiumProperty.Register(nameof(PaneGap),
        typeof(Double), typeof(CanvasChromeLayer),
        new PropertyMetadata(8.0, PropertyMetadataOptions.AffectsArrange));

    /// <summary>How far a pane sits from the edge it is placed against.</summary>
    public Thickness PaneInset
    {
        get => GetValue<Thickness>(PaneInsetProperty);
        set => SetValue(PaneInsetProperty, value);
    }

    /// <summary>The space between two panes sharing one placement.</summary>
    public Double PaneGap
    {
        get => GetValue<Double>(PaneGapProperty);
        set => SetValue(PaneGapProperty, value);
    }

    private Thickness _barsTake;

    // What the canvas's shown scroll bars take along the right and bottom edges; the panes stand clear of them.
    internal Thickness BarsTake
    {
        get => _barsTake;
        set
        {
            if (_barsTake.Right == value.Right && _barsTake.Bottom == value.Bottom) return;

            _barsTake = value;
            InvalidateMeasure();
        }
    }

    private InfiniteCanvas _owner;

    /// <summary>The canvas whose viewport and selection this layer places against. Setting it tells the panes, which
    /// may well have arrived before it did.</summary>
    public InfiniteCanvas Owner
    {
        get => _owner;
        set
        {
            if (ReferenceEquals(_owner, value)) return;

            _owner = value;
            Gather();
        }
    }

    /// <summary>Puts the layer in step with the panes it should be showing: the canvas's own, and the one it may be
    /// holding up right now. Cheap to call - it returns having done nothing when nothing has changed.</summary>
    public void Sync()
    {
        Gather();
        InvalidateMeasure();
    }

    // WHOSE THEY ARE, told to each pane that has not been told yet.
    private void Gather()
    {
        var changed = false;
        var order = 0;

        foreach (var child in Children)
        {
            if (child is not CanvasPane pane) continue;

            if (!ReferenceEquals(pane.Layer, this))
            {
                pane.Layer = this;
                changed = true;
            }

            if (!ReferenceEquals(pane.Canvas, Owner))
            {
                pane.Canvas = Owner;
                changed = true;
            }

            // In the order they stand in, which is their drawing order and their order in a shared corner: a pane
            // inserted before another is placed before it.
            if (order >= _panes.Count || !ReferenceEquals(_panes[order], pane))
            {
                _panes.Remove(pane);
                _panes.Insert(order, pane);
                changed = true;
            }

            order++;
        }

        // ...and let go of any that left - all that is past the ones standing - so a template swap does not leave the
        // layer placing panes that are gone.
        for (var i = _panes.Count - 1; i >= order; i--)
        {
            _panes[i].Layer = null;
            _panes[i].Canvas = null;
            _panes.RemoveAt(i);
            changed = true;
        }

        if (changed) SyncSelection();
    }

    /// <summary>The panes this layer places, in the order the template wrote them.</summary>
    public IReadOnlyList<CanvasPane> Panes => _panes;

    /// <summary>Lets go of every pane - what a canvas does when its template is taken away.</summary>
    public void Release()
    {
        foreach (var pane in _panes)
        {
            pane.Layer = null;
            pane.Canvas = null;
        }

        _panes.Clear();
    }

    /// <summary>Show or hide the panes that FOLLOW the selection. Called when the selection changes, and deliberately
    /// not from the arrange pass: visibility is a layout input, and writing one while laying out is how a pass ends up
    /// invalidating itself.</summary>
    public void SyncSelection()
    {
        // As the frame: nothing on the plane is edited while its controls are used.
        var anything = Owner is { IsDesignMode: true, SelectionBounds: not null };

        foreach (var pane in _panes)
        {
            if (pane.Placement != CanvasPanePlacement.Selection) continue;

            // A CURRENT value: a pane may have its own reason bound here - the node list follows whether it was asked
            // for - and the Local slot the plain setter writes would mask that binding for good.
            pane.SetCurrentValue(CanvasPane.IsNeededProperty, anything);
        }
    }

    /// <summary>What the DOCKED panes take out of the viewport, as a margin. The canvas asks so that "fit to view" and
    /// "home" center on the part of the plane a person can actually see.</summary>
    public Thickness Inset()
    {
        double left = 0, top = 0, right = 0, bottom = 0;

        foreach (var pane in _panes)
        {
            var taken = pane.Reserved();

            // The LARGEST claim on a side, not the sum: two panes docked to the same edge sit one above the other, so
            // together they take the width of the wider, not of both.
            if (taken.Left > left) left = taken.Left;
            if (taken.Top > top) top = taken.Top;
            if (taken.Right > right) right = taken.Right;
            if (taken.Bottom > bottom) bottom = taken.Bottom;
        }

        // ...and the room between such a pane and its edge: it stands PaneInset off the edge, and the strip it leaves
        // there is no more to be seen through than the pane - a document's last line lay under the bar.
        var inset = PaneInset;
        return new Thickness(left > 0 ? left + inset.Left : 0, top > 0 ? top + inset.Top : 0,
            right > 0 ? right + inset.Right : 0, bottom > 0 ? bottom + inset.Bottom : 0);
    }

    public CanvasChromeLayer()
    {
        // Listen for panes, which are built after the layer is found, and gather them here rather than while laying out.
        Children.CollectionChanged += (_, _) => Gather();
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var area = LessBars(new Size<double>(Double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            Double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height));
        var width = area.Width;
        var height = area.Height;

        foreach (var child in Children)
        {
            if (TopCorner(child)) continue;

            child.Measure(new Size<double>(width, height));
        }

        var band = GetTopBand();
        var leftRoom = RoomAbove(CanvasPanePlacement.BottomLeft, area) - band;
        var rightRoom = RoomAbove(CanvasPanePlacement.BottomRight, area) - band;

        foreach (var child in Children)
        {
            if (child is not CanvasPane { Placement: CanvasPanePlacement.TopLeft or CanvasPanePlacement.TopRight } pane)
                continue;

            var onLeft = pane.Placement == CanvasPanePlacement.TopLeft;
            var room = Math.Max(pane.MinHeight, onLeft ? leftRoom : rightRoom);
            pane.Measure(new Size<double>(width, Math.Max(0, room)));

            if (pane.Visibility == Visibility.Collapsed || pane.DesiredSize.Height <= 0) continue;

            var taken = pane.DesiredSize.Height + PaneGap;
            if (onLeft) leftRoom -= taken;
            else rightRoom -= taken;
        }

        // Nothing of its own: the layer is a place, not a thing with a size. Asking for room would push the canvas's
        // own measure around, and the canvas is the one that decides how big the plane's window is.
        return new Size<double>();
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        PlacePanes(LessBars(finalSize));

        // A pane docked, undocked or resized changes the room the canvas looks through - and nothing else tells it.
        _owner?.OnChromeArranged();
        return finalSize;
    }

    /// <summary>Where the panes stand: the layer less the canvas's shown scroll bars. A pane moved or sized by hand is
    /// measured against this, as the arrange places it.</summary>
    internal Size<double> PaneArea => LessBars(RenderSize);

    // The layer less the scroll bars along its right and bottom edges.
    private Size<double> LessBars(Size<double> size) =>
        new(Math.Max(0, size.Width - _barsTake.Right), Math.Max(0, size.Height - _barsTake.Bottom));

    private void PlacePanes(Size<double> area)
    {
        var inset = PaneInset;
        var gap = PaneGap;

        // Each slot runs its own stack, so two panes placed against the same edge sit one after the other instead of
        // on top of each other.
        var band = GetTopBand();
        double topLeft = inset.Top + band, topRight = inset.Top + band;
        double bottomLeft = area.Height - inset.Bottom, bottomRight = area.Height - inset.Bottom;
        double topCenter = inset.Left, bottomCenter = inset.Left;
        double left = 0, right = 0;

        var leftTotal = Total(CanvasPanePlacement.Left, gap, true);
        var rightTotal = Total(CanvasPanePlacement.Right, gap, true);
        left = Math.Max(inset.Top, (area.Height - leftTotal) / 2);
        right = Math.Max(inset.Top, (area.Height - rightTotal) / 2);

        foreach (var pane in _panes)
        {
            if (pane.Visibility == Visibility.Collapsed) continue;

            var size = pane.DesiredSize;
            var x = 0.0;
            var y = 0.0;

            switch (pane.Placement)
            {
                case CanvasPanePlacement.TopLeft:
                    x = inset.Left;
                    y = topLeft;
                    topLeft += size.Height + gap;
                    break;

                case CanvasPanePlacement.Left:
                    x = inset.Left;
                    y = left;
                    left += size.Height + gap;
                    break;

                case CanvasPanePlacement.BottomLeft:
                    x = inset.Left;
                    y = StandingY(CanvasPanePlacement.BottomLeft, bottomLeft, size, pane.Footprint, area);
                    bottomLeft = y - gap;
                    break;

                case CanvasPanePlacement.TopRight:
                    x = area.Width - inset.Right - pane.Footprint;
                    y = topRight;
                    topRight += size.Height + gap;
                    break;

                case CanvasPanePlacement.Right:
                    x = area.Width - inset.Right - pane.Footprint;
                    y = right;
                    right += size.Height + gap;
                    break;

                case CanvasPanePlacement.BottomRight:
                    x = area.Width - inset.Right - pane.Footprint;
                    y = StandingY(CanvasPanePlacement.BottomRight, bottomRight, size, pane.Footprint, area);
                    bottomRight = y - gap;
                    break;

                case CanvasPanePlacement.TopCenter:
                    x = Centered(CanvasPanePlacement.TopCenter, area.Width, gap) + topCenter - inset.Left;
                    y = inset.Top;
                    topCenter += pane.Footprint + gap;
                    break;

                case CanvasPanePlacement.BottomCenter:
                    x = Centered(CanvasPanePlacement.BottomCenter, area.Width, gap) + bottomCenter - inset.Left;
                    y = area.Height - inset.Bottom - size.Height;
                    bottomCenter += pane.Footprint + gap;
                    break;

                case CanvasPanePlacement.Selection:
                    var over = AboveSelection(size, area, inset);
                    x = over.X;
                    y = over.Y;
                    break;

                default:
                    // Asked to open at a POINT - here is where both the room and the pane's own size are known, so
                    // here is where that point becomes the fraction everything else is stored in.
                    if (pane.TakePending(out var asked))
                        pane.Anchor = CanvasPane.AnchorFor(asked, area, size);

                    var put = CanvasPane.PlaceOf(pane.Anchor, area, size);
                    x = put.X;
                    y = put.Y;
                    break;
            }

            // Never off the edge, whatever the arithmetic said: a pane that cannot be reached is a pane that is gone,
            // and there is no edge on the plane itself to find it by.
            x = Math.Clamp(x, 0, Math.Max(0, area.Width - size.Width));
            y = Math.Clamp(y, 0, Math.Max(0, area.Height - size.Height));

            pane.Arrange(new Rect(x, y, size.Width, size.Height));
        }
    }

    // Above the selection frame if it fits there, below it if it does not - which is what a context bar has to do, or
    // it covers the very thing it is about as soon as the selection is near the top of the viewport.
    private Vector2<double> AboveSelection(Size<double> size, Size<double> room, Thickness inset)
    {
        if (Owner is not { } canvas || canvas.SelectionBounds is not { } world)
        {
            return new Vector2<double>(inset.Left, inset.Top);
        }

        // Against the FRAME and not the box it is round: the frame stands off the selection by half a grip, and a bar
        // measured from the box would sit that much into the grips along the top of it.
        var frame = canvas.FrameOf(world);

        var x = frame.X + frame.Width / 2 - size.Width / 2;
        var y = frame.Y - size.Height - PaneGap;

        if (y < inset.Top) y = frame.Y + frame.Height + PaneGap;

        return new Vector2<double>(x, y);
    }

    private double Total(CanvasPanePlacement placement, double gap, bool vertical)
    {
        var total = 0.0;
        var count = 0;

        foreach (var pane in _panes)
        {
            if (pane.Placement != placement || pane.Visibility == Visibility.Collapsed) continue;

            total += vertical ? pane.DesiredSize.Height : pane.Footprint;
            count++;
        }

        return count > 1 ? total + gap * (count - 1) : total;
    }

    private double GetTopBand()
    {
        var tallest = 0.0;
        foreach (var pane in _panes)
        {
            if (pane is { Placement: CanvasPanePlacement.TopCenter, IsDocked: true, Visibility: Visibility.Visible } &&
                pane.DesiredSize.Height > tallest)
            {
                tallest = pane.DesiredSize.Height;
            }
        }

        return tallest > 0 ? tallest + PaneGap : 0;
    }

    private double Tallest(CanvasPanePlacement placement)
    {
        var tallest = 0.0;
        foreach (var pane in _panes)
        {
            if (pane.Placement == placement && pane.Visibility != Visibility.Collapsed && pane.DesiredSize.Height > tallest)
                tallest = pane.DesiredSize.Height;
        }

        return tallest;
    }

    private static bool TopCorner(IMeasurableComponent child) =>
        child is CanvasPane { Placement: CanvasPanePlacement.TopLeft or CanvasPanePlacement.TopRight };

    // The height left above a bottom corner's stack, standing as PlacePanes stands it - lifted over the view bar or not -
    // so the pane in the top corner above it is given only the room that is really there.
    private double RoomAbove(CanvasPanePlacement bottom, Size<double> area)
    {
        var top = area.Height - PaneInset.Bottom;
        var any = false;

        foreach (var pane in _panes)
        {
            if (pane.Placement != bottom || pane.Visibility == Visibility.Collapsed) continue;

            top = StandingY(bottom, top, pane.DesiredSize, pane.Footprint, area) - PaneGap;
            any = true;
        }

        return (any ? top : area.Height - PaneInset.Bottom) - PaneInset.Top;
    }

    /// <summary>How far down its side a pane with its top at <paramref name="y"/> is, from where it would stand in the
    /// top corner, 0, to where it would in <paramref name="bottomCorner"/>, 1; halfway if the two are one.</summary>
    internal double GetWayDown(double y, Size<double> size, CanvasPanePlacement bottomCorner)
    {
        var area = PaneArea;
        var highest = PaneInset.Top + GetTopBand();
        var lowest = StandingY(bottomCorner, area.Height - PaneInset.Bottom, size, size.Width, area);

        return lowest > highest ? (y - highest) / (lowest - highest) : 0.5;
    }

    // Where a pane in a bottom corner stands, its stack reaching down to `below`: down there, or on top of what runs
    // along the bottom middle - the view bar - when it is wide enough to reach in under it.
    private double StandingY(CanvasPanePlacement corner, double below, Size<double> size, double footprint,
        Size<double> area)
    {
        var y = below - size.Height;
        var gap = PaneGap;
        var inset = PaneInset;

        var centerFrom = Centered(CanvasPanePlacement.BottomCenter, area.Width, gap);
        var centerTo = centerFrom + Total(CanvasPanePlacement.BottomCenter, gap, false);
        if (centerTo <= centerFrom) return y;

        var reaches = corner == CanvasPanePlacement.BottomLeft
            ? inset.Left + size.Width + gap > centerFrom
            : area.Width - inset.Right - footprint - gap < centerTo;
        if (!reaches) return y;

        var centerTop = area.Height - inset.Bottom - Tallest(CanvasPanePlacement.BottomCenter);
        return Math.Min(y, centerTop - gap - size.Height);
    }

    private double Centered(CanvasPanePlacement placement, double room, double gap) =>
        Math.Max(0, (room - Total(placement, gap, false)) / 2);

}
