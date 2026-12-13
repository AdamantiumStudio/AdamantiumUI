using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Canvases;

// THE APPLICATION'S FRAMES: each drawn as a frame item and kept in step with it both ways - its place and size, its
// title and note, its color. Joined and left through the collection, as a node is.
internal sealed partial class CanvasGraphHost
{
    private readonly Dictionary<ICanvasFrame, CanvasFrameItem> _framed = new();
    private readonly Dictionary<CanvasFrameItem, ICanvasFrame> _frameOf = new();

    private IEnumerable _frames;
    private IEnumerable _frameKinds;

    // Which side is being written: a write is not heard back from the other side as a change of its own.
    private bool _writingModel;
    private bool _writingItem;

    /// <summary>The application's collection of frames. Followed while it is set; a frame drawn on the plane joins it.
    /// </summary>
    public void SetFrames(IEnumerable frames)
    {
        if (ReferenceEquals(_frames, frames)) return;

        if (_frames is INotifyCollectionChanged was) was.CollectionChanged -= OnFramesChanged;

        ClearFrames();
        _frames = frames;

        if (_frames is INotifyCollectionChanged now) now.CollectionChanged += OnFramesChanged;

        FillFrames();
    }

    /// <summary>The sorts of frame there are. Their colors dress the frames standing already.</summary>
    public void SetFrameKinds(IEnumerable kinds)
    {
        _frameKinds = kinds;

        foreach (var (model, item) in _framed) Paint(model, item);
    }

    /// <summary>The catalog entry for a sort of frame - the first when the word is empty - or null.</summary>
    public ICanvasFrameKind FrameKindOf(string kind)
    {
        if (_frameKinds == null) return null;

        foreach (var entry in _frameKinds)
        {
            if (entry is ICanvasFrameKind frameKind && (string.IsNullOrEmpty(kind) || frameKind.Kind == kind)) return frameKind;
        }

        return null;
    }

    /// <summary>The nodes standing wholly inside a frame - what it is round, as the plane shows it now.</summary>
    public IReadOnlyList<ICanvasNode> NodesIn(ICanvasFrame frame)
    {
        var inside = new List<ICanvasNode>();
        if (frame == null) return inside;

        var box = new Rect(frame.Left, frame.Top, frame.Width, frame.Height);

        foreach (var (model, item) in _placed)
        {
            var at = item.World;

            if (box.Contains(new Vector2<double>(at.X, at.Y)) &&
                box.Contains(new Vector2<double>(at.X + at.Width, at.Y + at.Height)))
            {
                inside.Add(model);
            }
        }

        return inside;
    }

    /// <summary>The item standing for a frame, or null while there is none.</summary>
    public CanvasFrameItem ItemOf(ICanvasFrame frame) =>
        frame != null && _framed.TryGetValue(frame, out var item) ? item : null;

    private void OnFramesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            ClearFrames();
            FillFrames();
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Move) return;

        if (e.OldItems != null) DropFrames(e.OldItems);

        if (e.NewItems != null) PutFrames(e.NewItems);
    }

    private void FillFrames()
    {
        if (_frames != null) PutFrames(_frames);
    }

    // Under the nodes, in one change of the scene: a frame is a sheet behind what it is drawn round.
    private void PutFrames(IEnumerable models)
    {
        if (_scene == null) return;

        var added = new List<CanvasFrameItem>();

        foreach (var entry in models)
        {
            if (entry is not ICanvasFrame model || _framed.ContainsKey(model)) continue;

            // THE ITEM THE SCENE ALREADY HAS for it, as for a node: the scene and its history outlive the canvas.
            if (SceneItems.Of(_scene, model) is not CanvasFrameItem item)
            {
                item = new CanvasFrameItem(Box(model), model.Title, null)
                {
                    Kind = model.Kind ?? string.Empty,
                    Comment = model.Comment ?? string.Empty,
                    Model = model
                };

                SceneItems.Keep(_scene, model, item);
            }
            else
            {
                // Kept while the canvas was away, or while another collection was followed: the model may have changed.
                Show(model, item);
            }

            Follow(model, item);
            Paint(model, item);

            if (!_scene.Holds(item)) added.Add(item);
        }

        if (added.Count == 0) return;

        using (new OwnChange(this))
        {
            _scene.ResetWithout(null, added);

            for (var i = added.Count - 1; i >= 0; i--) _scene.SendToBack(added[i]);
        }
    }

    private void Follow(ICanvasFrame model, CanvasFrameItem item)
    {
        _framed[model] = item;
        _frameOf[item] = model;
        model.PropertyChanged += OnFrameModelChanged;
        item.PropertyChanged += OnFrameItemChanged;
    }

    private void Unfollow(ICanvasFrame model, CanvasFrameItem item)
    {
        _framed.Remove(model);
        _frameOf.Remove(item);
        model.PropertyChanged -= OnFrameModelChanged;
        item.PropertyChanged -= OnFrameItemChanged;
    }

    private void DropFrames(IList models)
    {
        var gone = new HashSet<ICanvasItem>();

        foreach (var entry in models)
        {
            if (entry is not ICanvasFrame model || !_framed.TryGetValue(model, out var item)) continue;

            Unfollow(model, item);
            gone.Add(item);
        }

        if (gone.Count == 0) return;

        using (new OwnChange(this)) _scene?.ResetWithout(gone);
    }

    private void ClearFrames()
    {
        var gone = new HashSet<ICanvasItem>();

        foreach (var (model, item) in new List<KeyValuePair<ICanvasFrame, CanvasFrameItem>>(_framed))
        {
            Unfollow(model, item);
            gone.Add(item);
        }

        if (gone.Count == 0 || _scene == null) return;

        using (new OwnChange(this)) _scene.ResetWithout(gone);
    }

    // Frames deleted on the plane leave the collection, ones put back join it again, and one DRAWN there - a frame round
    // the selection - joins it as a new frame of its sort.
    private void FrameMembers(HashSet<ICanvasItem> held)
    {
        if (_frames is not IList<ICanvasFrame> frames) return;

        var gone = new List<ICanvasFrame>();
        foreach (var (model, item) in _framed)
        {
            if (!held.Contains(item)) gone.Add(model);
        }

        foreach (var model in gone) frames.Remove(model);

        foreach (var entry in held)
        {
            if (entry is not CanvasFrameItem item || _frameOf.ContainsKey(item)) continue;

            if (item.Model is { } model)
            {
                if (ReferenceEquals(SceneItems.Of(_scene, model), item)) frames.Add(model);
                continue;
            }

            Adopt(item, frames);
        }
    }

    // A frame drawn on the plane becomes the application's: made by its sort, given what was drawn, and put in.
    private void Adopt(CanvasFrameItem item, IList<ICanvasFrame> frames)
    {
        if (FrameKindOf(item.Kind)?.Make() is not { } made) return;

        made.Left = item.World.X;
        made.Top = item.World.Y;
        made.Width = item.World.Width;
        made.Height = item.World.Height;
        made.Title = item.Title;
        made.Comment = item.Comment ?? string.Empty;

        if (string.IsNullOrEmpty(made.Kind)) made.Kind = FrameKindOf(item.Kind).Kind;

        // An outline of its own - read from a file, or recolored before it was adopted - stays its own.
        var color = (item.Stroke as SolidColorBrush)?.Color;
        if (color != null && color != Plain(FrameKindOf(made.Kind)?.Color) && color != Theme()) made.Accent = color;

        item.Kind = made.Kind;
        item.Model = made;
        SceneItems.Keep(_scene, made, item);

        frames.Add(made);
    }

    // Told by the application: the item follows. Only what differs is written, so the echo back stops here.
    private void OnFrameModelChanged(object sender, PropertyChangedEventArgs e)
    {
        if (_writingModel || sender is not ICanvasFrame model || !_framed.TryGetValue(model, out var item)) return;

        switch (e.PropertyName)
        {
            case nameof(ICanvasFrame.Left):
            case nameof(ICanvasFrame.Top):
            case nameof(ICanvasFrame.Width):
            case nameof(ICanvasFrame.Height):
            case nameof(ICanvasFrame.Title):
            case nameof(ICanvasFrame.Comment):
                Show(model, item);
                break;

            case nameof(ICanvasFrame.Kind):
            case nameof(ICanvasFrame.Accent):
                Show(model, item);
                Paint(model, item);
                break;
        }
    }

    // The model, onto its item: only what differs, and not heard back.
    private void Show(ICanvasFrame model, CanvasFrameItem item)
    {
        _writingItem = true;
        try
        {
            if (item.Title != (model.Title ?? string.Empty)) item.Title = model.Title ?? string.Empty;
            if (item.Comment != (model.Comment ?? string.Empty)) item.Comment = model.Comment ?? string.Empty;
            if (item.Kind != (model.Kind ?? string.Empty)) item.Kind = model.Kind ?? string.Empty;

            if (Box(model) == item.World) return;

            item.World = Box(model);
            if (_scene != null && _scene.Holds(item)) using (new OwnChange(this)) (_scene as CanvasScene)?.Touch();
        }
        finally
        {
            _writingItem = false;
        }
    }

    // Done on the plane - dragged, stretched, renamed, recolored in the inspector: the application's frame follows.
    private void OnFrameItemChanged(object sender, PropertyChangedEventArgs e)
    {
        if (_writingItem || sender is not CanvasFrameItem item || !_frameOf.TryGetValue(item, out var model)) return;

        _writingModel = true;
        try
        {
            switch (e.PropertyName)
            {
                case nameof(CanvasFrameItem.World):
                    var at = item.World;
                    if (model.Left != at.X) model.Left = at.X;
                    if (model.Top != at.Y) model.Top = at.Y;
                    if (model.Width != at.Width) model.Width = at.Width;
                    if (model.Height != at.Height) model.Height = at.Height;
                    break;

                case nameof(CanvasFrameItem.Title):
                    if (model.Title != item.Title) model.Title = item.Title;
                    break;

                case nameof(CanvasFrameItem.Comment):
                    if (model.Comment != item.Comment) model.Comment = item.Comment;
                    break;

                case nameof(CanvasFrameItem.Stroke):
                    var color = (item.Stroke as SolidColorBrush)?.Color;
                    if (color != null && color != Shade(model)) model.Accent = color;
                    break;
            }
        }
        finally
        {
            _writingModel = false;
        }
    }

    // The outline it wears: its own color, else its sort's brush - a gradient as well - else the theme's.
    private void Paint(ICanvasFrame model, CanvasFrameItem item)
    {
        if (model.Accent is { } own && (item.Stroke as SolidColorBrush)?.Color == own) return;

        // A brush of its own, as a frame drawn round the selection gets: the sort's or the theme's, changed in the
        // inspector, would repaint everything that wears it.
        var brush = model.Accent is { } color
            ? new SolidColorBrush(color)
            : FrameKindOf(model.Kind)?.Color?.Copy() ?? _canvas.SelectionBrush?.Copy();

        if (brush == null) return;

        _writingItem = true;
        try
        {
            item.Stroke = brush;
        }
        finally
        {
            _writingItem = false;
        }
    }

    // The one color it wears when that is a color: its own, else its sort's when the sort's is plain.
    private Color? Shade(ICanvasFrame model) => model.Accent ?? Plain(FrameKindOf(model.Kind)?.Color);

    private Color? Theme() => Plain(_canvas.SelectionBrush);

    private static Color? Plain(Brush brush) => (brush as SolidColorBrush)?.Color;

    private static Rect Box(ICanvasFrame model) => new(model.Left, model.Top, model.Width, model.Height);
}
