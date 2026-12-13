using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.MVVM;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>A titled comment frame drawn behind a group of nodes. It owns nothing, but a drag carries what stood on it
/// (<see cref="Catch"/>); it sits at the bottom of the order.</summary>
public partial class CanvasFrameItem : AdamantiumViewModel, ICanvasItem
{
    private readonly List<ICanvasItem> _caught = new();

    private Pen _pen;
    private Brush _penBrush;
    private double _penWidth = double.NaN;

    public CanvasFrameItem(Rect world, string title, Brush stroke, Brush fill = null)
    {
        World = world;
        Title = title ?? string.Empty;
        Stroke = stroke;
        Fill = fill;
    }

    /// <summary>The box it covers, in WORLD units.</summary>
    [Bindable, Affects(nameof(Bounds))]
    public partial Rect World { get; set; }

    /// <summary>What it says along the top. The whole point of the thing.</summary>
    [Bindable, Affects(nameof(Name))]
    public partial string Title { get; set; }

    /// <summary>The application's frame this stands for, when frames are the application's (<see cref="NodeGraph.Frames"/>);
    /// null for a frame that is only drawn.</summary>
    public ICanvasFrame Model { get; internal set; }

    /// <summary>The sort of frame in the application's catalog (<see cref="NodeGraph.FrameKinds"/>) it is made as;
    /// empty for the catalog's first.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>A frame's name is what it says along the top - one name, written either way. See
    /// <see cref="ICanvasItem.Name"/>.</summary>
    public string Name
    {
        get => Title;
        set => Title = value ?? string.Empty;
    }

    /// <summary>A longer note about it, shown apart from the name; empty for none.</summary>
    [Bindable]
    public partial string Comment { get; set; }

    [Bindable]
    public partial Brush Stroke { get; set; }

    /// <summary>What it is washed with, or null for an outline only. Meant to be nearly transparent: it is BEHIND the
    /// nodes and must not change how they read.</summary>
    public Brush Fill { get; set; }

    /// <summary>How thick the outline is, in WORLD units.</summary>
    public double Thickness { get; set; } = 2;

    /// <summary>How tall the strip with the title is, in WORLD units - and the part of the frame that is a HANDLE: the
    /// rest of it is see-through to the pointer, or a frame would swallow every press meant for what is inside it.
    /// </summary>
    public double TitleHeight { get; set; } = 26;

    /// <summary>Where it stands in paint order - stamped by the scene. See ICanvasItem.Order.</summary>
    public int Order { get; set; }

    /// <summary>Its own box. Resized by its grips like any other box.</summary>
    public Rect Bounds => World;

    /// <summary>ONLY THE TITLE STRIP answers the pointer. A frame is mostly empty by design - what is inside it is the
    /// point - and one that could be picked up by its middle would be a sheet nobody could click through.</summary>
    public bool HitTest(Vector2<double> world, double tolerance)
    {
        var strip = new Rect(World.X - tolerance, World.Y - tolerance,
            World.Width + tolerance * 2, TitleHeight + tolerance * 2);

        if (strip.Contains(world)) return true;

        // ...and its outline, so a frame can be grabbed by an edge the way anything else can.
        var inner = new Rect(World.X + tolerance, World.Y + tolerance,
            Math.Max(0, World.Width - tolerance * 2), Math.Max(0, World.Height - tolerance * 2));

        return World.Contains(world) && !inner.Contains(world);
    }

    /// <summary>Whether a world rectangle touches the title strip or the outline - a band drawn round things standing on
    /// the frame takes them, not the frame.</summary>
    public bool Touches(Rect world)
    {
        if (!CanvasTouch.Meets(World, world)) return false;

        var edge = Math.Max(Thickness, 0);
        var body = new Rect(World.X + edge, World.Y + TitleHeight,
            Math.Max(0, World.Width - edge * 2), Math.Max(0, World.Height - TitleHeight - edge));

        return !CanvasTouch.AllInside(CanvasTouch.Corners(world), body);
    }

    public ICanvasItem Copy() => new CanvasFrameItem(World, Title, Stroke?.Copy(), Fill?.Copy())
    {
        Kind = Kind,
        Thickness = Thickness,
        TitleHeight = TitleHeight,
        Comment = Comment
    };

    /// <summary>Remembers what is standing on the frame RIGHT NOW, so a drag can take it along.
    /// <para>Taken once, when the drag begins, and not asked again while it runs: a frame that worked out what it holds
    /// on every move would pick up whatever it was pushed over on the way, and a node dragged out of a frame would be
    /// dragged back in by the frame catching up with it.</para></summary>
    public void Catch(IEnumerable<ICanvasItem> among)
    {
        _caught.Clear();
        if (among == null) return;

        foreach (var item in among)
        {
            if (ReferenceEquals(item, this) || item is ConnectionItem) continue;
            var box = item.Bounds;
            if (World.Contains(new Vector2<double>(box.X, box.Y)) &&
                World.Contains(new Vector2<double>(box.X + box.Width, box.Y + box.Height)))
            {
                _caught.Add(item);
            }
        }
    }

    /// <summary>Lets go of what was caught - the drag is over.</summary>
    public void Release() => _caught.Clear();

    public void Move(Vector2<double> worldDelta)
    {
        foreach (var item in _caught) item.Move(worldDelta);

        World = new Rect(World.X + worldDelta.X, World.Y + worldDelta.Y, World.Width, World.Height);
    }

    /// <summary>Resized like any box - and what is inside is LEFT WHERE IT IS. A frame is a note about a graph, not a
    /// layout: stretching the note must not move the work.</summary>
    public void Resize(Rect world)
    {
        if (world.Width <= 0 || world.Height <= 0) return;

        World = world;
    }

    public void Render(CanvasDrawing drawing)
    {
        if (World.Width <= 0 || World.Height <= 0) return;

        var session = drawing.Session;
        var box = drawing.Local(World);

        session.DrawRectangle(Fill, box, CornerRadius.Empty, Thickness > 0 ? PenFor(Thickness) : null, drawing.Placement);

        if (string.IsNullOrEmpty(Title)) return;

        // The title is drawn by a TEXT ITEM the frame keeps. Shaping a string is a layout with a cache behind it, and
        // there is already one thing here that knows how to do it - a second would be a second thing to keep right
        // about fonts, zoom and when a shaped string may be reused.
        _label ??= new TextItem(default, Title, Stroke, TitleHeight * 0.6);
        _label.Text = Title;
        _label.Brush = Stroke;
        _label.FontSize = TitleHeight * 0.6;

        // Inset from the corner, so it never sits on the outline.
        var inset = Thickness + 2;
        _label.Origin = new Vector2<double>(World.X + inset, World.Y + inset);
        _label.Render(drawing);
    }

    private TextItem _label;

    private Pen PenFor(double width)
    {
        if (Stroke == null) return null;
        if (_pen != null && ReferenceEquals(_penBrush, Stroke) && Math.Abs(_penWidth - width) < 1e-6) return _pen;

        _penBrush = Stroke;
        _penWidth = width;
        _pen = new Pen(Stroke, width) { MinimumDeviceThickness = CanvasDrawing.Hairline };

        return _pen;
    }
}
