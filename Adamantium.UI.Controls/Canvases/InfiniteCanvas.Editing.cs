using Adamantium.Graphics.Fonts;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

// WHAT A PERSON DOES TO THE PLANE: what is selected, the steps that can be taken back, groups, frames, lining up,
// deleting, the clipboard and the grips - and the gestures that drive them.
public partial class InfiniteCanvas
{
    /// <summary>What is selected. The canvas holds it rather than the tool, because the frame that shows it is drawn
    /// here and because a tool being swapped must not take the selection with it. A PROPERTY, so an inspector can
    /// follow it: each change publishes a fresh snapshot, since a list edited in place tells a binding nothing.
    /// </summary>
    public static readonly AdamantiumProperty SelectionProperty = AdamantiumProperty.Register(nameof(Selection),
        typeof(IReadOnlyList<ICanvasItem>), typeof(InfiniteCanvas),
        new PropertyMetadata(null, PropertyMetadataOptions.BindsTwoWayByDefault, OnSelectionSet));

    /// <summary>Whether a small plate follows the pointer showing where it is on the plane, while the grid is pulling.
    /// An option and not a rule: a readout is what you want while placing something to a coordinate and clutter the
    /// rest of the time.</summary>
    public static readonly AdamantiumProperty ShowsPointerReadoutProperty = AdamantiumProperty.Register(
        nameof(ShowsPointerReadout), typeof(Boolean), typeof(InfiniteCanvas),
        new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender));

    /// <summary>How big the readout's digits are, in screen pixels.</summary>
    public static readonly AdamantiumProperty ReadoutSizeProperty = AdamantiumProperty.Register(nameof(ReadoutSize),
        typeof(Double), typeof(InfiniteCanvas), new PropertyMetadata(12.0, PropertyMetadataOptions.AffectsRender));

    public Boolean ShowsPointerReadout
    {
        get => GetValue<Boolean>(ShowsPointerReadoutProperty);
        set => SetValue(ShowsPointerReadoutProperty, value);
    }

    public Double ReadoutSize
    {
        get => GetValue<Double>(ReadoutSizeProperty);
        set => SetValue(ReadoutSizeProperty, value);
    }

    /// <summary>Whether anything is selected - the one question an inspector asks to know which of its two faces to
    /// show, and a property so it can be asked by a binding.</summary>
    public static readonly AdamantiumProperty HasSelectionProperty = AdamantiumProperty.Register(nameof(HasSelection),
        typeof(Boolean), typeof(InfiniteCanvas),
        new PropertyMetadata(false, PropertyMetadataOptions.BindsTwoWayByDefault));

    public IReadOnlyList<ICanvasItem> Selection => _selection;

    public Boolean HasSelection
    {
        get => GetValue<Boolean>(HasSelectionProperty);
        private set => SetValue(HasSelectionProperty, value);
    }

    /// <summary>Raised when what is selected changes.</summary>
    public event EventHandler SelectionChanged;

    /// <summary>The box round everything selected, in WORLD units - what the manipulation frame is drawn on and what a
    /// resize scales. Nothing when nothing is selected.</summary>
    public Rect? SelectionBounds
    {
        get
        {
            if (_selection.Count == 0) return null;

            // ROUND WHAT HAS A PLACE. A band takes the wires along with the nodes, and a wire's box is its whole bend
            // from one node to the other - a frame including those stood far outside everything a person can see they
            // picked. Nothing is lost: a wire is always between two of the things in the box.
            if (Placed() is { Count: > 0 } placed) return Box(placed);

            return Box(new List<ICanvasItem>(_selection));
        }
    }

    /// <summary><see cref="SelectionBounds"/> as one object an inspector can bind to; writing it moves or scales the
    /// whole selection.</summary>
    public CanvasSelectionFrame SelectionFrame
    {
        get
        {
            if (_selectionFrame == null)
            {
                _selectionFrame = new CanvasSelectionFrame(this);
                FollowSelectionFrame();
            }

            return _selectionFrame;
        }
    }

    private void FollowSelectionFrame()
    {
        _selectionFrame?.Follow(SelectionBounds ?? default);
    }

    internal void MoveSelectionTo(Double? x, Double? y)
    {
        if (SelectionBounds is not { } from)
        {
            return;
        }

        var by = new Vector2<double>((x ?? from.X) - from.X, (y ?? from.Y) - from.Y);
        if (by.X == 0 && by.Y == 0)
        {
            return;
        }

        BeginEdit("Move");

        foreach (var item in _selection)
        {
            item.Move(by);
        }

        EndEdit();
        Scene?.Touch();
    }

    internal void ResizeSelectionTo(Double? width, Double? height)
    {
        if (SelectionBounds is not { } from)
        {
            return;
        }

        var to = new Rect(from.X, from.Y, Math.Max(1e-9, width ?? from.Width), Math.Max(1e-9, height ?? from.Height));
        var shrinkX = 0.0;
        var shrinkY = 0.0;

        foreach (var item in _selection)
        {
            var box = item.Bounds;
            var least = item.Smallest;

            if (box.Width > 1e-9 && least.Width > 0)
            {
                shrinkX = Math.Max(shrinkX, least.Width / box.Width);
            }

            if (box.Height > 1e-9 && least.Height > 0)
            {
                shrinkY = Math.Max(shrinkY, least.Height / box.Height);
            }
        }

        to = new Rect(to.X, to.Y, Math.Max(to.Width, from.Width * shrinkX), Math.Max(to.Height, from.Height * shrinkY));

        if (from.Equals(to))
        {
            return;
        }

        var sx = from.Width > 1e-9 ? to.Width / from.Width : 1;
        var sy = from.Height > 1e-9 ? to.Height / from.Height : 1;

        BeginEdit("Resize");

        foreach (var item in _selection)
        {
            var was = item.Bounds;
            item.Resize(new Rect(
                to.X + (was.X - from.X) * sx,
                to.Y + (was.Y - from.Y) * sy,
                Math.Max(1e-9, was.Width * sx),
                Math.Max(1e-9, was.Height * sy)));
        }

        EndEdit();
        Scene?.Touch();
    }

    public bool IsSelected(ICanvasItem item) => item != null && _selection.Contains(item);

    /// <summary>Selects one thing, replacing what was selected unless <paramref name="extend"/> says to add to it.
    /// </summary>
    public void Select(ICanvasItem item, bool extend)
    {
        if (!Pickable(item)) return;

        if (!extend) _selection.Clear();
        if (!_selection.Contains(item)) _selection.Add(item);

        Selected();
    }

    public void SelectMany(IEnumerable<ICanvasItem> items, bool extend)
    {
        if (!extend) _selection.Clear();

        // Asked of a set, not the list: a search of the list for every item made picking many quadratic.
        var have = new HashSet<ICanvasItem>(_selection);
        foreach (var item in items)
        {
            if (Pickable(item) && have.Add(item)) _selection.Add(item);
        }

        Selected();
    }

    private bool Pickable(ICanvasItem item) =>
        item != null && item is not ElementItem { Element: null } && IsShown(item);

    public void Deselect(ICanvasItem item)
    {
        if (item == null || !_selection.Remove(item)) return;

        Selected();
    }

    public void ClearSelection()
    {
        if (_selection.Count == 0) return;

        _selection.Clear();
        Selected();
    }

    /// <summary>Opens an EDIT: everything that happens until it is closed is one step of undo. The canvas opens one
    /// round every gesture on its own - one drag of ten things is one step - and this is here so an application can put
    /// its own changes in a step too. Opened inside an open one, it joins it. Costs nothing with no
    /// <see cref="History"/>.</summary>
    public void BeginEdit(String reason)
    {
        if (History == null || Scene == null) return;

        if (_editDepth++ > 0) return;

        _editReason = reason;
        CanvasStep.Snapshot(Scene, out _editBefore, out _editWasAt);
    }

    /// <summary>Closes the edit and records it, if anything actually changed.</summary>
    public void EndEdit()
    {
        if (History == null || Scene == null || _editDepth == 0) return;
        if (--_editDepth > 0) return;

        CanvasStep.Snapshot(Scene, out var after, out var isAt);
        History.Push(new CanvasStep(_editReason, _editBefore, after, _editWasAt, isAt));

        _editBefore = null;
        _editWasAt = null;
    }

    /// <summary>Puts the last step back. What Ctrl+Z is wired to, and what a button calls.</summary>
    public bool Undo()
    {
        if (History?.Undo(Scene) != true) return false;

        // What was selected may have left the drawing - a frame round something the scene no longer holds is a frame
        // round nothing.
        Reselect();
        Retie();
        return true;
    }

    public bool Redo()
    {
        if (History?.Redo(Scene) != true) return false;

        Reselect();
        Retie();
        return true;
    }

    // A step puts WIRES back and takes them away, and whether a socket is drawn as taken is a fact about the wires - so
    // after a step every socket is asked again, rather than that being a second thing to remember.
    private void Retie()
    {
        if (Scene is not { } scene) return;

        // The pins a wire sits on, in one walk: asked of the scene pin by pin, a step back over a large graph was a walk
        // of it for every pin.
        var held = new HashSet<CanvasNodePin>();
        foreach (var item in scene.Items)
        {
            if (item is not ConnectionItem wire) continue;

            if (wire.FromPin != null) held.Add(wire.FromPin);
            if (wire.ToPin != null) held.Add(wire.ToPin);
        }

        foreach (var item in scene.Items)
        {
            if (item is not ElementItem { Element: CanvasNode node }) continue;

            foreach (var pin in node.InputPins) pin.IsConnected = held.Contains(pin);
            foreach (var pin in node.OutputPins) pin.IsConnected = held.Contains(pin);
        }
    }

    // Everything selected that the scene still holds: undo and redo both add and remove things, and the selection must
    // not point at what is gone.
    private void Reselect()
    {
        Forget();
        Repaint();
    }

    /// <summary>Makes ONE thing out of what is selected, and selects it. Null when there is nothing to group.
    /// <para>The children LEAVE the scene: what is drawn stays one flat list, and the group takes the place of the
    /// topmost of them in paint order, so a group does not jump to the front merely by being made.</para></summary>
    public GroupItem GroupSelection()
    {
        if (_selection.Count < 2 || Scene == null) return null;

        BeginEdit("Group");
        try
        {
            return Gather();
        }
        finally
        {
            EndEdit();
        }
    }

    private GroupItem Gather()
    {
        // In PAINT order, taken from the scene rather than from the selection: what was selected first is not what is
        // drawn first, and a group that reordered its own contents would change the drawing by being made.
        var chosen = new HashSet<ICanvasItem>(_selection);
        var ordered = new List<ICanvasItem>();
        foreach (var item in Scene.Items)
        {
            if (chosen.Contains(item)) ordered.Add(item);
        }

        if (ordered.Count < 2) return null;

        var group = new GroupItem(ordered);

        // ONE STEP: the canvas redraws on every edit, so a replace plus a removal apiece let it walk a plane holding
        // the group and its contents at once - a picture met twice became a child of the same layer twice and belonged
        // to neither.
        if (!Scene.Fold(ordered, group)) return null;

        Select(group, false);
        return group;
    }

    /// <summary>Breaks the selected groups open, putting their children back exactly where the group was, and selects
    /// what came out. False when nothing selected was a group.</summary>
    public bool UngroupSelection()
    {
        if (_selection.Count == 0 || Scene == null) return false;

        BeginEdit("Ungroup");
        try
        {
            return Scatter();
        }
        finally
        {
            EndEdit();
        }
    }

    private bool Scatter()
    {
        var freed = new List<ICanvasItem>();
        var kept = new List<ICanvasItem>();

        foreach (var item in _selection.ToArray())
        {
            if (item is GroupItem group && Scene.Replace(group, group.Children)) freed.AddRange(group.Children);
            else kept.Add(item);
        }

        if (freed.Count == 0) return false;

        kept.AddRange(freed);
        SelectMany(kept, false);
        return true;
    }

    /// <summary>Raised before anything is taken out, so the application can ask first. See
    /// <see cref="CanvasDeleteRequestedEventArgs"/> for what answering means.</summary>
    public event EventHandler<CanvasDeleteRequestedEventArgs> DeleteRequested;

    /// <summary>WHETHER A DELETION IS WORTH A QUESTION. Off by default - with undo in place, being asked about every
    /// object is noise - and the asking is the CANVAS's: an application says whether it wants the question, not how to
    /// ask it. Handling <see cref="DeleteRequested"/> takes the job over entirely.</summary>
    public static readonly AdamantiumProperty ConfirmsDeleteProperty = AdamantiumProperty.Register(
        nameof(ConfirmsDelete), typeof(Boolean), typeof(InfiniteCanvas), new PropertyMetadata(false));

    public Boolean ConfirmsDelete
    {
        get => GetValue<Boolean>(ConfirmsDeleteProperty);
        set => SetValue(ConfirmsDeleteProperty, value);
    }

    /// <summary>The title of the window that asks about deleting the selection. The theme says it, and the question
    /// itself in the look of <see cref="CanvasQuestion"/>.</summary>
    public static readonly AdamantiumProperty DeleteTitleProperty = AdamantiumProperty.Register(
        nameof(DeleteTitle), typeof(String), typeof(InfiniteCanvas), new PropertyMetadata(null));

    public String DeleteTitle
    {
        get => GetValue<String>(DeleteTitleProperty);
        set => SetValue(DeleteTitleProperty, value);
    }

    /// <summary>...and of the one that asks about emptying the whole plane.</summary>
    public static readonly AdamantiumProperty ClearTitleProperty = AdamantiumProperty.Register(
        nameof(ClearTitle), typeof(String), typeof(InfiniteCanvas), new PropertyMetadata(null));

    public String ClearTitle
    {
        get => GetValue<String>(ClearTitleProperty);
        set => SetValue(ClearTitleProperty, value);
    }

    // The question while it stands. One at a time: a second Delete while it is up is the same question.
    private OverlayWindow _asking;

    /// <summary>Asks to take everything selected out - what Delete and a delete button both go through. A handler of
    /// <see cref="DeleteRequested"/> may take the job over; otherwise the canvas asks when
    /// <see cref="ConfirmsDelete"/> says to, and deletes straight away when it does not.</summary>
    public bool RequestDeleteSelection()
    {
        if (_selection.Count == 0 || Scene == null) return false;

        var asked = new CanvasDeleteRequestedEventArgs(_selection.ToArray());
        DeleteRequested?.Invoke(this, asked);
        if (asked.Handled) return false;

        if (ConfirmsDelete)
        {
            Ask(CanvasQuestionKind.DeleteSelection, asked.Items.Count, DeleteTitleProperty, DeleteSelection);
            return false;
        }

        DeleteSelection();
        return true;
    }

    /// <summary>Asks to empty the plane - everything on it, of both modes, in one step of the history. Asks on the same
    /// switch deleting does: emptying a plane is the same action about everything, and a canvas that asked about three
    /// objects and not about three hundred would be lying about which is the dangerous one.</summary>
    public bool RequestClear()
    {
        if (Scene is not { } scene) return false;

        var many = scene.Items.Count;

        if (many == 0) return false;

        if (ConfirmsDelete)
        {
            Ask(CanvasQuestionKind.Clear, many, ClearTitleProperty, Clear);
            return false;
        }

        Clear();
        return true;
    }

    /// <summary>Empties the plane, asking nobody - one step of the history, so it can be taken back.</summary>
    public void Clear()
    {
        if (Scene is not { } scene) return;

        BeginEdit("Clear");
        try
        {
            scene.Reset([]);
            _selection.Clear();
            Selected();
            scene.Touch();
        }
        finally
        {
            EndEdit();
        }
    }

    // THE QUESTION, IN THE ENGINE'S OWN OVERLAY WINDOW - modal, over the very thing it is about, and the same dialog
    // everything else in the application asks with. The words are the theme's: the question's look, and the title the
    // window follows from this canvas, so a language switch reaches both.
    private void Ask(CanvasQuestionKind kind, int count, AdamantiumProperty title, Action done)
    {
        if (_asking != null || WindowAround() is not { } host) return;

        _answer = done;

        var question = new CanvasQuestion { Kind = kind, Count = count };
        question.Answered += Answered;

        _asking = new OverlayWindow
        {
            IsModal = true,
            AllowMove = true,
            // A question is answered by ANSWERING it: a click on the dim behind would be a third answer nobody gave.
            CloseOnOverlay = false,
            Content = question
        };
        _asking.SetBinding(OverlayWindow.TitleProperty, new Binding(title.Name) { Source = this });

        // Closed by the cross or by Escape is a NO: the destructive thing is what needs saying out loud.
        _asking.Closed += (_, _) => Answered(false);

        host.ShowOverlayWindow(_asking);
    }

    // The window this canvas stands in. Walked up the tree rather than taken from the application: a canvas in a second
    // window must not put its question on the first one.
    private IPopupHost WindowAround()
    {
        for (IUIComponent node = this; node != null; node = node.VisualParent)
        {
            if (node is IPopupHost host) return host;
        }

        return Popup.HostOf(this);
    }

    /// <summary>Whether the canvas is waiting for an answer about something. Nothing goes until it is answered.
    /// </summary>
    public bool IsAsking => _asking != null;

    // What the question is about, so one dialog serves every question the canvas asks.
    private Action _answer;

    private void Answered(bool yes)
    {
        if (_asking is not { } window) return;

        var done = _answer;

        // CLEARED FIRST, because closing the window raises Closed - which comes back here - and the answer must not be
        // given twice, nor a "yes" turned into the "no" that a close means.
        _asking = null;
        _answer = null;

        window.Close();
        DiscardedVisuals.PublishSubtree(window);

        if (yes) done?.Invoke();
    }

    /// <summary>Also takes down a question it is still waiting on: the window is its own, made for that one answer; and
    /// lets go of the built-in inspector sections no panel is showing.</summary>
    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        Answered(false);
        BuiltInInspectorSections?.Discard(shownToo: false);
        BuiltInToolSections?.Discard(shownToo: false);
    }

    /// <summary>How far a pasted or duplicated copy is put from the original, in WORLD units. Far enough to see that
    /// there are two, near enough that the copy is where you were looking.</summary>
    public static readonly AdamantiumProperty CopyOffsetProperty = AdamantiumProperty.Register(nameof(CopyOffset),
        typeof(Double), typeof(InfiniteCanvas), new PropertyMetadata(24.0));

    public Double CopyOffset
    {
        get => GetValue<Double>(CopyOffsetProperty);
        set => SetValue(CopyOffsetProperty, value);
    }

    // The canvas's OWN clipboard and not the system's: what is copied here is a piece of a drawing or of a graph, and
    // there is no agreed way to put one of those where another application could read it. Copies and not the items
    // themselves, so editing the original afterwards does not edit what will be pasted.
    private readonly List<ICanvasItem> _clipboard = new();
    private readonly List<(int From, int FromPin, int To, int ToPin)> _clipboardWires = new();

    /// <summary>Whether anything can be pasted.</summary>
    public Boolean CanPaste => _clipboard.Count > 0;

    /// <summary>Takes a copy of what is selected, with the wires that run BETWEEN the selected nodes. What cannot be
    /// copied is left behind rather than refusing the whole gesture - see <see cref="ICanvasItem.Copy"/>.</summary>
    public void Copy()
    {
        _clipboard.Clear();
        _clipboardWires.Clear();

        if (_selection.Count == 0) return;

        var taken = new List<ICanvasItem>();
        foreach (var item in _selection)
        {
            if (item.Copy() is { } made)
            {
                _clipboard.Add(made);
                taken.Add(item);
            }
        }

        GatherWires(taken);
    }

    /// <summary>Puts what was copied on the plane, a little to one side, and selects it.</summary>
    public void Paste() => Put(_clipboard, _clipboardWires);

    /// <summary>Copies what is selected and puts it down at once, leaving the clipboard alone: duplicating is its own
    /// gesture and must not spend what was copied an hour ago.</summary>
    public void Duplicate()
    {
        if (_selection.Count == 0) return;

        var copies = new List<ICanvasItem>();
        var taken = new List<ICanvasItem>();

        foreach (var item in _selection)
        {
            if (item.Copy() is not { } made) continue;

            copies.Add(made);
            taken.Add(item);
        }

        var wires = new List<(int, int, int, int)>();
        GatherWires(taken, wires);

        Put(copies, wires, copiedAlready: true);
    }

    // The wires that run BETWEEN the things being copied, said by POSITION in that list: a wire whose far end is not
    // being copied is not part of what is being copied, and one recorded by object would point at the originals.
    private void GatherWires(List<ICanvasItem> taken, List<(int, int, int, int)> into = null)
    {
        into ??= _clipboardWires;
        if (Scene == null) return;

        // Each thing's position in the list, looked up rather than searched for every wire.
        var at = new Dictionary<ICanvasItem, int>(taken.Count);
        for (var i = 0; i < taken.Count; i++) at.TryAdd(taken[i], i);

        foreach (var item in Scene.Items)
        {
            if (item is not ConnectionItem wire) continue;

            if (wire.FromItem is null || !at.TryGetValue(wire.FromItem, out var from)) continue;
            if (wire.ToItem is null || !at.TryGetValue(wire.ToItem, out var to)) continue;

            var fromPin = Index(wire.FromItem, wire.FromPin);
            var toPin = Index(wire.ToItem, wire.ToPin);
            if (fromPin < 0 || toPin < 0) continue;

            into.Add((from, fromPin, to, toPin));
        }
    }

    // Puts a set down, offset, wired the way it was, and selected. Copies made for this alone - a duplicate's - are put
    // down themselves.
    private void Put(List<ICanvasItem> copies, List<(int From, int FromPin, int To, int ToPin)> wires,
        bool copiedAlready = false)
    {
        if (copies.Count == 0 || Scene == null) return;

        BeginEdit("Paste");
        try
        {
            var step = new Vector2<double>(CopyOffset, CopyOffset);
            var made = new List<ICanvasItem>(copies.Count);

            // ONE change of the scene for the whole set, on top of what is there: an item at a time is a walk of the
            // scene each, and of everything that follows the scene.
            var items = new List<ICanvasItem>(Scene.Items.Count + copies.Count + wires.Count);
            items.AddRange(Scene.Items);

            foreach (var item in copies)
            {
                // A copy OF THE COPY: the clipboard holds one set and may be pasted many times, and pasting the same
                // objects twice would put one thing on the plane in two places.
                if ((copiedAlready ? item : item.Copy()) is not { } fresh) continue;

                fresh.Move(step);
                items.Add(fresh);
                made.Add(fresh);
            }

            foreach (var (from, fromPin, to, toPin) in wires)
            {
                if (from >= made.Count || to >= made.Count) continue;
                if (made[from] is not ElementItem source || made[to] is not ElementItem target) continue;
                if (source.Element is not CanvasNode left || target.Element is not CanvasNode right) continue;
                if (fromPin >= left.OutputPins.Count || toPin >= right.InputPins.Count) continue;

                items.Add(new ConnectionItem(source, left.OutputPins[fromPin], target, right.InputPins[toPin]));

                left.OutputPins[fromPin].IsConnected = true;
                right.InputPins[toPin].IsConnected = true;
            }

            Scene.Reset(items);
            SelectMany(made, false);
            Scene.Touch();
        }
        finally
        {
            EndEdit();
        }
    }

    private static int Index(ElementItem item, CanvasNodePin pin)
    {
        if (item?.Element is not CanvasNode node || pin == null) return -1;

        var list = pin.IsInput ? node.InputPins : node.OutputPins;
        for (var i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], pin)) return i;
        }

        return -1;
    }

    /// <summary>The least room left between two things that lining up would otherwise have put on top of each other,
    /// in WORLD units.</summary>
    public static readonly AdamantiumProperty AlignGapProperty = AdamantiumProperty.Register(nameof(AlignGap),
        typeof(Double), typeof(InfiniteCanvas), new PropertyMetadata(16.0));

    public Double AlignGap
    {
        get => GetValue<Double>(AlignGapProperty);
        set => SetValue(AlignGapProperty, value);
    }

    /// <summary>Aligns the selection to an edge or middle of its combined box, spreading items so none ends up on another;
    /// items already clear are not moved.</summary>
    public bool Align(CanvasAlignment edge)
    {
        // ONLY WHAT HAS A PLACE. A wire is wherever its two sockets are - it cannot be lined up, and the room it covers
        // is not room anything has to be moved out of.
        var placed = Placed();

        if (placed.Count < 2 || Box(placed) is not { } frame) return false;

        // Which way the line RUNS: a left or right edge makes a column, a top or bottom edge makes a row.
        var column = edge is CanvasAlignment.Left or CanvasAlignment.Right or CanvasAlignment.HorizontalCenter;

        // Ordered BEFORE anything moves: afterwards every item shares one coordinate, and an order taken then would be
        // whatever the sort happened to do with the tie.
        var order = placed;
        order.Sort((a, b) =>
        {
            var first = column
                ? a.Bounds.Y.CompareTo(b.Bounds.Y)
                : a.Bounds.X.CompareTo(b.Bounds.X);

            return first != 0
                ? first
                : column ? a.Bounds.X.CompareTo(b.Bounds.X) : a.Bounds.Y.CompareTo(b.Bounds.Y);
        });

        BeginEdit("Align");
        try
        {
            foreach (var item in order)
            {
                var box = item.Bounds;
                var to = edge switch
                {
                    CanvasAlignment.Left => new Vector2<double>(frame.X - box.X, 0),
                    CanvasAlignment.Right => new Vector2<double>(frame.X + frame.Width - (box.X + box.Width), 0),
                    CanvasAlignment.HorizontalCenter =>
                        new Vector2<double>(frame.X + frame.Width / 2 - (box.X + box.Width / 2), 0),
                    CanvasAlignment.Top => new Vector2<double>(0, frame.Y - box.Y),
                    CanvasAlignment.Bottom => new Vector2<double>(0, frame.Y + frame.Height - (box.Y + box.Height)),
                    _ => new Vector2<double>(0, frame.Y + frame.Height / 2 - (box.Y + box.Height / 2))
                };

                if (to.X != 0 || to.Y != 0) item.Move(to);
            }

            Unstack(order, column);

            Scene?.Touch();
            Selected();
        }
        finally
        {
            EndEdit();
        }

        return true;
    }

    // What in the selection has a place of its own - which is everything that arranging the plane is ABOUT. See
    // ICanvasItem.IsPlaced for what the other kind is.
    private List<ICanvasItem> Placed()
    {
        var placed = new List<ICanvasItem>(_selection.Count);

        foreach (var item in _selection)
        {
            if (item.IsPlaced) placed.Add(item);
        }

        return placed;
    }

    // The box round a set of items, in world units.
    private static Rect? Box(List<ICanvasItem> items)
    {
        if (items.Count == 0) return null;

        var box = items[0].Bounds;

        for (var i = 1; i < items.Count; i++)
        {
            var next = items[i].Bounds;
            var left = Math.Min(box.X, next.X);
            var top = Math.Min(box.Y, next.Y);

            box = new Rect(left, top,
                Math.Max(box.X + box.Width, next.X + next.Width) - left,
                Math.Max(box.Y + box.Height, next.Y + next.Height) - top);
        }

        return box;
    }

    // Opens the line out ALONG the axis it was not lined up on, in the order given, so that no two of them overlap.
    // Only what is too close moves, and only far enough.
    private void Unstack(List<ICanvasItem> order, bool column)
    {
        var gap = Math.Max(0, AlignGap);
        var free = Double.NegativeInfinity;

        foreach (var item in order)
        {
            var box = item.Bounds;
            var from = column ? box.Y : box.X;
            var size = column ? box.Height : box.Width;

            if (from < free)
            {
                item.Move(column ? new Vector2<double>(0, free - from) : new Vector2<double>(free - from, 0));
                from = free;
            }

            free = from + size + gap;
        }
    }

    /// <summary>Puts EQUAL GAPS between the selection, along one axis. The two on the outside stay where they are -
    /// they are what the person has already placed - and equal GAPS rather than equal centers, which is what the eye
    /// actually reads when the things are different sizes.</summary>
    public bool Spread(CanvasSpread way)
    {
        var order = Placed();

        if (order.Count < 3) return false;
        order.Sort((a, b) => way == CanvasSpread.Horizontal
            ? a.Bounds.X.CompareTo(b.Bounds.X)
            : a.Bounds.Y.CompareTo(b.Bounds.Y));

        // The room the middle ones have to share: from the end of the first to the start of the last, less what they
        // themselves take up.
        var first = order[0].Bounds;
        var last = order[^1].Bounds;

        var from = way == CanvasSpread.Horizontal ? first.X + first.Width : first.Y + first.Height;
        var to = way == CanvasSpread.Horizontal ? last.X : last.Y;

        double taken = 0;
        for (var i = 1; i < order.Count - 1; i++)
        {
            var box = order[i].Bounds;
            taken += way == CanvasSpread.Horizontal ? box.Width : box.Height;
        }

        var gap = (to - from - taken) / (order.Count - 1);

        BeginEdit("Spread");
        try
        {
            var at = from + gap;
            for (var i = 1; i < order.Count - 1; i++)
            {
                var box = order[i].Bounds;
                var step = way == CanvasSpread.Horizontal
                    ? new Vector2<double>(at - box.X, 0)
                    : new Vector2<double>(0, at - box.Y);

                if (step.X != 0 || step.Y != 0) order[i].Move(step);

                at += (way == CanvasSpread.Horizontal ? box.Width : box.Height) + gap;
            }

            Scene?.Touch();
            Selected();
        }
        finally
        {
            EndEdit();
        }

        return true;
    }

    public void DeleteSelection()
    {
        if (_selection.Count == 0 || Scene == null) return;

        BeginEdit("Delete");
        try
        {
            Remove();
        }
        finally
        {
            EndEdit();
        }
    }

    // ONE change of the scene for all that is deleted: an item at a time is a walk of the scene each, and of everything
    // that follows the scene.
    private void Remove()
    {
        var chosen = new List<ICanvasItem>(_selection);
        var going = new HashSet<ICanvasItem>(chosen);

        // A NODE TAKES ITS WIRES WITH IT: a socket whose node is gone is not somewhere a wire can end, and left behind no
        // gesture could ever reach it. Found in one walk, for every node deleted.
        var nodes = new HashSet<ElementItem>();
        foreach (var item in chosen) Nodes(item, nodes);

        var freed = new List<CanvasNodePin>();
        var left = new List<ICanvasItem>(Scene.Items.Count);
        var inScene = new HashSet<ICanvasItem>();
        foreach (var item in Scene.Items)
        {
            if (item is ConnectionItem wire && (nodes.Contains(wire.FromItem) || nodes.Contains(wire.ToItem)))
            {
                going.Add(wire);
            }

            if (!going.Contains(item))
            {
                left.Add(item);
                continue;
            }

            inScene.Add(item);
            if (item is ConnectionItem cut)
            {
                freed.Add(cut.FromPin);
                freed.Add(cut.ToPin);
            }
        }

        // What the scene does not hold is inside a GROUP - a group's children leave the scene when it is made. Without
        // this, deleting something reached by entering a group would quietly do nothing at all. Taken out of every group
        // in one walk; a group with nothing left is not a group, and leaving it would put an invisible thing in the
        // paint order that can still be selected by its own empty box.
        var inGroups = new HashSet<ICanvasItem>();
        foreach (var item in chosen)
        {
            if (!inScene.Contains(item)) inGroups.Add(item);
        }

        if (inGroups.Count > 0)
        {
            left.RemoveAll(top => top is GroupItem group && Prune(group, inGroups) && group.Children.Count == 0);
        }

        _selection.Clear();
        Scene.Reset(left);

        // The sockets the wires taken out sat on are taken still only where another wire sits.
        if (freed.Count > 0)
        {
            var held = new HashSet<CanvasNodePin>();
            foreach (var item in left)
            {
                if (item is not ConnectionItem wire) continue;

                held.Add(wire.FromPin);
                held.Add(wire.ToPin);
            }

            foreach (var pin in freed)
            {
                if (pin != null) pin.IsConnected = held.Contains(pin);
            }
        }

        Selected();
        Scene.Touch();
    }

    // Takes the items wanted out of a group and the groups inside it - a group inside left empty goes too; whether any
    // was taken.
    private static bool Prune(GroupItem group, HashSet<ICanvasItem> gone)
    {
        var pruned = false;
        foreach (var child in new List<ICanvasItem>(group.Children))
        {
            if (gone.Contains(child))
            {
                pruned |= group.Remove(child);
            }
            else if (child is GroupItem nested && Prune(nested, gone))
            {
                pruned = true;
                if (nested.Children.Count == 0) group.Remove(nested);
            }
        }

        return pruned;
    }

    // The nodes an item is or holds: a group deleted takes the wires of the nodes inside it too.
    private static void Nodes(ICanvasItem item, HashSet<ElementItem> into)
    {
        if (item is ElementItem { Element: CanvasNode } node)
        {
            into.Add(node);
        }
        else if (item is GroupItem group)
        {
            foreach (var child in group.Children) Nodes(child, into);
        }
    }

    /// <summary>The turn a single selected item wears, or nothing. A frame round SEVERAL things is never turned: their
    /// turns are not one turn, and a box that pretended otherwise would lie about every one of them.</summary>
    private CanvasTransform? SelectionTurn =>
        _selection.Count == 1 && _selection[0] is ICanvasTransformed { Transform.IsSomething: true } turned
            ? turned.Transform
            : null;

    // The middle of what is selected, in WORLD units - what a turn turns about.
    private Vector2<double> SelectionMiddle
    {
        get
        {
            var box = SelectionBounds ?? default;
            return new Vector2<double>(box.X + box.Width / 2, box.Y + box.Height / 2);
        }
    }

    // A pointer position in the SHAPE's OWN frame: a grip drag is arithmetic on a box that stands square, so a turned
    // shape is resized by un-turning the pointer rather than by teaching the gesture about angles.
    private Vector2<double> InShapeSpace(Vector2<double> world) =>
        SelectionTurn is { } turn ? turn.Undo(world, SelectionMiddle) : world;

    /// <summary>Which of a single selected item's POINTS a screen position is on, or -1. Only one item at a time offers
    /// them: the points of two things at once are not one shape. None on a plane only looked at.</summary>
    public int PointHandleAt(Vector2<double> screen)
    {
        if (IsReadOnly || _selection.Count != 1 || _selection[0] is not ICanvasPoints shaped) return -1;

        var reach = Math.Max(4, HandleSize) / 2 + 2;
        var points = shaped.Points;

        for (var i = 0; i < points.Count; i++)
        {
            var at = WorldToScreen(points[i]);
            if (Math.Abs(screen.X - at.X) <= reach && Math.Abs(screen.Y - at.Y) <= reach) return i;
        }

        return -1;
    }

    /// <summary>What the plane is searched for: the inspector's list of what is on the plane keeps what is called so - by
    /// its name, what a text says, a frame's title - ignoring case, a group kept when something in it is. Empty keeps
    /// everything.</summary>
    public static readonly AdamantiumProperty SearchTextProperty = AdamantiumProperty.Register(nameof(SearchText),
        typeof(String), typeof(InfiniteCanvas), new PropertyMetadata(string.Empty,
            PropertyMetadataOptions.BindsTwoWayByDefault,
            static (component, _) => ((InfiniteCanvas)component).SearchTextChanged?.Invoke(component, EventArgs.Empty)));

    public String SearchText
    {
        get => GetValue<String>(SearchTextProperty);
        set => SetValue(SearchTextProperty, value);
    }

    /// <summary>Raised when what the plane is searched for changes.</summary>
    public event EventHandler SearchTextChanged;

    /// <summary>Raised when a person asks to search the plane (Ctrl+F): whatever lists the plane opens its list with the
    /// caret in its search.</summary>
    public event EventHandler SearchAsked;

    /// <summary>Whether an item is called what <see cref="SearchText"/> asks for, or holds something that is; everything
    /// is, while nothing is asked.</summary>
    public bool Matches(ICanvasItem item)
    {
        var sought = SearchText;
        if (string.IsNullOrWhiteSpace(sought) || item == null) return true;

        return Called(item, sought.Trim());
    }

    private static bool Called(ICanvasItem item, string sought)
    {
        if (item.Title?.Contains(sought, StringComparison.CurrentCultureIgnoreCase) == true) return true;
        if (item is not GroupItem group) return false;

        foreach (var child in group.Children)
        {
            if (Called(child, sought)) return true;
        }

        return false;
    }

    /// <summary>Where an item stands in the words of what the plane holds - the sheet of a document a mark is on - or null
    /// for nothing to say, the default. The inspector says it over a single selected item, after its name.</summary>
    public virtual string PlaceOf(ICanvasItem item) => null;

    /// <summary>Whether a tool may start making something at a world point; anywhere by default. A tool that makes things
    /// asks before it begins - a viewer whose marks belong to its sheets says no between them.</summary>
    public virtual bool CanDrawAt(Vector2<double> world) => true;

    /// <summary>Whether what is selected is framed as one - one box with grips that stretch and turn it all - or each
    /// thing by its own outline, with no grips: things that must not be stretched across what lies between them. One
    /// frame by default.</summary>
    protected virtual bool SharesFrame(IReadOnlyList<ICanvasItem> selection) => true;

    /// <summary>Which grips what is selected offers - the AND of what every selected item offers, because a frame round
    /// several things can only do what all of them can; none when they are not framed as one
    /// (<see cref="SharesFrame"/>), nor on a plane only looked at (<see cref="IsReadOnly"/>).</summary>
    public CanvasHandles OfferedHandles
    {
        get
        {
            if (_selection.Count == 0 || IsReadOnly || !SharesFrame(_selection)) return CanvasHandles.None;

            // What offers NOTHING does not get a vote: a wire has no handles, and counted in it took the frame and the
            // body drag away from every node it was selected with.
            var offered = CanvasHandles.All;
            var said = false;

            foreach (var item in _selection)
            {
                if (item.Handles == CanvasHandles.None) continue;

                offered &= item.Handles;
                said = true;
            }

            return said ? offered : CanvasHandles.None;
        }
    }

    /// <summary>Which grip of the manipulation frame a SCREEN point is on, or <see cref="CanvasHandle.None"/>. Asked in
    /// screen pixels: a grip is something the hand aims at, so how close counts as on it is a distance on the glass at
    /// any zoom.</summary>
    public CanvasHandle HandleAt(Vector2<double> screen)
    {
        if (SelectionBounds is not { } bounds) return CanvasHandle.None;

        var offered = OfferedHandles;
        if (offered == CanvasHandles.None) return CanvasHandle.None;

        // Asked in the SHAPE's own frame: the grips are drawn on the turned box, so the pointer has to be brought back
        // to where the box stands square before it is compared with anything.
        if (SelectionTurn != null) screen = WorldToScreen(InShapeSpace(ScreenToWorld(screen)));

        // THE SAME frame the grips are drawn on, held off the selection by the same half grip.
        var frame = FrameOf(bounds);
        var topLeft = new Vector2<double>(frame.X, frame.Y);
        var bottomRight = new Vector2<double>(frame.X + frame.Width, frame.Y + frame.Height);
        var reach = Math.Max(4, HandleSize) / 2 + 2;

        var left = Math.Abs(screen.X - topLeft.X) <= reach;
        var right = Math.Abs(screen.X - bottomRight.X) <= reach;
        var top = Math.Abs(screen.Y - topLeft.Y) <= reach;
        var bottom = Math.Abs(screen.Y - bottomRight.Y) <= reach;

        var withinX = screen.X >= topLeft.X - reach && screen.X <= bottomRight.X + reach;
        var withinY = screen.Y >= topLeft.Y - reach && screen.Y <= bottomRight.Y + reach;

        if (!withinX || !withinY) return CanvasHandle.None;

        // Corners before edges: at a corner both are under the pointer, and the corner is the one that was aimed at.
        if (offered.HasFlag(CanvasHandles.Corners))
        {
            if (left && top) return CanvasHandle.TopLeft;
            if (right && top) return CanvasHandle.TopRight;
            if (left && bottom) return CanvasHandle.BottomLeft;
            if (right && bottom) return CanvasHandle.BottomRight;
        }

        if (!offered.HasFlag(CanvasHandles.Sides)) return CanvasHandle.None;

        var midX = Math.Abs(screen.X - (topLeft.X + bottomRight.X) / 2) <= reach;
        var midY = Math.Abs(screen.Y - (topLeft.Y + bottomRight.Y) / 2) <= reach;

        if (left && midY) return CanvasHandle.Left;
        if (right && midY) return CanvasHandle.Right;
        if (top && midX) return CanvasHandle.Top;
        if (bottom && midX) return CanvasHandle.Bottom;

        return CanvasHandle.None;
    }

    // Set from OUTSIDE - by an application restoring what was selected last time, or by a list beside the canvas. What
    // arrives is adopted; what the canvas published itself is recognized and ignored, or the two would push each other
    // round in circles.
    private static void OnSelectionSet(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not InfiniteCanvas canvas || canvas._publishing) return;

        var wanted = e.NewValue as IReadOnlyList<ICanvasItem>;
        canvas._selection.Clear();

        if (wanted != null)
        {
            var have = new HashSet<ICanvasItem>();
            foreach (var item in wanted)
            {
                if (canvas.Pickable(item) && have.Add(item)) canvas._selection.Add(item);
            }
        }

        canvas.HasSelection = canvas._selection.Count > 0;
        canvas._chromeLayer?.SyncSelection();
        canvas.SelectionChanged?.Invoke(canvas, EventArgs.Empty);
        canvas.Repaint();
    }

    private void OnWheel(object sender, PointerWheelEventArgs e)
    {
        if (WheelMode == CanvasWheelMode.None || e.Handled) return;

        // A wheel a control on the plane left alone is the camera's - a node has nothing to scroll. Only a panel, or a
        // scroller with somewhere to go, keeps it even unused: one at its end leaves the wheel unhandled, and a zoom
        // there would be a list that jumped into the camera at its last row.
        if (WheelStaysWith(e.OriginalSource)) return;

        var control = (e.Modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        if (WheelMode == CanvasWheelMode.Scroll && !control)
        {
            // Shift turns the wheel across; a tilted wheel is across already, turned right moving the view right.
            var shift = (e.Modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;
            ScrollByWheel(e.IsHorizontal ? -e.Delta : e.Delta, e.IsHorizontal || shift);
            e.Handled = true;
            return;
        }

        // ZoomStep is one standard notch (120) raised to how far the wheel turned, so a hi-res wheel firing many
        // fractional events zooms the same total as a standard one.
        ZoomAt(e.GetPosition(ViewportElement), Math.Pow(ZoomStep, e.Delta / 120.0));
        e.Handled = true;
    }

    static InfiniteCanvas()
    {
        Gestures.IsManipulationEnabledProperty.OverrideMetadata(typeof(InfiniteCanvas), new PropertyMetadata(true));
        BackgroundProperty.OverrideMetadata(typeof(InfiniteCanvas),
            new PropertyMetadata(Brushes.Transparent, OnGroundBrushSet));

        // Wherever the focus is in the canvas; a text entry inside answers first, for its own text.
        BindHistory(ApplicationCommands.Undo, static canvas => canvas.UndoCommand);
        BindHistory(ApplicationCommands.Redo, static canvas => canvas.RedoCommand);
    }

    // A busy tool takes the key and nothing happens; with nothing to take, it goes on up - an outer canvas, the app.
    private static void BindHistory(RoutedCommand command, Func<InfiniteCanvas, AdamantiumCommand> step) =>
        CommandManager.RegisterClassCommandBinding(typeof(InfiniteCanvas), new CommandBinding(command,
            (sender, _) => step((InfiniteCanvas)sender).Execute(null),
            (sender, e) =>
            {
                var canvas = (InfiniteCanvas)sender;
                var busy = canvas.Tool is { IsBusy: true };
                e.CanExecute = !busy && step(canvas).CanExecute(null);
                e.Handled = busy || e.CanExecute;
            }));

    private void OnPointerDown(object sender, PointerPressedEventArgs e)
    {
        if (e.Handled) return;

        // A press catches a moving camera where it is, as a hand on a sliding sheet does - a coast, or a wheel's zoom
        // still easing, which would otherwise be counted into a drag as if the hand had moved it. Caught stretch and
        // all, so a press that pans takes the plane from where it is shown; one that does not lets it spring back.
        TakeByHand();

        try
        {
            PointerDown(e);
        }
        finally
        {
            if (!_panning) SpringBack();
        }
    }

    private void PointerDown(PointerPressedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch && (_panning || Tool is { IsInk: true } && !FingersInk() && PenTouches()))
        {
            return;
        }

        _activePointer = e.Pointer;

        // ONE STEP per gesture: a press is where a change begins and the release is where it ends, so dragging ten
        // things across the plane is one thing to undo. Opened before the tool is asked anything.
        BeginEdit("Gesture");
        _pressed.Add(e.Pointer.Id);

        // Any press takes the focus, not only one that pans: the keys the canvas answers are useless until it has the
        // focus, and nobody drags a canvas to be allowed to press Home.
        Focus();

        // A double click is the CLICK COUNT on the press, which is how everything else in the engine reads one -
        // MouseDoubleClickEvent is never raised by anything, which is why this gesture used to never fire.
        if (e.ClickCount >= 2)
        {
            // The middle button pans, so double-clicking it is the gesture for "put it back".
            if (e.ChangedButton == MouseButtons.Middle)
            {
                ResetCamera();
                e.Handled = true;
                return;
            }

            // ...and a double click on EMPTY PLANE is the canvas's to answer - a graph offers the same list a dropped
            // wire does. Only where there is nothing: over a thing, a double click is about that thing.
            if (e.ChangedButton == MouseButtons.Left && !_pressIsPlane)
            {
                var spot = ScreenToWorld(e.GetPosition(ViewportElement));
                var reach = ScreenToWorldLength(4);
                var box = new Rect(spot.X - reach, spot.Y - reach, reach * 2, reach * 2);

                var empty = true;
                foreach (var item in ItemsHere(box))
                {
                    if (!item.HitTest(spot, reach)) continue;

                    empty = false;
                    break;
                }

                if (empty && !IsReadOnly && OnEmptyPlaneDoubleClick(spot))
                {
                    e.Handled = true;
                    return;
                }
            }
        }

        // The RIGHT button puts the tool back. Whatever was half done is given up first - a line still being placed
        // belongs to the pen, and the tool taking over has no way to end it.
        if (e.ChangedButton == MouseButtons.Right && DefaultTool is { } resting)
        {
            if (Tool is { } held)
            {
                CancelTool(held);
            }

            SetCurrentValue(ToolProperty, resting);

            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButtons.Middle || (e.ChangedButton == MouseButtons.Left && _spaceHeld))
        {
            _panning = true;
            _panPointer = e.Pointer;
            _panFrom = e.GetPosition(ViewportElement);
            _panOffsetFrom = _handOffset;
            _coast.ResetTracking();

            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // A press that started INSIDE a control on the plane is that control's - acting on it put a second control
        // wherever the first one was clicked. UNLESS THE LAYER SAID OTHERWISE: a node is dragged by its title strip,
        // and the layer hands that press here through PressFromElement.
        if (!_pressIsPlane && FromGlass(e.OriginalSource)) return;

        var at = e.GetPosition(ViewportElement);

        // A GRIP of the manipulation frame, before any tool sees the press: the frame is the canvas's, so dragging one
        // is the same answer whatever tool is in hand. Only the GRIPS - a press inside the frame still means what the
        // tool says, or a shape could never be drawn over something already selected.
        if (e.ChangedButton == MouseButtons.Left && _selection.Count > 0 && !IsReadOnly)
        {
            // POINT handles first: they sit inside the frame, so asking about the box first would start a move and a
            // curve could never be reshaped without moving it.
            var point = PointHandleAt(at);
            if (point >= 0)
            {
                BeginEdit("Reshape");
                _draggingPoint = point;
                e.Pointer.Capture(this);

                e.Handled = true;
                return;
            }

            var handle = HandleAt(at);
            if (handle is not (CanvasHandle.None or CanvasHandle.Body))
            {
                _frame.Begin(this, handle, InShapeSpace(ScreenToWorld(at)));
                e.Pointer.Capture(this);

                e.Handled = true;
                return;
            }
        }

        // Everything else is the TOOL's. The canvas keeps the wheel, the middle button, space and Home - how you look
        // at a drawing - and knows nothing about what the plain left button means.
        var args = Describe(at, e.ChangedButton, e.ClickCount, e);

        if (args.IsEraser && PenErases && !IsReadOnly)
        {
            _erasing = e.Pointer.Id;
            _penEraser.OnPressed(this, args);
            TakeToolAnswer(args, e);
            return;
        }

        if (args.PointerType == PointerType.Touch && Tool is { IsInk: true } && !FingersInk())
        {
            _panning = true;
            _panPointer = e.Pointer;
            _panFrom = at;
            _panOffsetFrom = _handOffset;
            _coast.ResetTracking();

            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        Tool?.OnPressed(this, args);
        TakeToolAnswer(args, e);
    }

    // A pointer event the tool handled may have changed what it is making, and that is drawn on the glass: every tool
    // is drawn again without having to ask.
    private void TakeToolAnswer(CanvasPointerEventArgs args, RoutedEventArgs e)
    {
        if (args.Handled)
        {
            e.Handled = true;
            RepaintGlass();
        }
    }

    /// <summary>Gives up what the tool had half made, and takes it off the glass.</summary>
    private void CancelTool(ICanvasTool tool)
    {
        tool.Cancel(this);
        RepaintGlass();
    }

    private bool FingersInk() => FingerInk switch
    {
        CanvasFingerInk.Never => false,
        CanvasFingerInk.WhenNoPen => !(UIContext?.Pointers.Pointers ?? []).Any(pointer => pointer.Type == PointerType.Pen),
        _ => true
    };

    private bool PenTouches() => (UIContext?.Pointers.Pointers ?? []).Any(pointer =>
        pointer.Type == PointerType.Pen && (pointer.Properties.IsLeftButtonPressed || pointer.Properties.IsRightButtonPressed));

    /// <summary>Holds the pointer that is working the canvas, so a tool's drag keeps its moves and its release when the
    /// pointer leaves the canvas.</summary>
    public void CapturePointer() => _activePointer?.Capture(this);

    /// <summary>Lets go of the pointer working the canvas, if the canvas holds it.</summary>
    public void ReleasePointer()
    {
        if (_activePointer != null && ReferenceEquals(_activePointer.Captured, this))
        {
            _activePointer.Capture(null);
        }
    }

    // Whether a pointer other than the one working the canvas is still pressing: then its moves and release are not
    // this gesture's - a mouse passed over a pen's stroke must not take the stroke's release.
    private bool HeldByAnother(Pointer pointer) =>
        _activePointer is { } held && !ReferenceEquals(held, pointer) && held.Properties.Buttons != MouseButtons.None &&
        !TakesManyPointers;

    private bool TakesManyPointers => Tool is { IsInk: true } && _draggingPoint < 0 && !_frame.IsActive;

    private void OnPointerMove(object sender, PointerEventArgs e)
    {
        if (HeldByAnother(e.Pointer)) return;

        _activePointer = e.Pointer;
        if (_panning && ReferenceEquals(e.Pointer, _panPointer))
        {
            // From where the drag STARTED, not from the last move: accumulating deltas drifts. On a plane with edges
            // the hand pulls it past them.
            var wanted = _panOffsetFrom + (e.GetPosition(ViewportElement) - _panFrom);
            if (HasPlaneBounds) MoveByHand(wanted - _handOffset);
            else Travel(_travel + (wanted - Offset));
            _coast.Track(e.Timestamp);
            e.Handled = true;
            return;
        }

        var pointer = e.GetPosition(ViewportElement);
        _pointer = pointer;

        // OVER A PANEL the pointer is the panel's: a crosshair over an inspector says a press there would draw, and it
        // would not. The mark and the readout go with it. A drag keeps the capture, so its moves are unaffected.
        if (FromGlass(e.OriginalSource))
        {
            var had = _snap != null || _pointerInside;

            _snap = null;
            _pointerInside = false;
            Cursor = Cursors.Arrow;

            if (had) RepaintGlass();
            return;
        }

        _pointerInside = true;

        // Where the pointer would be PULLED to, worked out whatever the tool is doing - the mark has to appear before
        // the press, or nobody can aim at it.
        var kindWas = _snapKind;
        var pulled = SnapOnce(ScreenToWorld(pointer), e.Modifiers, out var target, out _) ? target : (Vector2<double>?)null;
        if (pulled != _snap || _snapKind != kindWas)
        {
            _snap = pulled;
            RepaintGlass();
        }

        // A POINT taken before any tool saw the press is dragged before any tool sees the move, and pulled to the grid
        // like everything else the hand places.
        if (_draggingPoint >= 0 && _selection.Count == 1 && _selection[0] is ICanvasPoints shaped)
        {
            shaped.MovePoint(_draggingPoint, pulled ?? ScreenToWorld(pointer));
            Scene?.Touch();

            e.Handled = true;
            return;
        }

        // A grip taken before any tool saw the press is dragged before any tool sees the move.
        if (_frame.IsActive)
        {
            _frame.MoveTo(this, InShapeSpace(ScreenToWorld(pointer)));
            e.Handled = true;
            return;
        }

        ShowPointer(pointer);

        var args = Describe(pointer, MouseButtons.None, 0, e);
        if (_erasing == e.Pointer.Id)
        {
            _penEraser.OnMoved(this, args);
        }
        else
        {
            Tool?.OnMoved(this, args);
        }

        TakeToolAnswer(args, e);
    }

    // What the pointer is ABOUT to do. A grip looks the same whichever corner it is, so the cursor is the only thing
    // that says which way it will pull; anywhere else the pointer wears the TOOL.
    private void ShowPointer(Vector2<double> screen)
    {
        var overGrip = _selection.Count > 0 ? CanvasFrameGesture.CursorFor(HandleAt(screen)) : null;

        Cursor = overGrip ?? OverSelection(screen) ?? OverContent(screen) ?? Tool?.Cursor ?? Cursors.Arrow;
    }

    private Cursor OverContent(Vector2<double> screen)
    {
        if (Tool is not SelectTool || ContentGesture is not { } content)
        {
            return null;
        }

        var world = ScreenToWorld(screen);
        return ItemAt(world) != null ? null : content.CursorAt(this, world);
    }

    /// <summary>Works out what the pointer should look like at a place on screen, and wears it. Public so that what the
    /// pointer PROMISES can be asked without a mouse: it is a promise about what the next press will do.</summary>
    public void ShowPointerAt(Vector2<double> screen) => ShowPointer(screen);

    /// <summary>Works the pointer's look out again where it rests: for a derived canvas whose content under it changed
    /// without the pointer moving.</summary>
    protected internal void RefreshPointer()
    {
        if (_pointerInside && !_panning)
        {
            ShowPointer(_pointer);
        }
    }

    // What is under the pointer WITHIN the selection: one of its points, or the thing itself. The only thing that says
    // so on a LINE, which has no box to say it by being drawn.
    private Cursor OverSelection(Vector2<double> screen)
    {
        // A SOCKET first, selected or not: a wire is pulled out of one with the select tool in hand.
        if (Tool is SelectTool select && select.Wires.Under(this, ScreenToWorld(screen)) != null) return Cursors.Crosshair;

        if (_selection.Count == 0) return null;

        if (PointHandleAt(screen) >= 0) return Cursors.Crosshair;

        // Only what MOVES with a press here: a cursor promising otherwise is the same lie a grip drawn where nothing
        // drags would be.
        if (!OfferedHandles.HasFlag(CanvasHandles.Body)) return null;

        // ...AND ONLY WITH SOMETHING THAT MOVES IT IN HAND. A press inside the frame belongs to the TOOL, so with a pen
        // in hand the body drags nothing - and wearing the move cursor there made drawing over a selected thing look
        // like dragging it.
        if (Tool is not (null or SelectTool)) return null;

        var world = ScreenToWorld(screen);
        var reach = ScreenToWorldLength(Math.Max(4, HandleSize) / 2 + 2);

        foreach (var item in _selection)
        {
            if (item.HitTest(InShapeSpace(world), reach)) return Cursors.SizeAll;
        }

        return null;
    }

    private void OnPointerLeft(object sender, PointerEventArgs e)
    {
        var had = _snap != null || _pointerInside;

        _snap = null;
        _pointerInside = false;

        if (had) RepaintGlass();
    }

    private void OnPointerUp(object sender, PointerReleasedEventArgs e)
    {
        var pressed = _pressed.Remove(e.Pointer.Id);
        if (HeldByAnother(e.Pointer))
        {
            if (pressed) EndEdit();
            return;
        }

        _activePointer = e.Pointer;

        // The step the press opened is closed HERE whatever the release turns out to mean. A gesture that changed
        // nothing records nothing.
        try
        {
            if (_draggingPoint >= 0)
            {
                _draggingPoint = -1;
                e.Pointer.Capture(null);
                e.Handled = true;
                return;
            }

            if (_panning && ReferenceEquals(e.Pointer, _panPointer))
            {
                _panning = false;
                _panPointer = null;
                e.Pointer.Capture(null);

                // When the gesture ends, not while it runs: a pan raises the camera on every mouse move. A plane let go
                // while still moving coasts on - out past an edge and back on a spring - and is remembered where it
                // comes to rest; one let go past an edge springs back.
                var dragged = PlatformSettings.ExceedsDragThreshold(e.GetPosition(ViewportElement) - _panFrom, this);
                var coasts = IsInertiaEnabled && dragged && _coast.Release(e.Timestamp);
                LetGoByHand(coasts, false);
                if (!coasts && !_edgeCoast.IsActive) RememberLayout();
                e.Handled = true;
                return;
            }

            if (_frame.IsActive)
            {
                _frame.End();
                e.Pointer.Capture(null);

                e.Handled = true;
                return;
            }

            var args = Describe(e.GetPosition(ViewportElement), e.ChangedButton, 1, e);
            if (_erasing == e.Pointer.Id)
            {
                _erasing = null;
                _penEraser.OnReleased(this, args);
            }
            else
            {
                Tool?.OnReleased(this, args);
            }

            TakeToolAnswer(args, e);
        }
        finally
        {
            if (pressed) EndEdit();
        }
    }

    private void OnPointerCanceled(object sender, PointerEventArgs e)
    {
        var id = e.Pointer.Id;
        var pressed = _pressed.Remove(id);
        if (_erasing == id)
        {
            _erasing = null;
            _activePointer = e.Pointer;
            CancelTool(_penEraser);
        }

        // A finger panning under an ink tool is taken over by a pinch: the pan ends here, whatever the tool takes,
        // or it would stand open and every later touch would be read as more of it. Left past an edge, it springs back -
        // and a gesture taking over catches it where it is.
        if (_panning && ReferenceEquals(e.Pointer, _panPointer)) EndPan();

        if (TakesManyPointers)
        {
            Tool.CancelPointer(this, id);
            RepaintGlass();
            if (pressed) EndEdit();
            return;
        }

        if (!ReferenceEquals(e.Pointer, _activePointer))
        {
            if (pressed) EndEdit();
            return;
        }

        LetGo();
        if (pressed) EndEdit();
    }

    private void OnPointerCaptureLost(object sender, PointerEventArgs e)
    {
        if (_panning && ReferenceEquals(e.Pointer, _panPointer)) EndPan();
    }

    private void EndPan()
    {
        _panning = false;
        _panPointer = null;
        SpringBack();
        if (!_edgeCoast.IsActive) RememberLayout();
    }

    // Every gesture under way ends where it is: the plane's own, the tool's and the pen's eraser.
    private void EndEveryGesture()
    {
        if (_erasing != null)
        {
            _erasing = null;
            CancelTool(_penEraser);
        }

        LetGo();
        ReleasePointer();
    }

    private void LetGo()
    {
        _draggingPoint = -1;
        _panning = false;
        _panPointer = null;
        _frame.End();
        if (Tool is { } held)
        {
            CancelTool(held);
        }
    }

    private void OnManipulation(object sender, ManipulationEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this)) return;

        if (e.State == ManipulationState.Started)
        {
            TakeByHand();
            _coast.ResetTracking();
            _zoomCoast.ResetTracking();

            // Fingers on a trackpad pressed nothing that could have begun a stroke: what the tool is in the middle of - a
            // line put down point by point - goes on, as through a pan with the middle button.
            if (TakesManyPointers || e.IsTrackpad) return;

            LetGo();
            while (_editDepth > 0 && History != null && Scene != null)
            {
                EndEdit();
            }

            return;
        }

        if (e.State == ManipulationState.Completed)
        {
            // Both throws at once: a pinch let go while spreading coasts the zoom about where it was, and drifts.
            var panCoasts = IsInertiaEnabled && _coast.Release(e.Timestamp);
            var zoomCoasts = IsInertiaEnabled && _zoomCoast.Release(e.Timestamp);
            LetGoByHand(panCoasts, zoomCoasts);
            if (!panCoasts && !zoomCoasts) RememberLayout();
            return;
        }

        if (e.State != ManipulationState.Delta) return;

        var origin = e.Origin - ViewportOrigin;
        if (e.Scale != 1)
            ScaleByHand(origin - e.Translation, e.Scale);

        if (e.Translation != Vector2<double>.Zero) MoveByHand(e.Translation);

        _coast.Track(e.Timestamp);

        // Only a PINCH throws the zoom: one finger left after the other lifted is a drag, and its middle is not the
        // pinch's.
        if (e.Contacts >= 2)
        {
            _zoomCoastAt = origin;
            _zoomCoast.Track(e.Timestamp);
        }
        else
        {
            _zoomCoast.ResetTracking();
        }

        e.Handled = true;
    }

    // Where the wheel zooms, two fingers on a trackpad move the plane: it has no middle button to drag it with, and a pinch
    // to zoom by. Where the wheel scrolls they turn it, as everywhere.
    bool ITrackpadPanTarget.TakesTrackpadPan(IInputComponent hit) =>
        WheelMode == CanvasWheelMode.Zoom && !WheelStaysWith(hit);

    private bool WheelStaysWith(object source)
    {
        if (_overlayRoot == null && _layers == null && _chromeLayer == null) return false;

        for (var at = source as IUIComponent; at != null && !ReferenceEquals(at, this); at = at.VisualParent)
        {
            if (at is CanvasPane) return true;
            if (ReferenceEquals(at, _chromeLayer)) return false;
            if (at is ScrollViewer { HasRange: true }) return true;
            if (ReferenceEquals(at, _overlayRoot) || IsInspector(at)) return true;
            if (at is CanvasElementLayer) return false;
        }

        return false;
    }

    /// <summary>Whether <paramref name="source"/> is the plane or what is drawn on it - not a pane, the panel or a bar
    /// standing over it, which would hide what is put down under it.</summary>
    internal bool IsOnPlane(object source) => !FromGlass(source, elementsAreGlass: false);

    // Whether an event came from something the canvas CARRIES rather than from the plane. Their events bubble through
    // here and the ones that matter are not marked handled by whoever answered them, so where the event came from is
    // the only thing to go on.
    private bool FromGlass(object source, bool elementsAreGlass = true)
    {
        if (_overlayRoot == null && _layers == null && _chromeLayer == null) return false;

        for (var at = source as IUIComponent; at != null && !ReferenceEquals(at, this); at = at.VisualParent)
        {
            // A PANE is glass; the layer holding them is not - it covers the entire canvas, so counting it as glass
            // threw away every press meant for the drawing. The pane is met first walking up, which is the whole fix.
            if (at is CanvasPane || IsInspector(at)) return true;
            if (ReferenceEquals(at, _chromeLayer)) return false;

            // The scroll bars move the camera themselves; a press on one is not a press on the plane.
            if (ReferenceEquals(at, _horizontalBar) || ReferenceEquals(at, _verticalBar)) return true;

            // A LAYER THAT HOSTS CONTROLS, whichever of them it is: a press on any of them came from something standing
            // on the plane rather than from the plane.
            if (ReferenceEquals(at, _overlayRoot) || (elementsAreGlass && at is CanvasElementLayer)) return true;
        }

        return false;
    }

    // The pointer as a TOOL sees it: in the world, already pulled to the grid when the grid pulls. Decided here and
    // once, so no tool has to know the setting exists and every tool obeys it the same way.
    private CanvasPointerEventArgs Describe(Vector2<double> screen, MouseButtons button, int clicks, PointerEventArgs e)
    {
        var world = ScreenToWorld(screen);
        var snapped = SnapOnce(world, e.Modifiers, out var pulled, out _);
        var pen = e.Pointer.Type == PointerType.Pen;

        return new CanvasPointerEventArgs
        {
            Screen = screen,
            World = snapped ? pulled : world,
            Pointer = world,
            IsSnapped = snapped,
            Button = button,
            ClickCount = clicks,
            Modifiers = e.Modifiers,
            PointerId = e.Pointer.Id,
            PointerType = e.Pointer.Type,
            Pressure = pen ? e.Properties.Pressure : 1,
            IsEraser = pen && e.Properties.IsEraser
        };
    }

    private void OnKeyPressed(object sender, KeyEventArgs e)
    {
        if (!Ours(e)) return;

        // The TOOL first: the canvas spends Delete, Escape and space on its own things, and all three mean something
        // else to a tool with a caret in a word.
        Tool?.OnKey(this, e);
        if (e.Handled)
        {
            RepaintGlass();
            return;
        }

        // A TOOL IN THE MIDDLE OF SOMETHING OWNS THE KEYBOARD: everything it left unanswered would otherwise go on to
        // the canvas, and typing "vet" picked three tools and threw the word away.
        if (Tool is { IsBusy: true }) return;

        if (e.Key == Key.Space)
        {
            _spaceHeld = true;
            return;
        }

        // GROUPING before the tool shortcuts: a tool letter with Ctrl held has never meant the tool anywhere. Undo and redo
        // are commands of the canvas's own (see the static constructor), heard wherever the focus is in it.
        var control = (e.Modifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        var shift = (e.Modifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;

        if (control && e.Key == Key.G)
        {
            if (!IsReadOnly)
            {
                if (shift) UngroupSelection();
                else GroupSelection();
            }

            e.Handled = true;
            return;
        }

        // Copy, paste and duplicate - before the tool shortcuts, so a tool whose key is C is not picked by a copy. A
        // plane only looked at is copied from, never put on.
        if (control && e.Key is Key.C or Key.V or Key.D)
        {
            if (e.Key == Key.C) Copy();
            else if (!IsReadOnly && e.Key == Key.V) Paste();
            else if (!IsReadOnly) Duplicate();

            e.Handled = true;
            return;
        }

        if (control && e.Key == Key.F)
        {
            if (!OpenInspectorToSearch())
            {
                if (SearchAsked == null) return;

                SearchAsked.Invoke(this, EventArgs.Empty);
            }

            e.Handled = true;
            return;
        }

        // AFTER the tool and BEFORE the canvas's own keys: a tool typing owns every letter, and picking a tool is the
        // commonest thing a person does here. Never with Ctrl held - Ctrl+Alt+Z is no Z.
        if (!control && PickByShortcut(e.Key))
        {
            e.Handled = true;
            return;
        }

        // WHERE IS MY WORK, on one key - what is selected, or the whole of it when nothing is.
        if (e.Key == Key.F && !control)
        {
            if (!FitSelection()) FitAll();

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete)
        {
            if (_selection.Count == 0 || IsReadOnly) return;

            // Through the REQUEST, so a key press meets the same question a button does.
            RequestDeleteSelection();
            e.Handled = true;
            return;
        }

        // Escape gives up whatever is half done and only then lets go of the selection: two presses rather than one, so
        // abandoning a gesture does not also lose what was selected.
        if (e.Key == Key.Escape)
        {
            if (Tool is { IsBusy: true } busy)
            {
                CancelTool(busy);
                e.Handled = true;
                return;
            }

            if (_selection.Count == 0) return;

            ClearSelection();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Home) return;

        ResetCamera();
        e.Handled = true;
    }

    // The FIRST tool claiming the key wins. Not an error to report: which keys a tool answers to is the application's
    // to arrange, and a control that threw over it would be one that cannot be experimented with.
    private bool PickByShortcut(Key key)
    {
        if (!AreToolShortcutsEnabled || key == Key.None || _tools == null) return false;

        foreach (var tool in _tools)
        {
            // A plane only looked at answers only the keys of the tools that pick, as its rail offers only them.
            if (tool == null || tool.Shortcut != key || (IsReadOnly && tool is not SelectTool)) continue;

            if (ReferenceEquals(tool, Tool)) return true;

            SetCurrentValue(ToolProperty, tool);
            return true;
        }

        return false;
    }

    private void OnKeyReleased(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) _spaceHeld = false;
    }

    // Characters go straight to the tool: the canvas has nothing to type into, and what a key means on the user's own
    // keyboard is a question only the layout can answer - which is what this event already did.
    private void OnTextTyped(object sender, TextInputEventArgs e)
    {
        if (!Ours(e)) return;

        Tool?.OnText(this, e);
        if (e.Handled)
        {
            RepaintGlass();
        }
    }

    /// <summary>Whether a keyboard event is the CANVAS'S to answer, rather than one belonging to something standing on
    /// it or on the glass over it. Keyboard events bubble, so every letter typed into a field inside a node arrives
    /// here as well - and the canvas answers letters.</summary>
    private bool Ours(RoutedEventArgs e) => ReferenceEquals(e.OriginalSource, this);

    private static Double Shift(Double from, Double to, Double viewport)
    {
        if (from < 0 && to <= viewport) return -from;
        if (to > viewport && from >= 0) return viewport - to;

        return 0;
    }
}
