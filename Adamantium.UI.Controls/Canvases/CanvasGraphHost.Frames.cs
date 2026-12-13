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

        item.Kind = made.Kind;
        item.Model = made;
        SceneItems.Keep(_scene, made, item);

        frames.Add(made);
    }

    // Told by the application: the item follows. Only what differs is written, so the echo back stops here.
    private void OnFrameModelChanged(object sender, PropertyChangedEventArgs e)
    {
        if (sender is not ICanvasFrame model || !_framed.TryGetValue(model, out var item)) return;

        switch (e.PropertyName)
        {
            case nameof(ICanvasFrame.Left):
            case nameof(ICanvasFrame.Top):
            case nameof(ICanvasFrame.Width):
            case nameof(ICanvasFrame.Height):
                if (Box(model) != item.World)
                {
                    item.World = Box(model);
                    using (new OwnChange(this)) (_scene as CanvasScene)?.Touch();
                }

                break;

            case nameof(ICanvasFrame.Title):
                if (item.Title != (model.Title ?? string.Empty)) item.Title = model.Title ?? string.Empty;
                break;

            case nameof(ICanvasFrame.Comment):
                if (item.Comment != (model.Comment ?? string.Empty)) item.Comment = model.Comment ?? string.Empty;
                break;

            case nameof(ICanvasFrame.Kind):
                item.Kind = model.Kind ?? string.Empty;
                Paint(model, item);
                break;

            case nameof(ICanvasFrame.Accent):
                Paint(model, item);
                break;
        }
    }

    // Done on the plane - dragged, stretched, renamed, recolored in the inspector: the application's frame follows.
    private void OnFrameItemChanged(object sender, PropertyChangedEventArgs e)
    {
        if (sender is not CanvasFrameItem item || !_frameOf.TryGetValue(item, out var model)) return;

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

    // The outline it wears: its own color, else its sort's; with neither, what it was drawn in stays.
    private void Paint(ICanvasFrame model, CanvasFrameItem item)
    {
        if (Shade(model) is not { } color)
        {
            // A COPY of the theme's, as a frame drawn round the selection gets: changed in the inspector, the
            // theme's own brush would repaint every accent in the application.
            item.Stroke ??= _canvas.SelectionBrush?.Copy();
            return;
        }

        if ((item.Stroke as SolidColorBrush)?.Color == color) return;

        item.Stroke = new SolidColorBrush(color);
    }

    private Color? Shade(ICanvasFrame model) => model.Accent ?? FrameKindOf(model.Kind)?.Color;

    private static Rect Box(ICanvasFrame model) => new(model.Left, model.Top, model.Width, model.Height);
}
