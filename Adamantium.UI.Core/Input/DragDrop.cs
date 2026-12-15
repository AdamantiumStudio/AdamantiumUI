using System.Collections.Generic;
using System.Linq;
using Adamantium.Core.Commands;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Core.Input;

/// <summary>
/// Attached drag-drop: <c>AllowDrag</c> + <c>DragData</c> on a source, <c>AllowDrop</c> + <c>DropCommand</c> on a target;
/// the dragged element follows the cursor as an <see cref="IDragGhost"/>. The drag itself is its context's
/// (<see cref="IUIContext.Drag"/>).
/// </summary>
public static class DragDrop
{
    // ------------------------------------------------------------------ attached properties
    public static readonly AdamantiumProperty AllowDragProperty = AdamantiumProperty.RegisterAttached(
        "AllowDrag", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false, OnAllowDragChanged));

    public static readonly AdamantiumProperty DragDataProperty = AdamantiumProperty.RegisterAttached(
        "DragData", typeof(object), typeof(AdamantiumComponent), new PropertyMetadata(null));

    public static readonly AdamantiumProperty AllowDropProperty = AdamantiumProperty.RegisterAttached(
        "AllowDrop", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false));

    public static readonly AdamantiumProperty DropCommandProperty = AdamantiumProperty.RegisterAttached(
        "DropCommand", typeof(ICommand), typeof(AdamantiumComponent), new PropertyMetadata(null));

    /// <summary>How a list under a drag shows where the drop lands (<see cref="DropInsertionCue"/>): a real gap by
    /// default, the better cue where a panel can open one; a caret; or nothing, for a list that keeps an order of its own.</summary>
    public static readonly AdamantiumProperty InsertionCueProperty = AdamantiumProperty.RegisterAttached(
        "InsertionCue", typeof(DropInsertionCue), typeof(AdamantiumComponent), new PropertyMetadata(DropInsertionCue.Gap));

    /// <summary>Where a source's ghost stands against the cursor: beside it (default) or held where it was grabbed. A
    /// custom drag template is always beside it - it has no point that was grabbed.</summary>
    public static readonly AdamantiumProperty GhostAnchorProperty = AdamantiumProperty.RegisterAttached(
        "GhostAnchor", typeof(DragGhostAnchor), typeof(AdamantiumComponent), new PropertyMetadata(DragGhostAnchor.Cursor));

    // Live drag feedback (set by the engine as the cursor moves over a drag): IsDragOver is true on the AllowDrop target
    // currently under the cursor - drive a highlight off it with a trigger. DragOverCommand fires on that target every move
    // so a view-model can decide "can THIS payload land here right now" (and later adjust the cursor).
    public static readonly AdamantiumProperty IsDragOverProperty = AdamantiumProperty.RegisterAttached(
        "IsDragOver", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false));

    public static readonly AdamantiumProperty DragOverCommandProperty = AdamantiumProperty.RegisterAttached(
        "DragOverCommand", typeof(ICommand), typeof(AdamantiumComponent), new PropertyMetadata(null));

    /// <summary>Fires on the target a drag was over once it is over it no more: the drag moved off, was dropped or ended.
    /// A view-model that showed what a drop would do there takes it back.</summary>
    public static readonly AdamantiumProperty DragLeaveCommandProperty = AdamantiumProperty.RegisterAttached(
        "DragLeaveCommand", typeof(ICommand), typeof(AdamantiumComponent), new PropertyMetadata(null));

    // Source-side lifecycle. The target ADDS the item to its collection; the SOURCE removes it - on a Move only - from the
    // collection it came from. That split is the only thing that works cross-window / cross-view-model (the target can't
    // touch a collection it doesn't own). DragStarted lets the source record WHERE the item came from before any target
    // mutates its lists; DragCompleted fires at the end with the final Effects (None if dropped nowhere).
    public static readonly AdamantiumProperty DragStartedCommandProperty = AdamantiumProperty.RegisterAttached(
        "DragStartedCommand", typeof(ICommand), typeof(AdamantiumComponent), new PropertyMetadata(null));

    public static readonly AdamantiumProperty DragCompletedCommandProperty = AdamantiumProperty.RegisterAttached(
        "DragCompletedCommand", typeof(ICommand), typeof(AdamantiumComponent), new PropertyMetadata(null));

    // Auto-scroll speed (px/sec) while a drag dwells in a ScrollViewer's edge band. Set it on a ScrollViewer to tune how
    // fast that list auto-scrolls during a drop; the app-wide default is DragDropOptions.AutoScrollSpeed. Ramped by band depth.
    public static readonly AdamantiumProperty AutoScrollSpeedProperty = AdamantiumProperty.RegisterAttached(
        "AutoScrollSpeed", typeof(double), typeof(AdamantiumComponent), new PropertyMetadata(0.0));

    /// <summary>Unset (0) means "use the app-wide default" - read LIVE from DragDropOptions, so changing it later works.</summary>
    public static double GetAutoScrollSpeed(AdamantiumComponent e)
    {
        var value = e.GetValue<double>(AutoScrollSpeedProperty);
        return value > 0 ? value : DragDropOptions.AutoScrollSpeed;
    }
    public static void SetAutoScrollSpeed(AdamantiumComponent e, double value) => e.SetValue(AutoScrollSpeedProperty, value);

    // Drag-handle (the grip ≡): mark it INSIDE a source and only a press on it starts the drag - the rest of the row is
    // left free for selecting, clicking, editing in place. Declaring a handle is itself the switch: a source with none
    // drags by its whole body, exactly as every existing markup expects. One property, so there is no "marked the grip
    // but forgot the flag" state to debug.
    public static readonly AdamantiumProperty IsDragHandleProperty = AdamantiumProperty.RegisterAttached(
        "IsDragHandle", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false, OnIsDragHandleChanged));

    public static bool GetIsDragHandle(AdamantiumComponent e) => e.GetValue<bool>(IsDragHandleProperty);
    public static void SetIsDragHandle(AdamantiumComponent e, bool value) => e.SetValue(IsDragHandleProperty, value);

    public static bool GetAllowDrag(AdamantiumComponent e) => e.GetValue<bool>(AllowDragProperty);
    public static void SetAllowDrag(AdamantiumComponent e, bool value) => e.SetValue(AllowDragProperty, value);

    public static object GetDragData(AdamantiumComponent e) => e.GetValue(DragDataProperty);
    public static void SetDragData(AdamantiumComponent e, object value) => e.SetValue(DragDataProperty, value);

    public static bool GetAllowDrop(AdamantiumComponent e) => e.GetValue<bool>(AllowDropProperty);
    public static void SetAllowDrop(AdamantiumComponent e, bool value) => e.SetValue(AllowDropProperty, value);

    /// <summary>The drop target a drag over <paramref name="hit"/> is offered to: the nearest element at or above it that
    /// allows the drop. What a handler on an outer element asks to tell a drag over itself from one over a target inside
    /// it - an event's <c>OriginalSource</c> is what is under the pointer.</summary>
    public static IUIComponent TargetOf(IUIComponent hit)
    {
        for (var at = hit; at != null; at = at.VisualParent)
        {
            if (at is AdamantiumComponent component && GetAllowDrop(component)) return at;
        }

        return null;
    }

    public static DragGhostAnchor GetGhostAnchor(AdamantiumComponent e) => e.GetValue<DragGhostAnchor>(GhostAnchorProperty);
    public static void SetGhostAnchor(AdamantiumComponent e, DragGhostAnchor value) => e.SetValue(GhostAnchorProperty, value);
    public static DropInsertionCue GetInsertionCue(AdamantiumComponent e) => e.GetValue<DropInsertionCue>(InsertionCueProperty);
    public static void SetInsertionCue(AdamantiumComponent e, DropInsertionCue value) => e.SetValue(InsertionCueProperty, value);

    public static ICommand GetDropCommand(AdamantiumComponent e) => e.GetValue(DropCommandProperty) as ICommand;
    public static void SetDropCommand(AdamantiumComponent e, ICommand value) => e.SetValue(DropCommandProperty, value);

    public static bool GetIsDragOver(AdamantiumComponent e) => e.GetValue<bool>(IsDragOverProperty);
    public static void SetIsDragOver(AdamantiumComponent e, bool value) => e.SetValue(IsDragOverProperty, value);

    public static ICommand GetDragOverCommand(AdamantiumComponent e) => e.GetValue(DragOverCommandProperty) as ICommand;
    public static void SetDragOverCommand(AdamantiumComponent e, ICommand value) => e.SetValue(DragOverCommandProperty, value);

    public static ICommand GetDragLeaveCommand(AdamantiumComponent e) => e.GetValue(DragLeaveCommandProperty) as ICommand;
    public static void SetDragLeaveCommand(AdamantiumComponent e, ICommand value) => e.SetValue(DragLeaveCommandProperty, value);

    public static ICommand GetDragStartedCommand(AdamantiumComponent e) => e.GetValue(DragStartedCommandProperty) as ICommand;
    public static void SetDragStartedCommand(AdamantiumComponent e, ICommand value) => e.SetValue(DragStartedCommandProperty, value);

    public static ICommand GetDragCompletedCommand(AdamantiumComponent e) => e.GetValue(DragCompletedCommandProperty) as ICommand;
    public static void SetDragCompletedCommand(AdamantiumComponent e, ICommand value) => e.SetValue(DragCompletedCommandProperty, value);

    // Custom ghost: a DataTemplate to picture the drag with, bound to the payload (DragData). When set on a source, the
    // ghost is a snapshot of THIS built template instead of the dragged element(s) - e.g. a compact chip rather than a full
    // row. Unset = the default (a snapshot of the dragged element/selection).
    public static readonly AdamantiumProperty DragTemplateProperty = AdamantiumProperty.RegisterAttached(
        "DragTemplate", typeof(DataTemplate), typeof(AdamantiumComponent), new PropertyMetadata(null));

    public static DataTemplate GetDragTemplate(AdamantiumComponent e) => e.GetValue(DragTemplateProperty) as DataTemplate;
    public static void SetDragTemplate(AdamantiumComponent e, DataTemplate value) => e.SetValue(DragTemplateProperty, value);

    // Opt-in escalation to the OS: a source that declares this hands the WHOLE gesture
    // to the platform drag loop the moment it starts, so the payload can be dropped into other applications (and files
    // dragged out land in Explorer). Off by default - the in-app loop keeps the live CLR payload and costs no OLE.
    // The choice is made ONCE at the start of the gesture, never mid-drag.
    public static readonly AdamantiumProperty AllowExternalDragProperty = AdamantiumProperty.RegisterAttached(
        "AllowExternalDrag", typeof(bool), typeof(AdamantiumComponent), new PropertyMetadata(false));

    public static bool GetAllowExternalDrag(AdamantiumComponent e) => e.GetValue<bool>(AllowExternalDragProperty);
    public static void SetAllowExternalDrag(AdamantiumComponent e, bool value) => e.SetValue(AllowExternalDragProperty, value);

    private static void OnAllowDragChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not IInputComponent input) return;
        input.PreviewPointerPressed -= OnSourceDown;   // idempotent
        if (e.NewValue is true) input.PreviewPointerPressed += OnSourceDown;
        PressChanged(input);
    }

    /// <summary>What a press inside <paramref name="element"/> drags changed - a source or a grip came or went: the
    /// cursor under a pointer that stands still is shown again.</summary>
    public static void PressChanged(IUIComponent element) => CursorState.Of(element)?.ShowAgain();

    private static void OnIsDragHandleChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is IUIComponent element) PressChanged(element);
    }

    private static void OnSourceDown(object sender, PointerPressedEventArgs e)
    {
        if (sender is IInputComponent input) DragOf(input)?.Press(input, e);
    }

    /// <summary>The grips inside <paramref name="element"/> a drag has to start on, when it has any: a
    /// <see cref="IDragHandle"/> that is active - what a "drag only by the handle" switch turns off - or an element
    /// marked with <see cref="IsDragHandleProperty"/>.</summary>
    public static IEnumerable<IUIComponent> GetDragHandles(IUIComponent element)
    {
        // One walk with its own stack, not an iterator per element at every level: the cursor asks this on a move.
        var pending = new Stack<IUIComponent>(element.VisualChildren.Reverse());
        while (pending.Count > 0)
        {
            var child = pending.Pop();
            if (IsGrip(child))
            {
                yield return child;
            }

            foreach (var nested in child.VisualChildren.Reverse()) pending.Push(nested);
        }
    }

    /// <summary>Whether a press on <paramref name="element"/> starts a drag, as the drag of its context decides it.</summary>
    public static bool PressDrags(IUIComponent element) => DragOf(element) is { } drag && drag.PressDrags(element);

    /// <summary>Whether a press on <paramref name="element"/> inside <paramref name="source"/> is taken on the way by
    /// something that takes the focus - a button, a field - and so drags nothing.</summary>
    public static bool PressTakenOnTheWay(IUIComponent element, IUIComponent source)
    {
        for (var at = element; at != null && !ReferenceEquals(at, source); at = at.VisualParent)
        {
            if (TakesThePress(at))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool TakesThePress(IUIComponent element) => element is IInputComponent { Focusable: true };

    internal static bool IsGrip(IUIComponent element) =>
        element is IDragHandle { IsDragHandleActive: true } || element.GetValue<bool>(IsDragHandleProperty);

    // Esc cancels ANY in-progress drag. A class handler on every root's tunnelling PreviewKeyDown - a window's, the scene's
    // overlay's - catches it before a control consumes the key. Registered once.
    static DragDrop()
    {
        Keyboard.PreviewKeyDownEvent.RegisterClassHandler<IRootVisualComponent>(new KeyEventHandler(OnGlobalKeyDown));
    }

    /// <summary>A press on a row of a table whose rows the user drags: arms the row's drag.</summary>
    public static void PressRow(IInputComponent table, PointerPressedEventArgs e) => DragOf(table)?.PressRow(table, e);

    private static void OnGlobalKeyDown(object sender, KeyEventArgs e) =>
        DragOf(sender as IUIComponent)?.KeyDown(e);

    /// <summary>Starts a drag from code - for gestures the engine cannot recognize itself - from
    /// <paramref name="source"/>, as a press past the threshold would; release drops, Esc cancels.</summary>
    /// <returns>False when a drag of its context is already in flight, or the source is null or in no UI context.</returns>
    public static bool DoDragDrop(IInputComponent source, object data = null,
        DragDropEffects allowedEffects = DragDropEffects.Copy | DragDropEffects.Move) =>
        DragOf(source)?.Start(source, data, allowedEffects) == true;

    /// <summary>Make <paramref name="window"/> accept drops from other applications. Called once by the platform window
    /// worker as the native window comes up (on the thread that owns it); a no-op where there is no OS bridge.</summary>
    public static void RegisterNativeDropTarget(IWindow window) => DragOf(window)?.AcceptNativeDrops(window);

    /// <summary>Drop the native drop target as the window closes (before its native handle is destroyed).</summary>
    public static void UnregisterNativeDropTarget(IWindow window) => DragOf(window)?.RefuseNativeDrops(window);

    // The drag of the element's context; none for one in no context yet.
    private static IDragSession DragOf(IUIComponent element) => element?.UIContext?.Drag;
}
