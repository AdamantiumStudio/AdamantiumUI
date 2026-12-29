using System;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using static Adamantium.UI.Core.Input.DragDrop;

namespace Adamantium.UI.Input;

// Drag-drop with other applications: native drops enter the in-app path as an IDataPackage, and sources with
// DragDrop.AllowExternalDrag="True" use the platform drag loop. Native callbacks post their work to the UI loop thread and answer with the last settled effect, so the OS drag loop
// never blocks on ours.
public sealed partial class DragSession : INativeDropSink
{
    private INativeDragDrop _native;
    private bool _nativeResolved;

    // Source side: this gesture goes to the OS (AllowExternalDrag); once carried on, another loop runs it - the OS's,
    // or that of the window the scene is shown in - and says how it ended.
    private bool _externalCapable;
    private NativeDragOffer _offer;   // what the OS has lifted and may begin to carry; its press may be gone by then
    private bool _carriedOn;
    private bool _sourceCompleted;   // the source's DragCompleted already ran (the drop landed on one of OUR roots)

    // Target side: a drag of another loop - the OS's, or another instance's of this process - is over one of our roots.
    // Written by that loop's thread, read by ours.
    private bool _externalActive;
    private IRootVisualComponent _externalRoot;
    private IDataPackage _externalData;
    private ExternalDragOrigin _externalOrigin;
    // The drag point PACKED into one 64-bit slot (screen X in the high half, Y in the low): written by the platform
    // thread, read by the loop thread, and a Vector2 written field by field could be read half-updated.
    private long _externalPointPacked;
    private InputModifiers _externalModifiers;
    private DragDropEffects _externalAllowed;
    private DragDropEffects _externalEffect;
    private bool _externalUpdatePending;

    /// <summary>The OS drag-drop bridge, or null on a platform/configuration without one (in-app drag-drop is then
    /// entirely unaffected). Resolved once, lazily - the container is only complete after the app has started.</summary>
    private INativeDragDrop Native
    {
        get
        {
            if (_nativeResolved) return _native;
            var container = UIApplication.Current?.Container;
            if (container == null) return null;   // too early - try again later
            _nativeResolved = true;
            if (container.IsRegistered<INativeDragDrop>()) _native = container.Resolve<INativeDragDrop>();
            return _native;
        }
    }

    /// <summary>The platform service, for the queries only the OS can answer during a drag (which window is on top at a
    /// given point). Null before the app is up, or where the platform has no answer - callers fall back.</summary>
    private Platforms.IApplicationPlatform Platform
    {
        get
        {
            if (_platformResolved) return _platform;
            var container = UIApplication.Current?.Container;
            if (container == null) return null;
            _platformResolved = true;
            if (container.IsRegistered<Platforms.IApplicationPlatform>()) _platform = container.Resolve<Platforms.IApplicationPlatform>();
            return _platform;
        }
    }

    private Platforms.IApplicationPlatform _platform;
    private bool _platformResolved;

    /// <summary>True while ANY drag is in flight - ours or the OS's. Guards a second gesture and keeps the drag-only
    /// timers (spring-load, auto-scroll) alive for an external drag too.</summary>
    private bool IsDragActive => _dragging || _externalActive;

    public bool IsDragging => _dragging;

    /// <summary>The drag point in PHYSICAL screen coordinates. During an OS-driven drag it is the point the platform
    /// reported (authoritative, and the one the device position was published from), otherwise where the pointer
    /// carrying the drag is - the mouse, a finger or a pen.</summary>
    private PixelPoint DragScreenPoint => _externalActive ? ExternalPoint : PointerOnScreen();

    /// <summary>The drag's pointer as the source's root places it: the desktop for a window; the root's own points for one
    /// that keeps its drags, as the scene's overlay - where the desktop's mouse is says nothing of its plates.</summary>
    private PixelPoint PointerOnScreen() => _source?.RootVisual is { KeepsDrags: true } root and IInputComponent input
        ? root.PointToScreen(DragPointer.GetPosition(input))
        : DragPointer.GetScreenPosition();

    private PixelPoint ExternalPoint
    {
        get
        {
            var packed = System.Threading.Volatile.Read(ref _externalPointPacked);
            return new PixelPoint((int)(packed >> 32), (int)packed);
        }
        set => System.Threading.Volatile.Write(ref _externalPointPacked, ((long)(int)value.X << 32) | (uint)(int)value.Y);
    }

    /// <summary>The root the drag is over: the window the platform names for an OS drag (exact even with overlapping
    /// windows); for ours, the source's root when it keeps its drags, else the window found by screen coordinates.
    /// </summary>
    private IRootVisualComponent RootUnderPointer(PixelPoint screen)
    {
        if (_externalActive) return _externalRoot;
        if (_source?.RootVisual is { KeepsDrags: true } root) return Holds(root, screen) ? root : null;
        return WindowUnderCursor(screen);
    }

    // ------------------------------------------------------------------ drop-in: native drop target per window

    /// <summary>Make <paramref name="window"/> accept drops from other applications. Called once by the platform window
    /// worker as the native window comes up (on the thread that owns it); a no-op where there is no OS bridge.</summary>
    public void AcceptNativeDrops(IWindow window) => Native?.RegisterDropTarget(window, this);

    /// <summary>Drop the native drop target as the window closes (before its native handle is destroyed).</summary>
    public void RefuseNativeDrops(IWindow window) => Native?.UnregisterDropTarget(window);

    DragDropEffects INativeDropSink.DragEnter(IWindow window, IDataPackage data, PixelPoint screenPoint,
        InputModifiers modifiers, DragDropEffects allowed) =>
        ExternalDragOver(ExternalDragOrigin.AnotherApplication, window, data, screenPoint, modifiers, allowed);

    DragDropEffects INativeDropSink.DragOver(IWindow window, PixelPoint screenPoint, InputModifiers modifiers,
        DragDropEffects allowed) =>
        ExternalDragOver(ExternalDragOrigin.AnotherApplication, window, _externalData, screenPoint, modifiers, allowed);

    void INativeDropSink.DragLeave(IWindow window) => ExternalDragLeave(window);

    DragDropEffects INativeDropSink.Drop(IWindow window, IDataPackage data, PixelPoint screenPoint,
        InputModifiers modifiers, DragDropEffects allowed) =>
        ExternalDrop(ExternalDragOrigin.AnotherApplication, window, data, screenPoint, modifiers, allowed);

    public DragDropEffects DragOver(IRootVisualComponent root, IDataPackage data, PixelPoint point,
        DragDropEffects offered) =>
        ExternalDragOver(ExternalDragOrigin.ThisProcess, root, data, point, InputModifiers.None, offered);

    public void DragLeave(IRootVisualComponent root) => ExternalDragLeave(root);

    public DragDropEffects Drop(IRootVisualComponent root, IDataPackage data, PixelPoint point,
        DragDropEffects offered) =>
        ExternalDrop(ExternalDragOrigin.ThisProcess, root, data, point, InputModifiers.None, offered);

    // From another loop's thread, record the state and schedule ONE update - a move storm collapses into a single pass,
    // since drag-over is idempotent state, not a stream of events. The answer is the last effect the engine settled on.
    private DragDropEffects ExternalDragOver(ExternalDragOrigin origin, IRootVisualComponent root, IDataPackage data,
        PixelPoint screenPoint, InputModifiers modifiers, DragDropEffects allowed)
    {
        if (CarriesItself) return DragDropEffects.None;

        RememberExternal(origin, root, data, screenPoint, modifiers, allowed);
        _externalActive = true;

        // The OS drags on the trees' own thread: there is nothing to wait for, and the answer is of this very point.
        if (root.UIContext?.Dispatcher.IsLoopThread == true)
        {
            AnswerNow();
        }
        else if (!_externalUpdatePending)
        {
            _externalUpdatePending = true;
            Post(root, RunExternalUpdate);
        }
        return _externalEffect;
    }

    // A drag on our own loop, in another hand of the user's: one at a time.
    private bool CarriesItself => _dragging && !_carriedOn;

    private void RememberExternal(ExternalDragOrigin origin, IRootVisualComponent root, IDataPackage data,
        PixelPoint screenPoint, InputModifiers modifiers, DragDropEffects allowed)
    {
        _externalOrigin = origin;
        _externalRoot = root;
        _externalData = data;
        ExternalPoint = screenPoint;
        _externalModifiers = modifiers;
        _externalAllowed = allowed;
    }

    // Within a call of the OS's, which an exception of the target's own code must not leave through.
    private void AnswerNow()
    {
        try
        {
            RunExternalUpdate();
        }
        catch (Exception e)
        {
            _externalEffect = DragDropEffects.None;
            Serilog.Log.Logger.Error(e, "What a drag is over failed to say whether it takes it");
        }
    }

    private void ExternalDragLeave(IRootVisualComponent root)
    {
        // Already over another root of ours.
        if (_externalRoot != null && !ReferenceEquals(root, _externalRoot))
            return;

        _externalActive = false;
        _externalEffect = DragDropEffects.None;
        Post(root, ClearAfterLeave);
    }

    // Unless it has come over another window since, or is one a drag of ours was not to be disturbed by.
    private void ClearAfterLeave()
    {
        if (!_externalActive && !CarriesItself)
            ClearExternalFeedback();
    }

    // Platform thread. The drop is delivered on the loop thread a frame later; what we answer here is what the SOURCE
    // application is told happened - and it is the last DragOver's effect, which by release time names the real target.
    private DragDropEffects ExternalDrop(ExternalDragOrigin origin, IRootVisualComponent root, IDataPackage data,
        PixelPoint screenPoint, InputModifiers modifiers, DragDropEffects allowed)
    {
        if (CarriesItself) return DragDropEffects.None;

        var effect = _externalEffect;
        Post(root, () =>
        {
            // Another drag may have come over a window since.
            RememberExternal(origin, root, data, screenPoint, modifiers, allowed);
            CompleteExternalDrop();
        });
        return effect;
    }

    // Loop thread. Publish the platform's drag point onto the mouse device (no move message reaches us while another
    // app owns the pointer, so every GetPosition in the drop machinery would otherwise read a stale point), then run
    // the ONE shared drag-over pass.
    private void RunExternalUpdate()
    {
        _externalUpdatePending = false;
        if (!_externalActive || _externalRoot == null) return;
        _data = _externalData;
        if (_externalRoot is IInputComponent window)
            window.UIContext.Pointers.SetExternalMousePosition(window, ExternalPoint);
        UpdateDragOver();
    }

    // Loop thread. Re-target at the release point (so the drop is decided on fresh state, not on the last posted move),
    // then deliver: on OUR OWN native drag the source removes FIRST and the target adds after - the same order the
    // in-app path uses, which is what makes a drop back into the origin collection a reorder instead of a delete.
    private void CompleteExternalDrop()
    {
        _externalActive = true;   // the leave that follows a drop must not pre-empt this pass
        RunExternalUpdate();

        var effects = _dragEffects;
        var target = _currentTarget;
        var at = target != null ? DragPointer.GetPosition((IInputComponent)target) : default;
        var args = new DragDropEventArgs(_data, DraggedFrom, at)
        {
            Effects = effects,
            InsertIndex = _insertIndex,
            InsertBefore = _insertBefore,
            DropGroup = _insertGroup,
            DropTarget = _dropTarget,
            Placement = _placement,
            OriginalSource = _hit,
        };

        if (_carriedOn && _source != null && effects != DragDropEffects.None)
        {
            RunDragCompleted(_source, args);
            _sourceCompleted = true;
        }

        if (target != null && effects != DragDropEffects.None)
        {
            RaiseDragPair(target, args, DragDropEvents.PreviewDropEvent, DragDropEvents.DropEvent);
            var drop = GetDropCommand((AdamantiumComponent)target);
            if (!args.Handled && drop != null && drop.CanExecute(args)) drop.Execute(args);
        }

        ClearExternalFeedback();
    }

    // Loop thread. The OS drag left our windows (or ended): drop every bit of drop feedback, but keep the SOURCE
    // session alive when our own native drag is still running - it ends on its own completion callback.
    private void ClearExternalFeedback()
    {
        _externalActive = false;
        // The target hears the leave on the root's pointer, so the root is forgotten after.
        ResetDropFeedback();
        _externalRoot = null;
        _externalData = null;
        _externalEffect = DragDropEffects.None;
        if (!_carriedOn) _data = null;
    }

    /// <summary>Everything the drag-over pass lit up: the hovered target's highlight, the insertion cue, the dwell and
    /// auto-scroll timers. Shared by both resets - an in-app drag ending and an OS drag leaving clear the same things.</summary>
    private void ResetDropFeedback()
    {
        _dragEffects = DragDropEffects.None;
        if (_currentTarget != null)
        {
            // The drag ended or left - the target hears about it, so a control that lit up on DragEnter can put itself out.
            Leave(_currentTarget);
        }
        _currentTarget = null;
        _hit = null;
        _springTimer?.Stop();
        _springTarget = null;
        _raiseTimer?.Stop();
        _raiseCandidate = null;
        StopAutoScroll();
        ClearIndicator();
    }

    // The default effect for an OS-driven drag: the platform's own modifier convention (Ctrl = copy, Shift = move,
    // both = link), narrowed to what the SOURCE allows. With no modifier held, a payload from ANOTHER app defaults to
    // Copy - answering Move would tell that app to delete the user's original - while our own drag keeps the in-app
    // Move default. A target's DragOverCommand can still downgrade any of this to None.
    private DragDropEffects ExternalDefaultEffects()
    {
        var control = (_externalModifiers & (InputModifiers.LeftControl | InputModifiers.RightControl)) != 0;
        var shift = (_externalModifiers & (InputModifiers.LeftShift | InputModifiers.RightShift)) != 0;
        var wanted = control && shift ? DragDropEffects.Link
            : control ? DragDropEffects.Copy
            : shift ? DragDropEffects.Move
            : _carriedOn || _externalOrigin == ExternalDragOrigin.ThisProcess ? DragDropEffects.Move : DragDropEffects.Copy;

        // Our OWN native drag also honors what its source allowed; a drag from another app is bounded only by that app.
        if (_carriedOn) wanted = Narrow(wanted);
        if ((wanted & _externalAllowed) != 0) return wanted;
        if ((_externalAllowed & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
        if ((_externalAllowed & DragDropEffects.Move) != 0) return DragDropEffects.Move;
        if ((_externalAllowed & DragDropEffects.Link) != 0) return DragDropEffects.Link;
        return DragDropEffects.None;
    }

    // ------------------------------------------------------------------ drag-out: our gesture handed to the OS

    public bool TryOfferToSystem(IWindow window, out NativeDragOffer offer)
    {
        offer = null;
        if (IsDragActive || _source is not AdamantiumComponent source || !GetAllowExternalDrag(source) ||
            DragPointer.Properties.Buttons == MouseButtons.None ||
            !ReferenceEquals(SourceWindow(_source as IUIComponent), window))
        {
            return false;
        }

        TakeBack(_offer);
        var data = ResolveCarried(null, out _);
        offer = new NativeDragOffer(_source, data, _allowedEffects);
        _offer = offer;
        // Now, not as the drag begins: the OS wants all of what it carries as it lifts it.
        TellStarted(data);
        return true;
    }

    public bool HandToSystem(NativeDragOffer offer)
    {
        if (IsDragActive || !ReferenceEquals(_offer, offer)) return false;

        // The OS may have called the press off already, to carry the source itself.
        Detach(_source);
        _source = null;
        _pointer = null;
        _offer = null;
        if (!Arm(offer.Source, offer.AllowedEffects))
        {
            TellNotCarried(offer);
            return false;
        }

        _dragging = true;
        _data = offer.Data;
        _externalCapable = true;
        StartNativeDrag();
        return _carriedOn;
    }

    public void TakeBack(NativeDragOffer offer)
    {
        if (offer == null || !ReferenceEquals(_offer, offer)) return;

        _offer = null;
        TellNotCarried(offer);
    }

    private void TellNotCarried(NativeDragOffer offer) => RunDragCompleted(offer.Source,
        new DragDropEventArgs(offer.Data, offer.Source, default) { Effects = DragDropEffects.None });

    // What the OS has lifted is its to carry. A mouse that moves on with such a source is taken by it in a moment; a
    // finger that does not hold still first is not.
    private bool WaitsForSystem() => _offer != null ||
                                     Native is { IsAvailable: true, BeginsDrags: true } &&
                                     DragPointer.Type == PointerType.Mouse &&
                                     GetAllowExternalDrag((AdamantiumComponent)_source) &&
                                     _source.RootVisual is not { KeepsDrags: true };

    /// <summary>Hand the started gesture to the platform drag loop, ghost and all. Called once the snapshot has baked -
    /// the last thing our own loop owed this drag.</summary>
    private void StartNativeDrag()
    {
        var source = _source;
        if (!_dragging || source == null) return;

        // Unhook BEFORE releasing the capture: the release raises PointerCaptureLost, which would cancel the very drag we
        // are handing over. From here the OS owns the pointer.
        Detach(source);
        if (ReferenceEquals(DragPointer.Captured, source)) DragPointer.Capture(null);
        _pointer = null;   // the OS's drag moves the mouse, whatever pressed: a finger is gone by now

        // ptOffset (0,0): the cursor sits at the image's top-left, so the ghost trails down-right of it - the same
        // relationship our own floating ghost has.
        var ghost = new DragGhostImage(_ghostBgra, _ghostW, _ghostH, 0, 0);
        _carriedOn = true;
        var external = GetAllowExternalDrag((AdamantiumComponent)source);
        if (Native?.BeginDrag(SourceWindow(source as IUIComponent), _data, _allowedEffects, ghost, OnCarriedOnCompleted, external) == true) return;

        _carriedOn = false;
        CancelDrag();   // the platform refused to start - end the gesture cleanly instead of leaving it half-armed
    }

    // Loop thread, posted when the loop that carried the drag on ends it: the OS's, or the window's the scene is shown in.
    // The effect is what that loop's target did - for another application, the only word on a copy or a move.
    private void OnCarriedOnCompleted(DragDropEffects effects)
    {
        _carriedOn = false;
        if (!_sourceCompleted && _source != null)
        {
            RunDragCompleted(_source, new DragDropEventArgs(_data, _source, default) { Effects = effects });
        }
        Reset();
    }

    private static void RunDragCompleted(IInputComponent source, DragDropEventArgs args)
    {
        if (source is IObservableComponent observable)
        {
            args.RoutedEvent = DragDropEvents.DragCompletedEvent;
            observable.RaiseEvent(args);
            var handled = args.Handled;
            // The same args go on to the target's drop.
            args.Handled = false;
            if (handled)
            {
                return;
            }
        }

        var completed = GetDragCompletedCommand((AdamantiumComponent)source);
        if (completed != null && completed.CanExecute(args)) completed.Execute(args);
    }

    private IWindow SourceWindow(IUIComponent source)
    {
        for (var node = source; node != null; node = node.VisualParent)
        {
            if (node is IWindow window) return window;
        }
        return UIApplication.Current?.ActiveWindow;
    }

    /// <summary>Runs work on the thread of <paramref name="root"/>'s trees. Another loop's drag calls use it to get off
    /// their own thread before touching the trees.</summary>
    private static void Post(IRootVisualComponent root, Action action) => root.UIContext?.Dispatcher.Post(action);
}
