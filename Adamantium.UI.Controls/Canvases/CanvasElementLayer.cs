using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>Places the controls on an <see cref="InfiniteCanvas"/> at their <see cref="ElementItem"/> rectangles in screen
/// pixels. Panning and zooming only re-arrange; they never re-measure.</summary>
public class CanvasElementLayer : Panel
{
    private readonly List<ElementItem> _items = new();

    /// <summary>The canvas whose camera places this layer's children.</summary>
    public InfiniteCanvas Owner { get; set; }

    /// <summary>NOT ITSELF A TARGET - the same reason <see cref="CanvasChromeLayer"/> is not. A panel catches the mouse
    /// across its whole box here, and this one is the size of the canvas: left as it was, the plane underneath could
    /// not be pressed at all. The controls it holds are still hit-tested; the empty space between them is not.</summary>
    public override bool HitTestCore(Vector2<double> localPoint) => false;

    public CanvasElementLayer()
    {
        // Its OWN event, so there is nothing to let go of: PointerPressed bubbles, which is what lets one handler here stand
        // for every node the layer will ever hold.
        PointerPressed += OnPressed;
    }

    /// <summary>Puts the layer's children in step with the items it should be showing. Cheap to call - it returns having
    /// done nothing when the set is unchanged, which is what every camera move finds.</summary>
    public void Sync(List<ElementItem> items)
    {
        if (Same(items)) return;

        // ONLY WHAT HAS A CONTROL, so each child stands at its own item's index: an item no canvas has dressed yet would
        // shift every control after it onto its neighbor's box.
        _items.Clear();
        foreach (var item in items)
        {
            if (item.Element is IMeasurableComponent)
            {
                _items.Add(item);
            }
        }

        // WHAT CHANGED AND NOTHING ELSE. Emptying the layer and filling it again takes every control that is staying
        // off the plane and puts it back: it is detached, re-attached, and re-recorded from scratch - and what is drawn
        // does not survive the round trip. One node added, or the window resized so another comes into view, blanked
        // every node on the plane until something walked the whole scene again (a zoom, another node).
        var wanted = new List<IMeasurableComponent>(_items.Count);
        foreach (var item in _items)
        {
            wanted.Add((IMeasurableComponent)item.Element);
        }

        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Children[i])) Children.RemoveAt(i);
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var at = Children.IndexOf(wanted[i]);

            if (at == i) continue;

            // Only what actually moved: a control that is where it belongs is left alone, and one that is not has
            // genuinely changed places in the drawn order.
            if (at >= 0) Children.RemoveAt(at);

            Children.Insert(i, wanted[i]);
        }

        ApplyDesignMode();
        InvalidateMeasure();
    }

    /// <summary>The item this layer shows <paramref name="element"/> for, when it is one of the layer's children.</summary>
    internal ElementItem ItemOf(IUIComponent element) => _items.Find(item => ReferenceEquals(item.Element, element));

    /// <summary>Puts hosted controls out of the pointer's reach while editing, so the tool gets the press; nodes stay live and
    /// are dragged by their title strip (<see cref="OnPressed"/>).</summary>
    internal void ApplyDesignMode()
    {
        var editing = Owner is { IsDesignMode: true };
        // A plane only looked at: nothing on it takes a press - a node's fold, its sockets, its editors - and a press
        // goes to the plane, which picks.
        var lookedAt = Owner is { IsReadOnly: true };

        foreach (var child in Children)
        {
            if (child is IUIComponent visual) visual.IsHitTestVisible = !lookedAt && (child is CanvasNode || !editing);
        }

    }

    // Decides whether a press on a node drags it or operates its content, before it bubbles to the canvas; the node says
    // which part is a handle. The right button is left alone.
    private void OnPressed(object sender, PointerPressedEventArgs e)
    {
        if (e.Handled || Owner == null || e.ChangedButton != MouseButtons.Left) return;
        if (Node(e.OriginalSource) is not { } node) return;

        // The strip, the node's own chrome and its body's labels MEAN the plane: handed to the canvas, and from there on
        // it is an ordinary press - the tool picks, the gesture begins, one undo step opens.
        if (node.IsHandle(e.OriginalSource)) Owner.PressFromElement(e);

        // Either way the canvas must not hear it a second time. What was under the pointer has answered.
        e.Handled = true;
    }

    private static CanvasNode Node(object source)
    {
        for (var at = source as IUIComponent; at != null; at = at.VisualParent)
        {
            if (at is CanvasNode node) return node;
        }

        return null;
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        Core.Diagnostics.LayoutTrace.Count(typeof(CanvasElementLayer), "measure-pass");

        // Measured at its WORLD size, which does not change when the camera does - so a control is laid out once and the
        // zoom never re-measures what is inside it. That is not only cheaper, it is the only way the size is honest:
        // measured at the SCREEN size instead, a control zoomed out was handed a box smaller than its own text and its
        // floors and its content won, so it stopped shrinking and appeared to GROW as everything around it got smaller.
        for (var i = 0; i < Children.Count && i < _items.Count; i++)
        {
            var item = _items[i];
            var world = item.World;

            if (!item.SizeFollowsContent)
            {
                Children[i].Measure(new Size<double>(world.Width, world.Height));
                continue;
            }

            // WITH NOTHING IMPOSED, because a measure is clamped to what it was offered: asking a control inside its own
            // box can only ever answer "it fits", which is what a node with four sockets in a two-socket box said while
            // drawing them over each other, and what a node narrower than its own labels said while spilling out of its
            // frame.
            Children[i].Measure(new Size<double>(Double.PositiveInfinity, Double.PositiveInfinity));
            var natural = Children[i].DesiredSize;

            // WHAT IT NEEDS, told to the item: the measure is the only place this is known, and a grip pulling the
            // frame has to stop there rather than squeezing the control down to nothing.
            item.Smallest = natural;

            var width = Math.Max(world.Width, natural.Width);
            var height = natural.Height;

            // Dragged WIDER than it needs - which is allowed, and often wanted. The height then has to be asked again
            // at that width, because a control given more room can use it and come out shorter.
            if (width - natural.Width > 0.5)
            {
                Children[i].Measure(new Size<double>(width, Double.PositiveInfinity), force: true);
                height = Children[i].DesiredSize.Height;
            }

            if (height <= 0) continue;

            if (Math.Abs(width - world.Width) > 0.5 || Math.Abs(height - world.Height) > 0.5)
            {
                item.World = new Rect(world.X, world.Y, width, height);
            }
        }

        // Nothing of its own: the layer is a place, not a thing with a size. Asking for room would push the canvas's
        // own measure around, and the canvas is the one that decides how big the plane's window is.
        return new Size<double>();
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        if (Owner == null) return finalSize;

        for (var i = 0; i < Children.Count && i < _items.Count; i++)
        {
            var world = _items[i].World;

            // Laid out at its OWN size and nowhere in particular: where it stands on screen, and how big, is the
            // camera's, and the camera is a transform on a finished control - never a new layout for it.
            Children[i].Arrange(new Rect(0, 0, world.Width, world.Height));

            if (Children[i] is not IUIComponent visual) continue;

            // Grow the item to a control's own floor (MinWidth, content), read after arrange; a size set by the application
            // is left alone.
            if (!_items[i].SizeFollowsContent && Free(visual)
                && (visual.RenderSize.Width > world.Width + 0.5 || visual.RenderSize.Height > world.Height + 0.5))
            {
                _items[i].Smallest = visual.RenderSize;
                _items[i].World = new Rect(world.X, world.Y,
                    Math.Max(world.Width, visual.RenderSize.Width), Math.Max(world.Height, visual.RenderSize.Height));
            }

            Place(i);
        }

        // The hosted controls have just been put somewhere, and what the canvas DRAWS depends on where they are - a
        // wire ends at a socket inside one of them. Nothing else would ask for that: a node folded by its own switch
        // never touches the canvas, so its wires kept the shape they had until something unrelated redrew the plane.
        Owner.Repaint();

        return finalSize;
    }

    /// <summary>Follows the camera: every control's render transform is put where the camera shows it now. Nothing is
    /// laid out again and nothing on the plane is drawn again - a control is moved by its transform alone.</summary>
    public void Place()
    {
        if (Owner == null) return;

        for (var i = 0; i < Children.Count && i < _items.Count; i++) Place(i);
    }

    private void Place(int i)
    {
        if (Children[i] is not IUIComponent visual) return;

        var world = _items[i].World;
        var at = Owner.WorldToScreen(new Vector2<double>(world.X, world.Y));
        var scale = Owner.Scale;

        if (visual.RenderTransform is not { } transform)
        {
            transform = new Transform();
            visual.RenderTransform = transform;
        }

        // ...AND THE ITEM'S OWN TURN, in the SAME transform. One control has one render transform: a second one written
        // anywhere else simply replaces this, and the control then stands unscaled inside a frame drawn at the camera's
        // scale. The turn is about the MIDDLE of the control's own box - stated as a center rather than as an origin,
        // because the origin here is the top-left the zoom scales about.
        var turn = _items[i] is ICanvasTransformed turned ? turned.Transform : CanvasTransform.None;
        var middle = new Vector2<double>(world.Width / 2, world.Height / 2);

        // The transform leans about that center BEFORE it scales and turns about it AFTER, so the turn would stand off
        // the middle by however far the scale moved it. Made up here, in the one move: the middle scaled, less the
        // same turned - which is zero at a zoom of one, or with nothing turned.
        var moved = middle * (scale - 1);
        var angle = turn.Angle * Math.PI / 180;
        var turnedMoved = new Vector2<double>(moved.X * Math.Cos(angle) - moved.Y * Math.Sin(angle),
            moved.X * Math.Sin(angle) + moved.Y * Math.Cos(angle));

        visual.RenderTransformOrigin = Vector2<double>.Zero;
        transform.ScaleX = scale;
        transform.ScaleY = scale;
        transform.TranslateX = at.X + moved.X - turnedMoved.X;
        transform.TranslateY = at.Y + moved.Y - turnedMoved.Y;
        transform.RotationAngle = turn.Angle;
        transform.SkewX = turn.SkewX;
        transform.SkewY = turn.SkewY;
        transform.RotationCenterX = middle.X;
        transform.RotationCenterY = middle.Y;
    }

    // Whether the control's size is its OWN business - nothing was written into Width/Height from outside.
    private static bool Free(IUIComponent visual) =>
        visual is not IMeasurableComponent sized || (Double.IsNaN(sized.Width) && Double.IsNaN(sized.Height));


    // The same items wearing the same controls: an item handed a new control is a change too.
    private bool Same(List<ElementItem> items)
    {
        var at = 0;

        foreach (var item in items)
        {
            if (item.Element is not IMeasurableComponent) continue;

            if (at >= _items.Count || !ReferenceEquals(item, _items[at]) || at >= Children.Count ||
                !ReferenceEquals(item.Element, Children[at]))
            {
                return false;
            }

            at++;
        }

        return at == _items.Count;
    }
}
