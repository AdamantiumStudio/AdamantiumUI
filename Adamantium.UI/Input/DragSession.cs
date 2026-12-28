using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Commands;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Adorners;
using Adamantium.UI.Controls.DataGrid;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Rendering;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;
using static Adamantium.UI.Core.Input.DragDrop;

namespace Adamantium.UI.Input;

/// <summary>The drag of one UI context - every window of an application shares it, so a drag goes from window to
/// window; a universe's scene has its own. One drag at a time.</summary>
public sealed partial class DragSession : IDragSession
{
    // Tunables live in DragDropOptions and PlatformSettings; the auto-scroll cadence is a frame interval, not a preference.
    private const double AutoScrollTickMs = 16;

    public DragSession()
    {
        MoveHandler = OnMove;
        UpHandler = OnUp;
        LostCaptureHandler = OnLostCapture;
        PreviewUpHandler = OnPreviewUp;
        ArmedMoveHandler = OnArmedMove;
    }

    // ------------------------------------------------------------------ session state (one drag at a time per context)
    private IInputComponent _source;      // the pressed source; armed until the threshold, then dragging
    private IInputComponent _sourceRoot;  // the source's window, which hears the moves that leave it while armed

    // What the drag over us comes from: none when another application drags - a press here may still be armed then, its
    // release lost to a scroll that took the pointer.
    private IInputComponent DraggedFrom => _externalActive && !_carriedOn ? null : _source;
    private Pointer _pointer;             // the pointer that pressed it: the mouse, a finger or a pen
    private PixelPoint _startScreen;
    private Vector2<double>? _grabPoint;

    // What carries the drag: the pointer that pressed the source, or the mouse for a drag started from code.
    // Of another application's drag, the mouse of the window it is over, whatever a finger pressed here earlier.
    private Pointer DragPointer => _externalActive && !_carriedOn
        ? Mouse.PointerOf(_externalRoot as IUIComponent)
        : _pointer ?? Mouse.PointerOf(_source ?? _externalRoot as IUIComponent);
    private bool _dragging;
    private IDataPackage _data;
    private byte[] _ghostBgra;
    private int _ghostW, _ghostH;
    private bool _ghostShown;
    private double _ghostBakeScale = 1.0;   // the DPI scale the ghost bitmap was baked at (the source monitor)
    private double _presentedScale = 1.0;    // the scale currently shown - re-upload only when the monitor DPI changes

    // Multi-item ghost: one snapshot per selected element, composited into a stack once they've all arrived.
    private (byte[] bgra, int w, int h)[] _ghostParts;
    private int _ghostPending;

    // The AllowDrop target currently under the cursor (live drag-over feedback) + the element actually hit under the
    // pointer, which the routed events carry as OriginalSource.
    private IUIComponent _currentTarget;
    private IUIComponent _hit;

    // Spring-loading: dwell over an ISpringLoadable (a tab, a tree node) and it activates/expands so you can drop into
    // content that isn't visible yet. The timer is armed on entry and fires once if the cursor is still over it.
    private IWindow _raiseCandidate;      // another of our windows the drag is dwelling over
    private DispatcherTimer _raiseTimer;
    private ISpringLoadable _springTarget;
    private DispatcherTimer _springTimer;

    // Timer-driven auto-scroll: the ScrollViewer being scrolled + how far (px, signed) to move each tick.
    private ScrollViewer _autoScrollViewer;
    private Vector2<double> _autoScrollPerTick;
    private DispatcherTimer _autoScrollTimer;

    // The insertion cue: which items host, the caret's rect + orientation, and the resulting insert index handed to the drop.
    private DropInsertionIndicator _indicator;
    private AdornerLayer _indicatorLayer;
    private ItemsControl _indicatorList;
    private Rect _indicatorRect = Rect.Empty;
    private bool _indicatorFrame;   // frame (drop-into) vs caret - part of the "nothing moved" cache key
    private int _insertIndex = -1;
    private object _insertBefore;   // the item at the insertion point - insert BEFORE it (robust to same-list shifts)
    private CollectionViewGroup _insertGroup;   // the group of a grouped list the drop lands in
    private bool _intoItsOwnOrder;  // over the list it came from, which keeps an order of its own: nothing to do

    // Hybrid tree-drop: the hovered node + where the drop lands relative to it (before/after sibling, or into as a child).
    private object _dropTarget;
    private DropPlacement _placement = DropPlacement.None;

    // Drag heartbeat: a light timer that runs for the whole gesture so Esc cancels + the cursor tracks a Ctrl press/release
    // _dragEffects is the last effect the DragOver settled on - it drives BOTH the cursor feedback and whether the drop
    // actually lands (None = the payload can't go here).
    private DragDropEffects _dragEffects = DragDropEffects.None;
    // What THIS drag may end as. A gesture allows the pair the modifier can choose between; a code-started drag says so
    // itself (DoDragDrop). Narrows the default - a target may narrow further, never widen.
    private DragDropEffects _allowedEffects = DragDropEffects.Copy | DragDropEffects.Move;
    private bool _releasing;   // the pointer carrying it is being released: the drop comes
    private int _dragCount = 1;   // how many items are being dragged - drives the multi-drag count badge on the ghost
    private (byte[] bgra, int w, int h) _badgePart;   // the rendered count-badge snapshot (empty for a single-item drag)
    private Badge _badge;   // the count badge until its snapshot is in - themed through the source, so let go after

    private IDragGhost _ghost;   // the ghost of the drag in flight, its source root's
    private IVisualRenderer Renderer => _source?.RootVisual?.Snapshots;
    private IDragGhost Ghost => _ghost ??= _source?.RootVisual?.DragGhost;

    public void Press(IInputComponent input, PointerPressedEventArgs e)
    {
        if (e.ChangedButton != MouseButtons.Left || IsDragActive) return;
        if (!LetsGoOfEarlierPress(e)) return;
        if (!PressedOnDragHandle(input, e.Pointer)) return;   // the source has a grip and this press missed it
        // A button or a field in the source keeps its press, as the cursor over it says.
        if (e.OriginalSource is IUIComponent pressed && input is IUIComponent source && PressTakenOnTheWay(pressed, source)) return;

        // The press means a drag here, not a selection in the text it landed on.
        e.IsTakenForDrag = true;
        Arm(input, e);
    }

    // One gesture at a time: a second pointer's press waits while the first still presses. A first one that is no
    // longer pressing - its release went elsewhere, a finger that scrolled the list instead - is let go of here.
    private bool LetsGoOfEarlierPress(PointerPressedEventArgs e)
    {
        if (_source == null) return true;
        if (_pointer != null && !ReferenceEquals(_pointer, e.Pointer) && _pointer.Properties.Buttons != MouseButtons.None)
        {
            return false;
        }

        Detach(_source);
        _source = null;
        return true;
    }

    // The press is followed until it is let go: moved far enough, it carries the source.
    private void Arm(IInputComponent input, PointerPressedEventArgs e)
    {
        _pointer = e.Pointer;
        _source = input;
        _startScreen = PointerOnScreen();
        // Track move/up only while a press is live - added here, removed on up. Move keeps arriving after capture.
        Attach(input);
    }

    // Handled ones too: whatever under the pointer takes a move or the release, the gesture still has to see it end.
    private readonly PointerEventHandler MoveHandler;
    private readonly PointerReleasedEventHandler UpHandler;
    private readonly PointerEventHandler LostCaptureHandler;
    private readonly PointerReleasedEventHandler PreviewUpHandler;
    private readonly PointerEventHandler ArmedMoveHandler;

    private void Attach(IInputComponent source)
    {
        TakeBack(_offer);
        source.AddHandler(PointerEvents.PointerMovedEvent, MoveHandler, handledEventsToo: true);
        source.AddHandler(PointerEvents.PointerReleasedEvent, UpHandler, handledEventsToo: true);
        source.AddHandler(PointerEvents.PreviewPointerReleasedEvent, PreviewUpHandler, handledEventsToo: true);
        _sourceRoot?.RemoveHandler(PointerEvents.PointerMovedEvent, ArmedMoveHandler);
        _sourceRoot = (source as IUIComponent)?.RootVisual is IInputComponent root && !ReferenceEquals(root, source) ? root : null;
        _sourceRoot?.AddHandler(PointerEvents.PointerMovedEvent, ArmedMoveHandler, handledEventsToo: true);
    }

    private void OnArmedMove(object sender, PointerEventArgs e)
    {
        if (!_dragging && !CapturedElsewhere(e.Pointer))
        {
            OnMove(sender, e);
        }
    }

    private bool CapturedElsewhere(Pointer pointer)
    {
        for (var at = pointer.Captured as IUIComponent; at != null; at = at.VisualParent)
        {
            if (ReferenceEquals(at, _source))
            {
                return false;
            }
        }

        return pointer.Captured != null;
    }

    // A press starts a drag when it landed on a drag handle - or when the source declares none at all, which is the
    // whole-body behavior everything had before handles existed. ONE walk answers both questions, so the common case
    // (no handles) costs a scan of a single item template and nothing else.
    // The handle's BOUNDS decide, not a hit-test: a press between the strokes of a ≡ glyph is still a press on the grip.
    private bool PressedOnDragHandle(IInputComponent input, Pointer pointer)
    {
        if (input is not IUIComponent source) return true;
        var local = pointer.GetPosition(input);
        var declared = false;
        foreach (var handle in GetDragHandles(source))
        {
            declared = true;
            if (handle.TransformBoundsToVisual(source).Contains(local)) return true;
        }
        return !declared;
    }

    private void OnMove(object sender, PointerEventArgs e)
    {
        if (_source == null || !ReferenceEquals(e.Pointer, DragPointer)) return;
        if (!_dragging)
        {
            if (DragPointer.Properties.Buttons == MouseButtons.None)
            {
                Detach(_source);
                Reset();
                return;
            }

            if (!PlatformSettings.ExceedsDragThreshold(PointerOnScreen() - _startScreen)) return;
            // A finger in a list it can scroll carries a row only once it has held it: until then its move is a scroll.
            if (!FingerScroll.LetsFingerCarry(e.Pointer, (IUIComponent)_source)) return;
            if (WaitsForSystem()) return;
            BeginDrag();
        }
        e.Handled = true;   // the carried thing's, so a scroll area around it does not take the finger
        if (_externalCapable) return;   // the gesture belongs to the OS from here - it draws the ghost and reports the drop
        if (LeavesThroughBridge(out var bridge))
        {
            HandOver(bridge);
            return;
        }

        ShowOrMoveGhost();
        UpdateDragOver();
    }

    // A drag that left the scene it started in - off it, or over the window's controls above it - goes on in the window
    // the scene is shown in, once its picture is baked.
    private bool LeavesThroughBridge(out IDragBridge bridge)
    {
        bridge = null;
        return _source.RootVisual is { KeepsDrags: true } root && _ghostBgra != null &&
               root.TryGetDragBridge(out bridge) && !bridge.IsPointerOverRoot;
    }

    // The window carries the drag on from here; this session waits to hear how it ended and tells the source.
    private void HandOver(IDragBridge bridge)
    {
        var root = _source.RootVisual;
        HideGhost();
        ResetDropFeedback();
        Detach(_source);
        if (ReferenceEquals(DragPointer.Captured, _source)) DragPointer.Capture(null);
        _carriedOn = true;
        var picture = new DragGhostPicture(_ghostBgra, _ghostW, _ghostH, _ghostBakeScale);
        bridge.CarryOn(_data, _allowedEffects, picture, effects => Post(root, () => OnCarriedOnCompleted(effects)));
    }

    // Live feedback, every move: which AllowDrop target is under the cursor (across windows), highlight it via IsDragOver,
    // fire its DragOverCommand, and auto-scroll a scroll area the cursor is near the edge of.
    private void UpdateDragOver()
    {
        var screen = DragScreenPoint;
        IUIComponent target = null;
        IUIComponent hit = null;
        // An OS-driven drag names the window it is over (the drop target that was called), which is exact even with
        // overlapping windows; our own loop asks the source's root.
        var root = RootUnderPointer(screen);
        if (root != null)
        {
            hit = root.HitTest(root.PointToClient(screen)) as IUIComponent;
            AutoScroll(hit, root, screen);
            target = TargetOf(hit);
        }

        UpdateSpringLoad(hit);
        UpdateWindowRaise(root as IWindow);
        _hit = hit;

        if (!ReferenceEquals(target, _currentTarget))
        {
            if (_currentTarget != null)
            {
                Leave(_currentTarget);
            }
            _currentTarget = target;
            if (_currentTarget != null)
            {
                SetIsDragOver((AdamantiumComponent)_currentTarget, true);
                RaiseDragEvent(_currentTarget, DragDropEvents.PreviewDragEnterEvent, DragDropEvents.DragEnterEvent);
            }
        }

        UpdateInsertionIndicator(target != null ? root : null, hit);

        // Effects -> cursor feedback. Default to the modifier's gesture (Ctrl = Copy, else Move) over a valid target, None
        // when there's no target; the target's DragOverCommand may DOWNGRADE it (e.g. to None: this payload can't land here
        // right now). The resulting effect drives the cursor AND the eventual drop.
        var effects = DragDropEffects.None;
        Cursor cursor = null;
        if (target != null)
        {
            var args = AskDragOver(target);
            effects = args.Effects;
            cursor = args.DragCursor;   // a target that wants to say something the effect cannot
        }

        if (_intoItsOwnOrder)
        {
            effects = DragDropEffects.None;
            cursor = null;
        }

        _dragEffects = effects;
        // The OS owns the cursor for the whole of an OS-driven gesture (it draws the standard drag cursors from the
        // effect we report back), so our override - DragCursor included - would only fight it.
        if (_externalActive) _externalEffect = effects;
        else if (CursorState.Of(_source) is { } cursorState) cursorState.Override = cursor ?? CursorFor(effects);
    }

    // Controls first (they may own this drag entirely), then the view-model's command unless one of them handled it.
    private DragDropEventArgs AskDragOver(IUIComponent target)
    {
        var args = RaiseDragPair(target, DragArgs(target, DragDropEvents.PreviewDragOverEvent),
            DragDropEvents.PreviewDragOverEvent, DragDropEvents.DragOverEvent);
        if (!args.Handled && GetDragOverCommand((AdamantiumComponent)target) is { } over && over.CanExecute(args)) over.Execute(args);
        return args;
    }

    // The routed half of the drop API: the same argument the commands get, raised on the AllowDrop target so a CONTROL can
    // react to the drag without a view-model. OriginalSource is the element actually under the pointer (the target is only
    // the nearest AllowDrop ancestor of it), which is how a handler tells WHICH row the drag is over.
    private DragDropEventArgs DragArgs(IUIComponent target, RoutedEvent routedEvent) =>
        new(_data, DraggedFrom, DragPointer.GetPosition((IInputComponent)target))
        {
            Effects = DefaultEffects(),
            RoutedEvent = routedEvent,
            OriginalSource = _hit,
            InsertIndex = _insertIndex,
            InsertBefore = _insertBefore,
            DropGroup = _insertGroup,
            DropTarget = _dropTarget,
            Placement = _placement,
        };

    private void Leave(IUIComponent target)
    {
        SetIsDragOver((AdamantiumComponent)target, false);
        var args = RaiseDragPair(target, DragArgs(target, DragDropEvents.PreviewDragLeaveEvent),
            DragDropEvents.PreviewDragLeaveEvent, DragDropEvents.DragLeaveEvent);
        if (GetDragLeaveCommand((AdamantiumComponent)target) is { } leave && leave.CanExecute(args))
        {
            leave.Execute(args);
        }
    }

    // Enter/leave are notifications that the target changed - what they set in Effects is not read, because the DragOver
    // that follows on the very same pass decides it.
    private void RaiseDragEvent(IUIComponent target, RoutedEvent preview, RoutedEvent bubble) =>
        RaiseDragPair(target, DragArgs(target, preview), preview, bubble);

    // Preview first (tunnels window -> target), then the plain event (bubbles back out) - ONE argument object for both,
    // which is what makes a parent's Handled in the preview veto the bubbling handlers AND the command after them.
    private DragDropEventArgs RaiseDragPair(IUIComponent target, DragDropEventArgs args, RoutedEvent preview,
        RoutedEvent bubble)
    {
        var observable = (IObservableComponent)target;
        args.RoutedEvent = preview;
        observable.RaiseEvent(args);
        args.RoutedEvent = bubble;
        observable.RaiseEvent(args);
        return args;
    }

    // Ctrl = Copy, otherwise Move (WPF/Explorer convention). The per-target DragOver can override this. The key query
    // goes to the platform, which answers with the PHYSICAL state - the queue-synchronized one is stale while the mouse
    // is captured, which is exactly when a drag asks.
    private DragDropEffects DefaultEffects()
    {
        if (_externalActive) return ExternalDefaultEffects();
        var keyboard = _source?.UIContext?.Keyboard;
        var control = keyboard != null && (keyboard.IsKeyDown(Key.LeftCtrl) || keyboard.IsKeyDown(Key.RightCtrl));
        return Narrow(control ? DragDropEffects.Copy : DragDropEffects.Move);
    }

    // The modifier's choice, limited to what this drag allows. A drag that permits only Link (or only Copy) must not be
    // turned into a Move by a modifier - so when the wanted effect is not on offer, the first allowed one stands in.
    private DragDropEffects Narrow(DragDropEffects wanted)
    {
        if ((wanted & _allowedEffects) != 0) return wanted;
        if ((_allowedEffects & DragDropEffects.Move) != 0) return DragDropEffects.Move;
        if ((_allowedEffects & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
        if ((_allowedEffects & DragDropEffects.Link) != 0) return DragDropEffects.Link;
        return DragDropEffects.None;
    }

    private Cursor CursorFor(DragDropEffects effects) => effects switch
    {
        DragDropEffects.None => Cursors.No,        // ⊘ can't drop here
        DragDropEffects.Copy => Cursors.DragCopy,  // arrow + green plus
        DragDropEffects.Link => Cursors.DragLink,
        _ => Cursors.DragMove,
    };

    // The insertion line: over an AllowDrop items host (a ListBox or a TreeView), show a bar where an item would land and
    // remember that index for the drop. Recreated (not mutated) when the list or caret moves - a fresh adorner renders at
    // once. The bar runs ACROSS the item flow: a horizontal caret between stacked rows, a vertical one between side-by-side
    // items (a WrapPanel), so it reads right in any layout.
    private void UpdateInsertionIndicator(IRootVisualComponent window, IUIComponent hit)
    {
        ItemsControl list = null;
        for (var c = hit; c != null; c = c.VisualParent)
        {
            if (c is ListBox or TreeView or TreeDataGrid
                || c is ItemsControl { ItemsHostPanel: IDropGapPanel { SupportsDropGap: true } } gapList && GetAllowDrop(gapList)
                && LiftedFrom(gapList) != null)
            {
                list = (ItemsControl)c;
                break;
            }
        }

        // A list that keeps an order of its own puts an item where that order says: dropped back into it, nothing moves.
        _intoItsOwnOrder = list != null && GetInsertionCue(list) == DropInsertionCue.None && IsWithin(DraggedFrom, list);

        // The list's own host draws the line: its window, or the scene's plate it stands on, in that plate's plane.
        if (list == null || window == null || !IAdornerHost.TryFind(list, out var host) || GetInsertionCue(list) == DropInsertionCue.None)
        {
            ClearIndicator();
            return;
        }

        if (list is TreeView tree)   // hierarchy: sibling-vs-child by the row zone (the hybrid tree-drop)
        {
            UpdateTreeDrop(tree, hit, host);
            return;
        }

        if (list is TreeDataGrid grid)
        {
            UpdateRowDrop(grid, hit, host);
            return;
        }

        // Flat list: a caret at the insertion seam; no hierarchical placement.
        _placement = DropPlacement.None;
        _dropTarget = null;
        _insertGroup = null;
        var flow = ItemFlowOrientation(list);
        var index = ComputeInsertion(list, flow, out var caret);
        _insertIndex = index;
        // Anchor to insert BEFORE must SURVIVE the source removal: skip items that are being dragged (they're the ListBox
        // selection - still present during the drag), so a reorder landing INSIDE the moved pack keeps a real anchor instead
        // of losing it and appending to the end. First non-dragged item at/after the caret; null (append) if there is none.
        _insertBefore = AnchorAt(list, index);
        var items = list.Items;
        // Panels that open a gap at the insertion point need no caret; an empty list has no seam, so its drag-over
        // highlight is the cue and the drop lands at index 0.
        if ((items?.Count ?? 0) == 0)
        {
            SetDropGap(null, DropSlot.None);
            ClearIndicatorVisual();
            _insertIndex = 0;
            _insertBefore = null;
            return;
        }

        // The slot comes from the PANEL's own grid, not from ComputeInsertion: that one measures against the containers,
        // and the gap moves them, so feeding it back would make the gap chase itself between two slots. In a list showing
        // groups it is asked even for a caret: only the panel knows which group a seam between two belongs to.
        var hostPanel = HostPanel(list);
        var gapWanted = GetInsertionCue(list) == DropInsertionCue.Gap && hostPanel is { SupportsDropGap: true };
        var slot = DropSlot.None;
        if (hostPanel != null && (gapWanted || list.GroupHeaderPlaces.Count > 0) &&
            hostPanel.TryGetDropSlot(DragPointer.GetPosition((IInputComponent)hostPanel), LiftedFrom(list), out slot))
        {
            TakeSlot(list, slot);

            // A folded group shows no items to open a gap or a caret among: the drop goes in it, framed on its header.
            if (slot.Group != null && FoldedHeaderOf(list, slot.Group) is { } folded)
            {
                SetDropGap(null, DropSlot.None);
                ShowIndicator(list, host, folded.TransformBoundsToVisual(list), Orientation.Horizontal, frame: true);
                return;
            }

            if (gapWanted)
            {
                ClearIndicatorVisual();
                SetDropGap(hostPanel, slot, list);
                return;
            }

            if (slot.Group != null)
            {
                caret = GroupCaret(list, flow, slot, caret);
            }
        }

        SetDropGap(null, DropSlot.None);
        // The bar runs PERPENDICULAR to the item flow.
        var barOrientation = flow == Orientation.Vertical ? Orientation.Horizontal : Orientation.Vertical;
        ShowIndicator(list, host, caret, barOrientation, frame: false);
    }

    // Hybrid tree drop: the row zone under the cursor decides sibling-vs-child. Top third -> caret ABOVE (Before), bottom
    // third -> caret BELOW (After), middle -> a FRAME around the row (Into, as a child). DropTarget = the hovered node.
    private void UpdateTreeDrop(TreeView tree, IUIComponent hit, IAdornerHost host)
    {
        TreeViewItem container = null;
        for (var c = hit; c != null && !ReferenceEquals(c, tree); c = c.VisualParent)
        {
            if (c is TreeViewItem tvi) { container = tvi; break; }
        }

        _insertIndex = -1;
        _insertBefore = null;
        _insertGroup = null;

        if (container == null)   // empty area -> drop into the root, no cue
        {
            _placement = DropPlacement.Into;
            _dropTarget = null;
            ClearIndicatorVisual();
            return;
        }

        const double thickness = 8.0;
        var pItem = DragPointer.GetPosition((IInputComponent)container);
        var top = new Vector2<double>(DragPointer.GetPosition((IInputComponent)tree).X - pItem.X,
                              DragPointer.GetPosition((IInputComponent)tree).Y - pItem.Y);   // container top-left in tree coords
        var size = container.RenderSize;
        _dropTarget = container.DataContext;   // the node (BindRow sets DataContext = node)

        Rect rect;
        bool frame;
        if (pItem.Y < size.Height / 3.0)
        {
            _placement = DropPlacement.Before;
            rect = new Rect(top.X, top.Y - thickness / 2.0, size.Width, thickness);
            frame = false;
        }
        else if (pItem.Y > size.Height * 2.0 / 3.0)
        {
            _placement = DropPlacement.After;
            rect = new Rect(top.X, top.Y + size.Height - thickness / 2.0, size.Width, thickness);
            frame = false;
        }
        else
        {
            _placement = DropPlacement.Into;
            rect = new Rect(top.X, top.Y, size.Width, size.Height);
            frame = true;
        }

        ShowIndicator(tree, host, rect, Orientation.Horizontal, frame);
    }

    // A table's rows: the half of the row under the cursor puts the drop before or after its record - DropTarget - with a
    // caret across the visible width at that edge. Above the rows the drop goes before the first shown one, below them
    // after the last; an empty table takes it first. A caption or a details panel names no row.
    private void UpdateRowDrop(TreeDataGrid grid, IUIComponent hit, IAdornerHost host)
    {
        DataGridRow row = null;
        for (var c = hit; c != null && !ReferenceEquals(c, grid); c = c.VisualParent)
        {
            if (c is DataGridRow found)
            {
                row = found;
                break;
            }
        }

        _insertIndex = -1;
        _insertBefore = null;
        _insertGroup = null;
        _placement = DropPlacement.None;
        _dropTarget = null;
        bool after;
        if (row != null)
        {
            after = DragPointer.GetPosition((IInputComponent)row).Y > row.RenderSize.Height / 2.0;
        }
        else
        {
            // Off the rows: above them (the headers) the first shown row takes the drop, below the last one the last.
            var shown = grid.ItemsHostPanel?.VisualChildren.OfType<DataGridRow>().Where(r => r.RenderSize.Height > 0).ToList();
            if (shown is not { Count: > 0 })
            {
                // An empty table, like an empty list: its drag-over highlight is the cue, and the drop lands first.
                _insertIndex = 0;
                ClearIndicatorVisual();
                return;
            }

            var pointer = DragPointer.GetPosition((IInputComponent)grid).Y;
            var top = shown.MinBy(r => r.TransformBoundsToVisual(grid).Y);
            var bottom = shown.MaxBy(r => r.TransformBoundsToVisual(grid).Bottom);
            after = pointer >= bottom.TransformBoundsToVisual(grid).Bottom;
            row = after ? bottom : pointer < top.TransformBoundsToVisual(grid).Y ? top : null;
        }

        if (row is not { IsGroup: false, IsRowDetails: false, Item: { } record } || !ReferenceEquals(row.Owner, grid))
        {
            ClearIndicatorVisual();
            return;
        }

        const double thickness = 8.0;
        var bounds = row.TransformBoundsToVisual(grid);
        _dropTarget = record;
        _placement = after ? DropPlacement.After : DropPlacement.Before;
        var y = after ? bounds.Y + bounds.Height : bounds.Y;
        var rect = new Rect(0, y - thickness / 2.0, grid.RenderSize.Width, thickness);
        ShowIndicator(grid, host, rect, Orientation.Horizontal, frame: false);
    }

    // Create (or reuse) the themed cue and place it. Recreated only when the host, rect, or frame/caret mode changes.
    private void ShowIndicator(ItemsControl list, IAdornerHost host, Rect rect, Orientation orientation, bool frame)
    {
        if (ReferenceEquals(list, _indicatorList) && ReferenceEquals(host.AdornerLayer, _indicatorLayer)
            && rect == _indicatorRect && frame == _indicatorFrame && _indicator != null)
        {
            return;   // nothing moved
        }

        ClearIndicatorVisual();
        _indicatorList = list;
        _indicatorLayer = host.AdornerLayer;
        _indicatorRect = rect;
        _indicatorFrame = frame;

        // A themed control; IsFrame swaps the caret for a "drop into" outline. The rect is given to the cue, since the
        // adorner stage re-arranges adorners every frame.
        var indicator = new DropInsertionIndicator
        {
            AdornedElement = list, Orientation = orientation, IsFrame = frame, TargetRect = rect
        };
        if (list.UIContext?.ThemeManager is { CurrentTheme: { } theme } manager) manager.ApplyTheme(theme, indicator);
        _indicator = indicator;
        _indicatorLayer.Add(_indicator);
    }

    // The item-flow direction of a host's realized panel: a WrapPanel/StackPanel expose it; anything else (the default
    // virtualizing stack, a TreeView's flat rows) flows vertically.
    private Orientation ItemFlowOrientation(ItemsControl list) => list.ItemsHostPanel switch
    {
        WrapPanel wp => wp.Orientation,
        StackPanel sp => sp.Orientation,
        _ => Orientation.Vertical,
    };

    // The index comes from the nearest realized container's mid-line (gaps fall through hit-test); the caret sits in the
    // seam between index-1 and index, in list coordinates, so it depends only on the index.
    private int ComputeInsertion(ItemsControl list, Orientation flow, out Rect caret)
    {
        const double thickness = 8.0;   // the caret's thin dimension (fits the theme template's end-cap dots)
        var horizontal = flow == Orientation.Horizontal;
        var listSize = list.RenderSize;
        var count = list.Items?.Count ?? 0;
        var pList = DragPointer.GetPosition((IInputComponent)list);

        IUIComponent nearest = null;
        var nearestIndex = -1;
        Vector2<double> nearestPItem = default;
        var nearestSize = default(Size<double>);
        var best = double.MaxValue;
        foreach (var i in list.ItemContainerGenerator.RealizedIndices)
        {
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is not { } c) continue;
            var pItem = DragPointer.GetPosition((IInputComponent)c);
            var size = c.RenderSize;
            // Squared distance from the cursor to this container's rect (0 while inside it).
            var dx = pItem.X < 0 ? -pItem.X : pItem.X > size.Width ? pItem.X - size.Width : 0;
            var dy = pItem.Y < 0 ? -pItem.Y : pItem.Y > size.Height ? pItem.Y - size.Height : 0;
            var dist = dx * dx + dy * dy;
            if (dist < best) { best = dist; nearest = c; nearestIndex = i; nearestPItem = pItem; nearestSize = size; }
        }

        if (nearest == null)   // nothing realized (empty list)
        {
            caret = horizontal ? new Rect(0, 0, thickness, listSize.Height) : new Rect(0, 0, listSize.Width, thickness);
            return count;
        }

        var after = horizontal ? nearestPItem.X > nearestSize.Width / 2.0 : nearestPItem.Y > nearestSize.Height / 2.0;
        var index = nearestIndex + (after ? 1 : 0);   // insert BEFORE item `index`
        var nearestRect = new Rect(pList.X - nearestPItem.X, pList.Y - nearestPItem.Y, nearestSize.Width, nearestSize.Height);
        caret = SeamCaret(horizontal, thickness, RealizedRect(list, index - 1), RealizedRect(list, index), nearestRect, after);
        return index;
    }

    // The container at `index` as a rect in the LIST's local coords, via TransformBoundsToVisual (element-to-element, no
    // cursor bridge needed). Null if not realized.
    private Rect? RealizedRect(ItemsControl list, int index)
    {
        if (index < 0 || list.ItemContainerGenerator.ContainerFromIndex(index) is not { } c) return null;
        return c.TransformBoundsToVisual(list);
    }

    // Neighbors on one line: the midpoint of their gap. At a wrap or list end: the side of `nearest` the cursor is on.
    private Rect SeamCaret(bool horizontal, double t, Rect? before, Rect? after, Rect nearest, bool afterSide)
    {
        if (before is { } b && after is { } a)
        {
            var sameLine = horizontal ? Math.Abs(b.Y - a.Y) < 1.0 : Math.Abs(b.X - a.X) < 1.0;
            if (sameLine)
            {
                return horizontal
                    ? new Rect((b.X + b.Width + a.X) / 2.0 - t / 2.0, b.Y, t, b.Height)
                    : new Rect(b.X, (b.Y + b.Height + a.Y) / 2.0 - t / 2.0, b.Width, t);
            }
        }

        // Boundary / end: the seam is at the nearest item's TRAILING edge (cursor in its second half) or LEADING edge (first).
        if (horizontal)
        {
            var x = afterSide ? nearest.X + nearest.Width : nearest.X;
            return new Rect(x - t / 2.0, nearest.Y, t, nearest.Height);
        }

        var y = afterSide ? nearest.Y + nearest.Height : nearest.Y;
        return new Rect(nearest.X, y - t / 2.0, nearest.Width, t);
    }

    // Remove the cue adorner + reset its visual state, but KEEP the resolved drop target (the tree path clears the visual
    // over empty space yet still wants Placement/DropTarget for the drop).
    private void ClearIndicatorVisual()
    {
        if (_indicator != null)
        {
            _indicatorLayer?.Remove(_indicator);
            _indicator.AdornedElement = null;   // drop the inheritance link so the host doesn't retain the cue
            // A cue is made anew for every move; one only taken off went on following the theme for good.
            DiscardedVisuals.PublishSubtree(_indicator);
        }
        _indicator = null;
        _indicatorLayer = null;
        _indicatorList = null;
        _indicatorRect = Rect.Empty;
        _indicatorFrame = false;
    }

    // The panel currently holding a drop gap open, so it can be closed again from anywhere the cue is dropped.
    private IDropGapPanel _gapPanel;

    private ItemsControl _liftedList;
    private System.Collections.IList _lifted;

    // A gap belongs to ONE panel at a time: moving to another list has to close the first, or a list the cursor left
    // would keep a hole in it for the rest of the gesture.
    // The first item at or after the seam that is not being dragged: the source removes dragged items before the target
    // inserts before this anchor, so it must survive the removal.
    // In a group, only an item of that group: past its end the drop appends to the group, and the next group's first
    // item is no anchor for it.
    private object AnchorAt(ItemsControl list, int index, int end = -1)
    {
        var items = list?.Items;
        if (items == null) return null;

        var dragged = LiftedFrom(list);
        var stop = end >= 0 ? Math.Min(end, items.Count) : items.Count;
        for (var i = index; i >= 0 && i < stop; i++)
        {
            if (dragged?.Contains(items[i]) != true) return items[i];
        }

        return null;   // nothing but dragged items after the seam - append
    }

    private void SetDropGap(IDropGapPanel panel, DropSlot slot, ItemsControl list = null)
    {
        if (!ReferenceEquals(_gapPanel, panel) && _gapPanel != null) _gapPanel.ShowDropGap(DropSlot.None, null);
        _gapPanel = panel;
        panel?.ShowDropGap(slot, slot.Exists && list != null ? LiftedFrom(list) : null);
    }

    // Where the drop lands, as the panel's slot says - in its group, if it has one.
    private void TakeSlot(ItemsControl list, DropSlot slot)
    {
        _insertIndex = slot.Index;
        _insertGroup = slot.Group;
        _insertBefore = AnchorAt(list, slot.Index, slot.Group != null ? slot.GroupEnd : -1);
    }

    // The header of a group shown and folded, which a drop into it is framed on; null for an open one.
    private GroupHeader FoldedHeaderOf(ItemsControl list, CollectionViewGroup group)
    {
        foreach (var place in list.GroupHeaderGenerator.RealizedPlaces)
        {
            if (list.GroupHeaderGenerator.HeaderAt(place) is { IsExpanded: false } header &&
                ReferenceEquals(header.DataContext, group))
            {
                return header;
            }
        }

        return null;
    }

    // The caret at a slot in a group: between two of its items, or at the edge of its first or last - never against the
    // next group's first item, which a seam found by distance alone could land on.
    private Rect GroupCaret(ItemsControl list, Orientation flow, DropSlot slot, Rect nearCaret)
    {
        const double thickness = 8.0;
        var horizontal = flow == Orientation.Horizontal;
        var before = slot.Index > slot.GroupStart ? RealizedRect(list, slot.Index - 1) : null;
        var after = slot.Index < slot.GroupEnd ? RealizedRect(list, slot.Index) : null;
        if (after is { } next)
        {
            return SeamCaret(horizontal, thickness, before, after, next, afterSide: false);
        }

        return before is { } last ? SeamCaret(horizontal, thickness, null, null, last, afterSide: true) : nearCaret;
    }

    private bool IsWithin(IInputComponent source, IUIComponent list)
    {
        for (var c = source as IUIComponent; c != null; c = c.VisualParent)
        {
            if (ReferenceEquals(c, list))
            {
                return true;
            }
        }

        return false;
    }

    private System.Collections.IList LiftedFrom(ItemsControl list)
    {
        if (ReferenceEquals(_liftedList, list)) return _lifted;

        _liftedList = list;
        _lifted = null;
        var host = list.ItemsHostPanel;
        for (var c = DraggedFrom as IUIComponent; c != null && host != null; c = c.VisualParent)
        {
            if (!ReferenceEquals(c.VisualParent, host)) continue;

            if (c is not IFundamentalUIComponent { DataContext: { } pressed }) break;

            var selected = (list as ListBox)?.SelectedItems;
            _lifted = selected != null && selected.Contains(pressed) ? selected : new List<object> { pressed };
            break;
        }

        return _lifted;
    }

    // The list asks its own items host - no walking the tree for it, and it answers before anything is realized, which
    // is what an EMPTY list needs (a drop into one is exactly when this matters).
    private IDropGapPanel HostPanel(ItemsControl list) => list.ItemsHostPanel as IDropGapPanel;

    private void ClearIndicator()
    {
        SetDropGap(null, DropSlot.None);
        ClearIndicatorVisual();
        _insertIndex = -1;
        _insertBefore = null;
        _insertGroup = null;
        _dropTarget = null;
        _placement = DropPlacement.None;
    }

    // Auto-scroll: when the cursor sits in the top/bottom edge band of the nearest ScrollViewer, scroll it steadily via a
    // TIMER (not per-move), so the speed is time-based (independent of how fast the mouse moves) and holding still at the
    // edge keeps scrolling. Speed = DragDrop.AutoScrollSpeed (px/sec) on the ScrollViewer, ramped by how deep into the band.
    private void AutoScroll(IUIComponent hit, IRootVisualComponent window, PixelPoint screen)
    {
        var band = DragDropOptions.AutoScrollBand;

        // A TAB STRIP is a scroll area too, and the only one that matters here: a tab scrolled out of sight cannot be
        // dropped onto at all, because a drag cannot be put down to scroll and picked back up. Tried before the
        // ScrollViewers because it is the innermost thing under the pointer when the pointer is over a strip - and
        // asked FIRST for the same reason a strip is asked first for the wheel.
        for (var node = hit; node != null; node = node.VisualParent)
        {
            if (node is not Controls.TabStripScroller strip) continue;

            var at = DragPointer.GetPosition(strip);
            var along = strip.Orientation == Core.Controls.Orientation.Horizontal ? at.X : at.Y;
            if (strip.PanNear(along, band, strip.AutoScrollRate)) return;
        }

        // Chains outward to the first scrollable that can move in the pull direction, like the wheel
        // (ScrollViewer.ScrollChaining="False" opts out).
        foreach (var sv in ScrollablesUnder(hit, window, screen))
        {
            var local = DragPointer.GetPosition((IInputComponent)sv);
            var size = sv.RenderSize;
            // Both axes: an area that scrolls sideways (a wrap flow, a tab strip) needs the edge to pull just as much as
            // a vertical list does. Each axis is measured on its own, so a corner drags diagonally.
            var pull = new Vector2<double>(
                (float)EdgePull(local.X, size.Width, band),
                (float)EdgePull(local.Y, size.Height, band));
            if (pull.X == 0 && pull.Y == 0) continue;

            pull = new Vector2<double>(CanScroll(sv, pull.X, horizontal: true) ? pull.X : 0,
                               CanScroll(sv, pull.Y, horizontal: false) ? pull.Y : 0);
            if (pull.X == 0 && pull.Y == 0)
            {
                if (!ScrollViewer.GetScrollChaining((AdamantiumComponent)sv)) break;   // opted out - the pull stops here
                continue;                                                              // nothing to give: try the parent
            }

            var speed = GetAutoScrollSpeed((AdamantiumComponent)sv) * (AutoScrollTickMs / 1000.0);   // px/sec -> px/tick
            _autoScrollViewer = sv;
            _autoScrollPerTick = new Vector2<double>((float)(pull.X * speed), (float)(pull.Y * speed));
            _autoScrollTimer ??= CreateAutoScrollTimer();
            if (!_autoScrollTimer.IsEnabled) _autoScrollTimer.Start();
            return;
        }

        StopAutoScroll();
    }

    /// <summary>Is there room left to move this way? Extent must exceed the viewport, and the offset must not already be
    /// against the edge the pull is heading for - exactly what the wheel checks before handing off to a parent.</summary>
    private bool CanScroll(ScrollViewer sv, double pull, bool horizontal)
    {
        if (pull == 0) return false;
        var extent = horizontal ? sv.ExtentSize.Width : sv.ExtentSize.Height;
        var viewport = horizontal ? sv.ViewportSize.Width : sv.ViewportSize.Height;
        if (extent <= viewport + 0.5) return false;

        var offset = horizontal ? sv.ScrollOffset.X : sv.ScrollOffset.Y;
        return pull > 0 ? offset < extent - viewport - 0.5 : offset > 0.5;
    }

    /// <summary>How hard one edge pulls along one axis: 0 outside the band, easing from 0 at its inner edge to ±1 at the
    /// very edge, so the scroll eases in instead of jumping to full speed.</summary>
    private double EdgePull(double position, double extent, double band)
    {
        if (position < band) return -Math.Clamp((band - position) / band, 0, 1);
        if (position > extent - band) return Math.Clamp((position - (extent - band)) / band, 0, 1);
        return 0;
    }

    // Walks up from the hit element; hit-testing skips non-interactive elements, so it falls back to the visuals under
    // the point.
    private IEnumerable<ScrollViewer> ScrollablesUnder(IUIComponent hit, IRootVisualComponent root, PixelPoint screen)
    {
        var seen = new HashSet<ScrollViewer>();
        for (var c = hit; c != null; c = c.VisualParent)
        {
            if (c is ScrollViewer found && seen.Add(found)) yield return found;
        }

        // Front-to-back, so the innermost comes first - the same order the ancestor walk produces, and the order the
        // pull should be offered in.
        foreach (var visual in root.GetVisualsAt(root.PointToClient(screen)))
        {
            if (visual is ScrollViewer found && seen.Add(found)) yield return found;
        }
    }

    private DispatcherTimer CreateAutoScrollTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(AutoScrollTickMs) };
        timer.Tick += (_, _) =>
        {
            if (!IsDragActive || _autoScrollViewer == null || (_autoScrollPerTick.X == 0 && _autoScrollPerTick.Y == 0))
            {
                StopAutoScroll();
                return;
            }
            _autoScrollViewer.SetScrollOffset(_autoScrollViewer.ScrollOffset + _autoScrollPerTick);
        };
        return timer;
    }

    private void StopAutoScroll()
    {
        _autoScrollTimer?.Stop();
        _autoScrollViewer = null;
        _autoScrollPerTick = default;
    }

    // Spring-loading: find the nearest ISpringLoadable under the cursor. While the cursor rests over the SAME one the
    // armed timer keeps counting; move to a different one (or off any) and it restarts/stops. On fire the target activates.
    private void UpdateSpringLoad(IUIComponent hit)
    {
        ISpringLoadable target = null;
        for (var c = hit; c != null; c = c.VisualParent)
        {
            if (c is ISpringLoadable s) { target = s; break; }
        }

        if (ReferenceEquals(target, _springTarget)) return;   // same element - let the running dwell continue
        _springTarget = target;
        _springTimer ??= CreateSpringTimer();
        _springTimer.Stop();
        if (target != null) _springTimer.Start();
    }

    // Dwell over ANOTHER of our windows and it comes to the front, so a drag can reach content hidden behind the window
    // it started in. Raised WITHOUT focus (IWindow.BringToFront): taking the foreground would make the OS revoke the
    // mouse capture and cancel the very drag doing the reaching. Dwell rather than instant, or windows would flap up as
    // the pointer merely swept across them.
    private void UpdateWindowRaise(IWindow window)
    {
        var target = window != null && !ReferenceEquals(window, SourceWindow(_source as IUIComponent)) ? window : null;
        if (ReferenceEquals(target, _raiseCandidate)) return;   // same window - let the running dwell continue
        _raiseCandidate = target;
        _raiseTimer ??= CreateRaiseTimer();
        _raiseTimer.Stop();
        if (target != null) _raiseTimer.Start();
    }

    private DispatcherTimer CreateRaiseTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DragDropOptions.ResolveDwell(DragDropOptions.WindowRaiseDelayMs)) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();   // one-shot per dwell
            if (IsDragActive) _raiseCandidate?.BringToFront();
        };
        return timer;
    }

    private DispatcherTimer CreateSpringTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DragDropOptions.ResolveDwell(DragDropOptions.SpringLoadDelayMs)) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();   // one-shot per dwell
            if (IsDragActive) _springTarget?.SpringLoad();
        };
        return timer;
    }

    /// <summary>
    /// Starts a drag from code without a threshold gesture. Non-blocking: the outcome arrives at the source's
    /// <c>DragCompletedCommand</c>; release drops, Esc cancels.
    /// </summary>
    /// <param name="source">Holds the capture, is pictured by the ghost and receives the drag commands.</param>
    /// <param name="data">The payload; null falls back to the source's <c>DragData</c>.</param>
    /// <param name="allowedEffects">Allowed outcomes; Ctrl picks Copy, and targets may only narrow them.</param>
    /// <returns>False when a drag is already in flight, or the source is null or in no UI context - with no mouse to carry
    /// it.</returns>
    public bool Start(IInputComponent source, object data, DragDropEffects allowedEffects)
    {
        if (!Arm(source, allowedEffects)) return false;
        BeginDrag(data);
        return true;
    }

    /// <summary>Carries on from <paramref name="source"/> - the panel a scene is shown in - a drag that left the scene,
    /// with the scene's data and picture; it ends as any drag of ours, and the source hears how.</summary>
    public bool CarryOn(IInputComponent source, IDataPackage data, DragDropEffects allowedEffects, DragGhostPicture picture)
    {
        // Released before the hand-over reached this thread: nothing is left to carry, and the scene hears None.
        if (source == null || Mouse.PointerOf(source).Properties.Buttons == MouseButtons.None) return false;
        if (!Arm(source, allowedEffects)) return false;
        Lift(data);
        _ghostBgra = picture.PremultipliedBgra;
        _ghostW = picture.Width;
        _ghostH = picture.Height;
        _ghostBakeScale = picture.Scale;
        PresentGhost();
        return true;
    }

    // A drag from code takes the source as a press does; false when one is already in flight or nothing can be carried.
    private bool Arm(IInputComponent source, DragDropEffects allowedEffects)
    {
        if (IsDragActive || source?.UIContext == null || allowedEffects == DragDropEffects.None) return false;
        _source = source;
        _startScreen = PointerOnScreen();
        _allowedEffects = allowedEffects;
        // The same two subscriptions a press makes, so the gesture ends through exactly one code path.
        Attach(source);
        return true;
    }

    private void BeginDrag(object data = null)
    {
        var records = Lift(data);
        BakeGhost(records);
    }

    // The source's payload taken up: captured, the source told, a picture offered as a file; returns the table's records
    // it carries, if it is a row.
    private IReadOnlyList<object> Lift(object data)
    {
        _dragging = true;
        _data = ResolveCarried(data, out var records);
        // Decided ONCE, here: an external-capable source runs the whole gesture through the OS drag loop (so it can be
        // dropped into other applications), everything else stays on our own loop with its live CLR payload. Never
        // switched mid-drag - the platform loop is modal and has to own the gesture from the start.
        _externalCapable = (GetAllowExternalDrag((AdamantiumComponent)_source) || Native is { CarriesInAppDrags: true }) &&
                           Native is { IsAvailable: true, BeginsDrags: false } &&
                           DragPointer.Type == PointerType.Mouse &&
                           Mouse.Platform?.Window == null &&
                           _source.RootVisual is not { KeepsDrags: true };
        DragPointer.Capture(_source);   // so move/up keep coming once the pointer leaves the source
        // An external overlay (a screenshot tool) stealing capture must not hang the drag.
        _source.AddHandler(PointerEvents.PointerCaptureLostEvent, LostCaptureHandler, handledEventsToo: true);
        TellStarted(_data);
        return records;
    }

    // The source records the payload's origin before any target touches its collections, and may add to the payload; the
    // point is in source coordinates.
    private void TellStarted(IDataPackage data)
    {
        var startArgs = new DragDropEventArgs(data, _source, SourceClientPoint(_startScreen))
        {
            // The origin collection (the source list's ItemsSource), so the VM can identify WHERE the drag came from by
            // reference - unambiguous after a Copy duplicates a value across lists.
            SourceItemsSource = (_source as IUIComponent)?.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault()?.ItemsSource
        };
        var started = GetDragStartedCommand((AdamantiumComponent)_source);
        if (started != null && started.CanExecute(startArgs)) started.Execute(startArgs);

        OfferPictureAsFile(data);
    }

    // What the source carries: the data given, else a row's own DragData, from its view model, else the table's records,
    // which are given back too.
    private IDataPackage ResolveCarried(object data, out IReadOnlyList<object> records)
    {
        records = data == null && _source is DataGridRow row && GetDragData(row) == null ? RecordsCarriedFrom(row) : null;
        return data != null ? AsPackage(data)
            : records != null ? AsPackage(records)
            : ResolveData((AdamantiumComponent)_source);
    }

    private void BakeGhost(IReadOnlyList<object> records)
    {
        // The ghost is a snapshot of every dragged element (the whole multi-selection), composited into a stack. Each bake
        // runs OFF the render thread (queued); the ghost appears once they've all arrived (a frame or two later).
        _dragCount = records?.Count ?? GetGhostElements(_source).Count;   // selection size -> the multi-drag count badge
        _ghostBakeScale = SourceRenderScale((IUIComponent)_source);   // the snapshot bakes at the source window's density

        // Ghost body: ONE representative snapshot - the source's custom DragTemplate if it declares one, else the dragged
        // element itself (an exact copy of the row). A multi-selection shows this single ghost plus a count badge, not a
        // stack of every selected row.
        IReadOnlyList<IUIComponent> body = BuildDragTemplate(_source) is { } custom ? [custom] : [(IUIComponent)_source];
        _grabPoint = ReferenceEquals(body[0], _source) && GetGhostAnchor((AdamantiumComponent)_source) == DragGhostAnchor.Grab
            ? SourceClientPoint(_startScreen)
            : null;
        _badgePart = default;
        var badge = _dragCount > 1 ? BuildCountBadge(_dragCount) : null;

        _ghostParts = new (byte[], int, int)[body.Count];
        _ghostPending = body.Count + (badge != null ? 1 : 0);
        for (int i = 0; i < body.Count; i++)
        {
            int index = i;
            Renderer?.RequestSnapshot(body[i], img => OnGhostPartReady(index, img));
        }
        if (badge != null) Renderer?.RequestSnapshot(badge, OnBadgeReady);
    }

    // A table's row carries the records of the selected rows when it is among them, else its own record.
    private IReadOnlyList<object> RecordsCarriedFrom(DataGridRow row)
    {
        if (row is not { Owner: { CanUserDragRows: true } grid, Item: { } record }) return null;

        var selected = grid.SelectedItems.Cast<object>().ToList();
        return selected.Count > 1 && selected.Any(item => ReferenceEquals(item, record)) ? selected : [record];
    }

    // Added after DragStarted and only if the source offered no files; the file is written lazily when a drop asks.
    private static void OfferPictureAsFile(IDataPackage package)
    {
        if (!DragDropOptions.OfferImagesAsFiles || package == null) return;
        if (!package.Contains(DataFormats.Image) || package.Contains(DataFormats.Files)) return;
        package.SetDeferred(DataFormats.Files, () => DragImageFile.Write(package.Get(DataFormats.Image) as byte[]));
    }

    // The device scale the snapshot bakes at = the source root's RenderScale (BuildLiveCache records at that density), so the
    // ghost bitmap is ALREADY physical-pixel sized. A monitor crossing re-scales RELATIVE to this, so it must be known - else
    // the re-scale double-applies the source density (ghost ends up bake x monitor too big on an already-high-DPI window).
    private static double SourceRenderScale(IUIComponent source) => source?.RootVisual?.RenderScale ?? 1.0;

    // A press on a record's row arms its drag. One does not that something took for itself - a column's line dragged in
    // the row, a slider or a text box in a cell holding the pointer - nor one on a button in a cell (an expander, a check
    // box), in the cell being edited, on a caption or a details panel; nor a double-click, nor Shift, which extends.
    public void PressRow(IInputComponent table, PointerPressedEventArgs e)
    {
        const InputModifiers shift = InputModifiers.LeftShift | InputModifiers.RightShift;
        if (e.ChangedButton != MouseButtons.Left || e.ClickCount > 1 || (e.Modifiers & shift) != 0 || IsDragActive ||
            table is not TreeDataGrid grid || e.Pointer.Captured != null)
        {
            return;
        }

        // Where it landed, not the table the event is told to by now.
        if (FindPressedRow(e.OriginalSource as IUIComponent) is not { } row || !ReferenceEquals(row.Owner, grid)) return;
        if (!LetsGoOfEarlierPress(e)) return;

        Arm(row, e);
    }

    // A source set with AllowDrag, pressed on its grip when it has any, or a record's row of a table whose rows drag.
    public bool PressDrags(IUIComponent element) => PressesASource(element) || FindPressedRow(element) != null;

    // It is a source or inside one, on the source's grip when it has any, and nothing between them takes the focus.
    private static bool PressesASource(IUIComponent element)
    {
        var onGrip = false;
        for (var at = element; at != null; at = at.VisualParent)
        {
            if (at.GetValue<bool>(AllowDragProperty))
            {
                return onGrip || !GetDragHandles(at).Any();
            }

            if (TakesThePress(at))
            {
                return false;
            }

            onGrip |= IsGrip(at);
        }

        return false;
    }

    // The record's row of a table whose rows the user drags that a press on the element drags; none on a button in a cell
    // (an expander, a check box), in the cell being edited, on a caption or a details panel.
    private static DataGridRow FindPressedRow(IUIComponent element)
    {
        for (var at = element; at != null; at = at.VisualParent)
        {
            if (at is DataGridCell { IsEditing: true } or ButtonBase or TreeDataGrid) return null;
            if (at is DataGridRow row)
            {
                return row is { IsGroup: false, IsRowDetails: false, Item: not null, Owner.CanUserDragRows: true } ? row : null;
            }
        }

        return null;
    }

    public void KeyDown(KeyEventArgs e)
    {
        // A native drag cancels through the platform's own loop (it owns the keyboard for the gesture), so only our own
        // in-app drag is canceled here.
        if (_dragging && !_carriedOn && e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelDrag();
        }
    }

    // Build the source's DragTemplate (if any) into a detached, themed, arranged visual bound to the payload; the async
    // snapshot path then bakes it into the ghost. Null when no template is set - the caller snapshots the element instead.
    private IUIComponent BuildDragTemplate(IInputComponent source)
    {
        if (source is not AdamantiumComponent c || GetDragTemplate(c) is not { } template) return null;
        try
        {
            if (template.Build(source as IUIComponent)?.RootComponent is not IUIComponent root) return null;
            if (root is FundamentalUIComponent fu)
            {
                fu.DataContext = _data?.Get<object>();   // the payload - the template's {Binding}s resolve against it
                fu.UIContext = (source as IDispatcherComponent)?.UIContext;   // the source's context, whose theme it wears
                fu.ApplyCurrentTheme();
            }
            // Size the custom ghost to the SOURCE ROW's width, not to its own text: measure with that width available, then
            // arrange AT it - a stretching template fills the row (matching what it replaces) instead of shrinking to ~50px.
            var rowWidth = (source as IUIComponent)?.RenderSize.Width ?? 0;
            var measurable = (IMeasurableComponent)root;
            measurable.Measure(new Size<double>(rowWidth > 0 ? rowWidth : 4096, double.PositiveInfinity));
            var arrangeWidth = rowWidth > 0 ? rowWidth : measurable.DesiredSize.Width;
            measurable.Arrange(new Rect(new Size<double>(arrangeWidth, measurable.DesiredSize.Height)));
            return root;
        }
        catch
        {
            return null;   // a broken/failed template must not break the drag - fall back to snapshotting the element
        }
    }

    private void OnGhostPartReady(int index, ImageSource img)
    {
        if (!_dragging || _ghostParts == null || index >= _ghostParts.Length) return;
        if (img is BitmapSource bs)
        {
            _ghostParts[index] = (DragGhostPixels.ToPremultipliedBgra(bs), (int)bs.PixelWidth, (int)bs.PixelHeight);
        }
        if (--_ghostPending > 0) return;   // wait for every part

        ComposeGhost();
    }

    // The multi-drag count badge arrived (a snapshot of the theme's Badge).
    private void OnBadgeReady(ImageSource img)
    {
        ReleaseBadge();
        if (!_dragging) return;
        if (img is BitmapSource bs)
            _badgePart = (DragGhostPixels.ToPremultipliedBgra(bs), (int)bs.PixelWidth, (int)bs.PixelHeight);
        if (--_ghostPending > 0) return;
        ComposeGhost();
    }

    // All parts in: stack the body, then drop the count badge onto its top-right corner (canvas expands so the badge
    // sits at the corner, not over the content).
    private void ComposeGhost()
    {
        var parts = _ghostParts.Where(p => p.bgra != null).ToList();
        if (parts.Count > 0)
        {
            var body = parts.Count == 1 ? parts[0] : DragGhostPixels.StackVertical(parts, 4);
            var (fb, fw, fh) = _badgePart.bgra != null ? DragGhostPixels.WithCornerBadge(body, _badgePart) : body;
            _ghostBgra = fb;
            _ghostW = fw;
            _ghostH = fh;
        }

        PresentGhost();
    }

    // The picture is ready: shown under the pointer, or handed with the gesture to the OS.
    private void PresentGhost()
    {
        // External-capable source: the bake was the last thing we owed the gesture - hand it, ghost and all, to the OS.
        // (A failed bake is not fatal there; the drag just runs with the platform's plain cursor.)
        if (_externalCapable)
        {
            StartNativeDrag();
            return;
        }
        if (_ghostBgra == null) return;
        ShowOrMoveGhost();
    }

    // The theme's Badge with the count - snapshotted like any other ghost part, so the text is crisp. Themed through the
    // source, so a drag out of a differently themed region carries that region's badge.
    private IUIComponent BuildCountBadge(int count)
    {
        try
        {
            var badge = new Badge { Count = count };
            badge.InheritanceParent = _source as AdamantiumComponent;
            badge.ApplyCurrentTheme();
            _badge = badge;
            var m = (IMeasurableComponent)badge;
            m.Measure(new Size<double>(4096, 4096));
            m.Arrange(new Rect(m.DesiredSize));
            return badge;
        }
        catch { return null; }
    }

    // The elements the ghost pictures: the whole selection when the source is inside a multi-select ListBox with more than
    // one item selected (the selected containers, in list order), otherwise just the pressed source.
    private IReadOnlyList<IUIComponent> GetGhostElements(IInputComponent source)
    {
        if (source is IUIComponent visual &&
            visual.GetVisualAncestors().OfType<ListBox>().FirstOrDefault() is { SelectionMode: SelectionMode.Multiple or SelectionMode.Extended } lb &&
            lb.SelectedItems is { Count: > 1 } selected)
        {
            var containers = new List<IUIComponent>();
            for (int i = 0; i < lb.Items.Count; i++)
            {
                if (selected.Contains(lb.Items[i]) && lb.ItemContainerGenerator.ContainerFromIndex(i) is { } c) containers.Add(c);
            }
            if (containers.Count > 1) return containers;
        }
        return [(IUIComponent)source];
    }

    // Capture yanked away mid-drag (a screenshot overlay, Alt-Tab, another control grabbing it) - cancel cleanly so the
    // ghost never hangs and the source isn't left half-dragged. No drop; the source's DragCompleted still runs with None.
    // A source that lets the pointer go as it is released - a button - is dropping what it carries, not losing it.
    private void OnLostCapture(object sender, PointerEventArgs e)
    {
        if (!_releasing)
        {
            CancelDrag();
        }
    }

    private void OnPreviewUp(object sender, PointerReleasedEventArgs e)
    {
        if (e.ChangedButton == MouseButtons.Left && ReferenceEquals(e.Pointer, DragPointer))
        {
            _releasing = true;
        }
    }

    // Abort the drag with NO drop - Esc, or capture yanked away (a screenshot overlay, Alt-Tab, another control grabbing
    // it). The source's DragCompleted still runs with None so it can undo any provisional state; then everything resets.
    private void CancelDrag()
    {
        if (!_dragging) return;
        HideGhost();
        RunDragCompleted(_source, new DragDropEventArgs(_data, _source, default) { Effects = DragDropEffects.None });
        Detach(_source);
        Reset();
    }

    private void ShowOrMoveGhost()
    {
        if (_ghostBgra == null) return;
        var (x, y) = GhostCorner(_ghostShown ? _presentedScale : _ghostBakeScale);
        if (_ghostShown)
        {
            Ghost?.Move(x, y);                                  // same monitor -> cheap reposition; a DPI crossing re-scales via OnGhostDpiChanged
            return;
        }
        // First show: the bitmap is already baked at the source-monitor scale, so present it as-is. The window is now created
        // on the cursor's monitor; if that isn't the bake monitor (a fast cross before the snapshot baked), correct it once.
        if (Ghost is not { } ghost) return;
        // The ghost is the application's, shared by every context's drag: heard only while this drag shows it.
        ghost.DpiChanged += OnGhostDpiChanged;
        ghost.Show(_ghostBgra, _ghostW, _ghostH, x, y);
        _ghostShown = true;
        _presentedScale = _ghostBakeScale;
        OnGhostDpiChanged(Ghost?.Dpi ?? 96);
    }

    private void HideGhost() => Ghost?.Hide();

    // Re-scale the ghost the instant it crosses onto a monitor of a different DPI (driven by IDragGhost.DpiChanged, event-based
    // - no per-frame polling). Re-uploads the resampled bitmap at the current cursor so the ghost keeps its physical size.
    private (int X, int Y) GhostCorner(double scale)
    {
        var s = PointerOnScreen();
        if (_grabPoint is { } grab)
        {
            return ((int)Math.Round(s.X - grab.X * scale), (int)Math.Round(s.Y - grab.Y * scale));
        }

        return ((int)s.X + DragDropOptions.GhostCursorOffset, (int)s.Y + DragDropOptions.GhostCursorOffset);
    }

    private void OnGhostDpiChanged(uint dpi)
    {
        if (!_ghostShown || _ghostBgra == null) return;
        var scale = dpi / 96.0;
        if (Math.Abs(scale - _presentedScale) < 0.001) return;
        var (x, y) = GhostCorner(scale);
        var (bgra, w, h) = ScaleGhost(scale);
        Ghost?.Show(bgra, w, h, x, y);
        _presentedScale = scale;
    }

    // The baked ghost bitmap re-scaled from its bake DPI to a target monitor scale (unchanged when they match).
    private (byte[] bgra, int w, int h) ScaleGhost(double scale)
    {
        if (_ghostBakeScale <= 0 || Math.Abs(scale - _ghostBakeScale) < 0.001) return (_ghostBgra, _ghostW, _ghostH);
        int w = Math.Max(1, (int)Math.Round(_ghostW * scale / _ghostBakeScale));
        int h = Math.Max(1, (int)Math.Round(_ghostH * scale / _ghostBakeScale));
        return (DragGhostPixels.Resample(_ghostBgra, _ghostW, _ghostH, w, h), w, h);
    }

    private void OnUp(object sender, PointerReleasedEventArgs e)
    {
        if (e.ChangedButton != MouseButtons.Left || !ReferenceEquals(e.Pointer, DragPointer)) return;

        var wasDragging = _dragging;
        // Unsubscribe BEFORE Reset releases capture - releasing raises PointerCaptureLost, and we must not re-enter OnLostCapture.
        Detach(_source);
        if (wasDragging) CompleteDrop();
        Reset();
    }

    // Drop every per-drag pointer subscription off the source (move / up / lost-capture).
    private void Detach(IInputComponent source)
    {
        if (source == null) return;
        source.RemoveHandler(PointerEvents.PointerMovedEvent, MoveHandler);
        source.RemoveHandler(PointerEvents.PointerReleasedEvent, UpHandler);
        source.RemoveHandler(PointerEvents.PreviewPointerReleasedEvent, PreviewUpHandler);
        source.RemoveHandler(PointerEvents.PointerCaptureLostEvent, LostCaptureHandler);
        _sourceRoot?.RemoveHandler(PointerEvents.PointerMovedEvent, ArmedMoveHandler);
        _sourceRoot = null;
    }

    private void CompleteDrop()
    {
        HideGhost();

        // Decide the effect FRESH at release: over a target, its DragOver is asked once more with the live Ctrl (Copy, else
        // Move), so a target that takes only copies narrows a Move to Copy and the source keeps what it carried; None with
        // no target (incl. a drop-disabled panel, which isn't an AllowDrop target). Using the live Ctrl here - not the last
        // DragOver's cached value - is what makes Move actually remove from the source.
        var target = HitTestDropTarget(out var positionInTarget);
        var effects = target != null && _dragEffects != DragDropEffects.None
            ? AskDragOver(target).Effects & _allowedEffects
            : DragDropEffects.None;
        var args = new DragDropEventArgs(_data, _source, positionInTarget)
        {
            Effects = effects,
            InsertIndex = _insertIndex,     // where the insertion line was; -1 if not over an items host
            InsertBefore = _insertBefore,   // the item after the caret (survives the source removal - use for a stable reorder)
            DropGroup = _insertGroup,       // the group of a grouped list it lands in
            DropTarget = _dropTarget,       // hybrid tree-drop: the hovered node
            Placement = _placement,         // before/after sibling, or into as a child (None for a flat list)
            OriginalSource = _hit,
        };

        // Order matters: the SOURCE removes (on Move) FIRST, then the TARGET adds. Dropping back into the SAME collection
        // then nets to a re-add (a no-op / reorder), not a delete - which the reverse order would cause (the target's add is
        // a no-op because the item is still there, then the source's remove would wipe it). This split is also what makes
        // cross-window / cross-VM Move work: the target can't touch a collection it doesn't own, so the source removes.
        RunDragCompleted(_source, args);   // source REMOVES on Move

        if (target != null && effects != DragDropEffects.None)
        {
            RaiseDragPair(target, args, DragDropEvents.PreviewDropEvent, DragDropEvents.DropEvent);   // controls first
            var drop = GetDropCommand((AdamantiumComponent)target);
            if (!args.Handled && drop != null && drop.CanExecute(args)) drop.Execute(args);   // target ADDS

            // The payload landed in ANOTHER of our windows: now that the gesture is over it is safe to give that window
            // focus, so the user carries on where their content went. Doing this DURING the drag would have cost the
            // capture the drag runs on - which is why mid-drag we only raise the z-order (UpdateWindowRaise).
            if (RootUnderPointer(DragScreenPoint) is IWindow dropWindow &&
                !ReferenceEquals(dropWindow, SourceWindow(_source as IUIComponent)))
            {
                dropWindow.Activate();
            }
        }
    }

    // The nearest AllowDrop ancestor of whatever is under the cursor, in WHICHEVER app window the cursor is over (level 2:
    // cross-window, same app - the ghost is a topmost window so the drop can land in another of our windows or the same
    // one). Screen-coordinate hit-test: find the window under the cursor, then hit-test its tree. HitTest ignores capture,
    // so it finds the real element even though the source holds mouse capture during the drag.
    private IUIComponent HitTestDropTarget(out Vector2<double> positionInTarget)
    {
        positionInTarget = default;
        var screen = DragScreenPoint;
        if (RootUnderPointer(screen) is not { } root) return null;

        var pointInRoot = root.PointToClient(screen);   // physical screen -> logical client coords (DPI-scaled)
        _hit = root.HitTest(pointInRoot) as IUIComponent;   // the routed Drop reports it as OriginalSource
        var target = TargetOf(_hit);
        if (target != null)
        {
            positionInTarget = DragPointer.GetPosition((IInputComponent)target);
        }

        return target;
    }

    /// <summary>A desktop point in the drag SOURCE's own coordinates - what every drag event carries, so the one that
    /// starts the gesture carries it too. A source with no window above it (a drag started programmatically on a
    /// detached control) has no client space for the point to be in, and says so with the origin rather than passing a
    /// desktop point off as a local one - which is what this used to do, and what only looked right at 100%.</summary>
    private Vector2<double> SourceClientPoint(PixelPoint screen)
    {
        if (_source is not IUIComponent source) return default;

        for (IUIComponent node = source; node != null; node = node.VisualParent)
        {
            if (node is IRootVisualComponent) return source.PointToClient(screen);
        }

        return default;
    }

    // The app window the physical-screen cursor is over, by the OS's own z-order: only the platform knows which window
    // is actually on top. Walking our own collection cannot - it would target whichever window comes first in the list
    // when two overlap, and would claim a hit even when ANOTHER application's window covers ours. The drag ghost is
    // click-through, so the OS never reports it. Falls back to client-bounds containment where no platform answers.
    private IWindow WindowUnderCursor(PixelPoint screen)
    {
        var app = UIApplication.Current;
        if (app == null) return null;

        // A gesture made inside the application is over the application's own windows only: the one of them the desktop
        // shows on top there, else the one the gesture says it is over. Another application's window over that spot
        // does not take the drop.
        if (Mouse.Platform?.Window is { } over)
        {
            if (Platform?.WindowFromScreenPoint(screen) is { } top && top != IntPtr.Zero &&
                app.Windows.FirstOrDefault(w => w.Handle == top) is { } ours)
            {
                return ours;
            }

            return Holds(over, screen) ? over : app.Windows.FirstOrDefault(w => !ReferenceEquals(w, over) && Holds(w, screen));
        }

        if (Platform?.WindowFromScreenPoint(screen) is { } handle && handle != IntPtr.Zero)
        {
            foreach (var w in app.Windows)
            {
                if (w.Handle == handle) return w;
            }
            return null;   // the window on top there belongs to someone else
        }

        foreach (var w in app.Windows)
        {
            if (Holds(w, screen)) return w;
        }
        return null;
    }

    private static bool Holds(IRootVisualComponent window, PixelPoint screen)
    {
        var client = window.PointToClient(screen);
        return client.X >= 0 && client.Y >= 0 && client.X <= window.ClientWidth && client.Y <= window.ClientHeight;
    }

    private void Reset()
    {
        if (_dragging && ReferenceEquals(DragPointer.Captured, _source)) DragPointer.Capture(null);
        _pointer = null;
        if (CursorState.Of(_source) is { } cursorState) cursorState.Override = null;   // restore normal per-element cursors
        ResetDropFeedback();
        _allowedEffects = DragDropEffects.Copy | DragDropEffects.Move;   // the gesture default; DoDragDrop sets its own
        _externalCapable = false;
        _carriedOn = false;
        _sourceCompleted = false;
        _source = null;
        _data = null;
        _dragging = false;
        _releasing = false;
        _grabPoint = null;
        _liftedList = null;
        _lifted = null;
        _intoItsOwnOrder = false;
        _ghostBgra = null;
        if (_ghostShown) _ghost.DpiChanged -= OnGhostDpiChanged;
        _ghostShown = false;
        _ghost = null;
        _presentedScale = _ghostBakeScale;   // next drag re-bakes _ghostBakeScale; keep them in step so first show doesn't resample
        _ghostParts = null;
        _ghostPending = 0;
        _badgePart = default;
        ReleaseBadge();
    }

    // The badge borrowed the source as its inheritance parent only to be themed by it; the source keeps its inheritance
    // children, so the badge must be taken off it once its picture is taken, or every multi-item drag leaves one behind.
    private void ReleaseBadge()
    {
        if (_badge == null)
        {
            return;
        }

        _badge.InheritanceParent = null;
        _badge = null;
    }

    private IDataPackage ResolveData(AdamantiumComponent source) => AsPackage(GetDragData(source));

    private IDataPackage AsPackage(object data) => data as IDataPackage ?? new DataPackage(data);
}
