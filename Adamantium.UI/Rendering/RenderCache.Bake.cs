using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering;

public partial class RenderCache
{
    private Matrix4x4F _projectionMatrix;

    // Frame-scoped world-transform memo. WorldTransform is O(depth) live and read many times per unit (ResolveScissor
    // walks every clip ancestor) -> O(depth^2) naive. Transforms are stable within a frame, so compose each ONCE here:
    // World(c) = LocalTransform * World(parent) => O(nodes)/frame. Render-path only; WorldTransform stays live for hit-test.
    private readonly Dictionary<IUIComponent, Matrix4x4F> _worldCache = new();

    // RECORDER-owned frozen layout (the authority, mutated on the update thread). The APPLIER never reads it - it folds
    // each packet's SnapDelta into its own replica (_applySnap), so the threads share no mutable map. Refreshed incrementally.
    private readonly Dictionary<IUIComponent, LayoutSnapshot> _snap = new();

    // APPLIER-owned replica, built ONLY from the deltas of packets it has consumed - what the draw pass actually reads.
    private readonly Dictionary<IUIComponent, LayoutSnapshot> _applySnap = new();

    private readonly List<IUIComponent> _releasedSnaps = [];
    private long _appliedReleases;
    private long _appliedDiscards;
    private long _appliedCompositorFrame;
    private long _releasesSeen;
    private long _liveReadReleasesSeen;

    // --- The recorder -> applier seam ---
    // DOUBLE-BUFFERED: the recorder fills one packet while the applier consumes another, so the loop no longer waits for
    // the GPU frame. Packets are DELTAS, so a queued one may never be DROPPED (a Partial carries only that frame's dirty
    // components) - the applier drains EVERY queued packet in order and draws ONCE, collapsing stale frames at the DRAW.
    private readonly ConcurrentQueue<RenderPacket> _published = new();   // recorded, awaiting the applier
    private readonly ConcurrentBag<RenderPacket> _spare = new();         // consumed, back for reuse
    private RenderPacket _packet;                                        // the one being recorded right now
    private int _changesPublished;
    private Matrix4x4F _publishedProjection;

    private readonly Dictionary<IUIComponent, float> _opacityChain = new();   // memo of OpacityChain, like _worldCache
    private readonly Dictionary<IUIComponent, int> _opacitySlotCache = new();   // memo of OpacitySlotOf, same lifetime
    private readonly Dictionary<IUIComponent, int> _fadeOwners = new();
    private readonly HashSet<IUIComponent> _drawnChains = [];

    // Set when a fade slot is handed out for the first time - the instances beneath it still carry the old index, so the
    // frame has to walk instead of patch. Cleared by the walk that acts on it.
    private bool _fadeSlotJustCreated;

    // --- Motion-node memos (the O(1)-scroll path) ---
    // NodeOf: the nearest IsRenderMotionNode ancestor (or null). RelWorld: the transform RELATIVE to that node (identity
    // AT the node) - what a node-local bake uses; the shader applies the node's table matrix on top. Cleared with _worldCache.
    private readonly Dictionary<IUIComponent, IUIComponent> _nodeCache = new();
    private readonly Dictionary<IUIComponent, Matrix4x4F> _relWorldCache = new();
    private readonly Dictionary<IUIComponent, int> _nodeRefreshed = new();   // node -> walk version its slot was refreshed
    // Per RECORDING walk: node -> "every drawn unit under it is in a node-aware batch (rect/ellipse with its slot)". A
    // moved node with ANY non-aware content (world-baked text, per-unit draws) can't take the slot-write fast path -> the
    // frame falls back to the full walk.
    private readonly Dictionary<Guid, bool> _nodeAllAware = new();

    // The units this op stream left OUT because they were entirely outside their clip. They have no op in it, so nothing
    // can re-point them into view: a frame that moves one back inside has to walk. Lives exactly as long as the stream.
    private readonly HashSet<Core.Graphics.IRenderUnit> _culledWhenRecorded = new();
    // The text this op stream draws by itself though its kind is batched: a run the glyph batch cannot pack, turned or
    // sheared against its node.
    private readonly HashSet<Core.Graphics.IRenderUnit> _textDrawnItself = new();
    private readonly HashSet<ControlGroup> _clonedWhenRecorded = new();
    // ...and which units cannot follow, so they are re-baked beside the node's slot write instead of refusing the frame.
    private readonly Dictionary<Guid, HashSet<IUIComponent>> _nodeStragglers = new();
    // APPLIER-owned: the moved nodes of the packets drained for THIS draw (it rewrites their table matrices, then clears).
    // The recorder must not read it - it takes the frame's moved nodes off RenderDirty into packet.MovedNodes.
    private readonly List<IUIComponent> _movedNodesBuf = new();
    // APPLIER-owned: this packet's movers whose change of PLACE the retained stream survives.
    private readonly HashSet<IUIComponent> _forgivenMoves = new();
    // ...and the subset whose change of SIZE it survives too - the ones with no clip under them to change shape.
    private readonly HashSet<IUIComponent> _forgivenResize = new();
    // The nodes whose matrices THIS frame rewrote - the replay re-points the per-unit draws under them.
    private readonly HashSet<IUIComponent> _movedNodeOwners = new();
    // Motion nodes that moved because a node ABOVE them did - they carry their own world, so they need writing too.
    private readonly List<IUIComponent> _nestedMovedNodes = new();
    // Motion nodes sitting inside an ORDINARY mover's subtree - their slots move with it, and nothing else writes them.
    private readonly List<IUIComponent> _movedNodesInSubtree = new();
    // APPLIER-owned: the ORDINARY movers of the packets drained for this draw (RefreshMovedComponents writes their
    // subtrees' slots, then clears). Filled only for movers the applier forgave.
    private readonly List<IUIComponent> _movedOwnersBuf = new();
    // ...those of them only resized where they stood, nothing clipped by them: what they hold is placed as before.
    private readonly HashSet<IUIComponent> _resizedInPlace = new();
    // The components THIS frame re-baked for a move - the replay re-points the per-unit draws among them.
    private readonly HashSet<IUIComponent> _movedOwners = new();
    private readonly List<IUIComponent> _movedSubtree = new();   // ...in visit order, so the re-bake is one flat pass
    private readonly HashSet<IUIComponent> _movedWithWhatTheyHold = new();   // ...those whose children were walked too
    // RECORDER-owned: the components that MOVED this frame - CaptureSnapshot re-freezes exactly their snapshot entries.
    private readonly List<IUIComponent> _movedBuf = new();
    private bool _snapFullCapture;   // adorner build only: re-capture the snapshot from the retained units

    // Frame-scoped clip memo. A unit's scissor = the intersection of every ClipToBounds ancestor's world-space viewport -
    // depends ONLY on the ancestor chain, so all units under one clipping ancestor share it (the old code re-walked per
    // unit). CumulativeClip(c) = (c clips ? c.worldRect : none) ∩ CumulativeClip(parent). Cleared each frame.
    private readonly Dictionary<IUIComponent, Rect?> _clipCache = new();

    // CPU pre-transform text batch aggregator. Lazy on the first Render with a device
    // (GPU-free test renders never batch). Frame-scoped state lives inside it.
    private TextBatchCollector _textBatch;

    /// <summary>How many recorded packets wait for the applier.</summary>
    internal int PublishedCount => _published.Count;

    /// <summary>How many of them show anything new.</summary>
    internal int ChangesPublished => Volatile.Read(ref _changesPublished);

    /// <summary>Builds units from a FLAT list of components (the adorner stage), not a tree walk. Components cache by
    /// RenderId as in the tree build; units of components no longer in the list are disposed. For overlays outside the
    /// content tree.</summary>
    // readOnly: emit each component's commands via RenderReadOnly (no IsGeometryValid touch / no RenderDirty mark) instead
    // of Render() - for snapshotting a LIVE, already-valid subtree through this parallel cache without disturbing the
    // window (whose loop a mark would wake into a concurrent, hanging render). Adorners (the default) pass false.
    public void BuildFromComponents(IReadOnlyList<IUIComponent> components, Matrix4x4F projectionMatrix, bool readOnly = false)
    {
        // Overlays never run ApplyFrame, so late glyphs are adopted here.
        AdoptReadyGlyphs();

        // A FULL rebuild every call. Must record LastBuildKind=Full: the batches' Clean-frame upload-skip reads it, else
        // the overlay batch skips every GPU upload - its SSBO never fills and the whole overlay renders nothing.
        LastBuildKind = RenderBuildKind.Full;
        _commands.Clear();
        ClearOrder();
        _snap.Clear();         // full rebuild -> drop last frame's frozen layout snapshot (else stale overlay positions + unbounded _snap growth)
        _worldCache.Clear();   // new frame: drop last frame's transform + clip memos
        _clipCache.Clear();
        _clipOwnerCache.Clear();
        _clipSlotCache.Clear();
        _clipShapeCache.Clear();
        _relWorldCache.Clear();
        _nodeCache.Clear();
        _drawingContextInternal.BeginRecordFrame();

        // This build FUSES record and apply (an overlay renders a flat list straight into its groups - it never crosses
        // the render-thread seam), but the snapshot still flows through a packet - the only thing that fills the applier's
        // replica. Rent one, capture into it, fold it in, hand it back.
        _packet = RentPacket();
        _packet.Reset(RenderBuildKind.Full);
        _packet.SnapReset = true;

        var present = new HashSet<Guid>();
        _recordedUnits.Clear();   // the list is all it holds
        if (components != null)
        {
            long order = 0;
            foreach (var component in components)
            {
                if (component.Visibility != Visibility.Visible) continue;
                present.Add(component.RenderId);

                var wasGeometryValid = component.IsGeometryValid;
                _drawingContextInternal.Clear();
                if (readOnly)
                    component.RenderReadOnly(_drawingContext);
                else
                    component.Render(_drawingContext);
                if (!readOnly) _recordedUnits[component] = (component, _drawingContextInternal.GetDrawCommands().Count);
                if (!LeftTheTree(component))
                {
                    var drawn = _drawingContextInternal.GetDrawCommands();
                    var reused = !readOnly && wasGeometryValid;
                    ProcessRenderCommands(component, drawn, projectionMatrix, reused, order, component.RenderClones,
                        component.RenderCloneSteps, component.RenderCloneStagger);
                    if (drawn.Count > 0 || !reused) ReconcilePlacements(component, drawn);
                }

                order += OrderGap;   // the flat list IS the paint order
            }
        }

        // Free the units of any component dropped from the list since the last build.
        List<Guid> stale = null;
        foreach (var id in _groupById.Keys)
            if (!present.Contains(id)) (stale ??= new List<Guid>()).Add(id);
        if (stale != null)
            foreach (var id in stale) RemoveAndDeferDispose(id);

        // Freeze the overlay's snapshot. Its draws never went through a packet, so the capture reads the just-built GROUPS
        // - safe only here (this cache's recorder and applier are the same thread).
        _snapFullCapture = true;
        CaptureSnapshot();

        _applySnap.Clear();
        _readLive.Clear();
        foreach (var entry in _packet.SnapDelta) _applySnap[entry.Key] = entry.Value;
        _appliedReleases = _packet.ReleasedBatches;
        _appliedDiscards = _packet.Discards;
        _appliedCompositorFrame = _packet.CompositorFrame;
        CaptureEffects();
        ApplyEffects(_packet);
        CapturePlacements();
        ApplyPlacements(_packet);
        _packet.Reset(RenderBuildKind.Clean);
        _spare.Add(_packet);
        _packet = null;

        if (components != null)
        {
            foreach (var component in components)
            {
                NoteDrawnChain(component);
            }
        }

        ReleaseSlotsOfUndrawn();
    }

    private void NoteDrawnChain(IUIComponent component)
    {
        for (var node = component; node != null && _drawnChains.Add(node);)
        {
            node = ApplySnap(node).RenderParent;
        }
    }

    private void ReleaseSlotsOfUndrawn()
    {
        ReleaseSlotsOf(_clipOwners, NotDrawn, ReleaseClipSlot);
        ReleaseSlotsOf(_innerClipOwners, NotDrawn, ReleaseInnerClipSlot);
        ReleaseSlotsOf(_fadeOwners, NotDrawn, ReleaseFadeSlot);
        ReleaseSlotsOf(_nodeRefreshed, NotDrawn, ReleaseNodeSlot);
        _drawnChains.Clear();
    }

    private bool NotDrawn(IUIComponent component) => !_drawnChains.Contains(component);

    /// <summary>The record half of an overlay build, device-free, on the thread that lays the components out: renders the
    /// flat list into a packet and freezes their layout with it, so <see cref="ApplyComponents"/> never reads a live
    /// component. <see cref="BuildFromComponents"/> does both halves at once.</summary>
    public void RecordComponents(IReadOnlyList<IUIComponent> components, Matrix4x4F projectionMatrix)
    {
        _packet = RentPacket();
        _packet.Reset(RenderBuildKind.Full);
        _packet.ProjectionMatrix = projectionMatrix;
        _packet.IsTransformDirty = true;
        _packet.ClearMemos = true;
        _packet.SnapReset = true;
        _snap.Clear();
        _drawingContextInternal.BeginRecordFrame();

        _recordedUnits.Clear();   // the list is all it holds
        if (components != null)
        {
            long order = 0;
            foreach (var component in components)
            {
                if (component.Visibility != Visibility.Visible) continue;

                var wasGeometryValid = component.IsGeometryValid;
                _drawingContextInternal.Clear();
                component.Render(_drawingContext);
                var commands = CopyCommands(_drawingContextInternal.GetDrawCommands());
                _packet.Draws.Add(new ComponentDraw(component, commands, wasGeometryValid, order, true));
                _recordedUnits[component] = (component, commands.Count);
                order += OrderGap;
            }
        }

        foreach (var draw in _packet.Draws)
        {
            for (var c = draw.Component; c != null && !_snap.ContainsKey(c); c = c.RenderParent)
            {
                Snap(c);
            }
        }

        CaptureEffects();
        Publish(true);
        _packet = null;
    }

    private void Publish(bool changes)
    {
        _packet.Changes = changes;
        if (changes)
        {
            Interlocked.Increment(ref _changesPublished);
        }

        _published.Enqueue(_packet);
    }

    private void Taken(RenderPacket packet)
    {
        if (packet.Changes)
        {
            Interlocked.Decrement(ref _changesPublished);
        }
    }

    /// <summary>The apply half of an overlay build, on the thread that owns the device: realizes the recorded packets in
    /// order and frees the units of whatever the last one no longer lists. False when nothing was recorded since the
    /// last call.</summary>
    public bool ApplyComponents()
    {
        AdoptReadyGlyphs();
        AwaitedFrames.Clear();

        var applied = false;
        while (_published.TryDequeue(out var packet))
        {
            Taken(packet);
            ApplyComponentsPacket(packet);
            packet.Reset(RenderBuildKind.Clean);
            _spare.Add(packet);
            applied = true;
        }

        return applied;
    }

    private void ApplyComponentsPacket(RenderPacket packet)
    {
        LastBuildKind = RenderBuildKind.Full;
        _projectionMatrix = packet.ProjectionMatrix;
        _appliedReleases = packet.ReleasedBatches;
        _appliedDiscards = packet.Discards;
        _appliedCompositorFrame = packet.CompositorFrame;
        _commands.Clear();
        ClearOrder();
        _worldCache.Clear();
        _clipCache.Clear();
        _clipOwnerCache.Clear();
        _clipSlotCache.Clear();
        _clipShapeCache.Clear();
        _relWorldCache.Clear();
        _nodeCache.Clear();

        _applySnap.Clear();
        _readLive.Clear();
        foreach (var entry in packet.SnapDelta) _applySnap[entry.Key] = entry.Value;

        var present = new HashSet<Guid>();
        foreach (var draw in packet.Draws)
        {
            present.Add(draw.Component.RenderId);
            if (!LeftTheTree(draw.Component))
            {
                ProcessRenderCommands(draw.Component, draw.Commands, packet.ProjectionMatrix, draw.WasGeometryValid,
                    draw.Order, draw.Clones, draw.CloneSteps, draw.CloneStagger);
            }
        }

        List<Guid> stale = null;
        foreach (var id in _groupById.Keys)
        {
            if (!present.Contains(id)) (stale ??= new List<Guid>()).Add(id);
        }

        if (stale != null)
        {
            foreach (var id in stale) RemoveAndDeferDispose(id);
        }

        foreach (var draw in packet.Draws)
        {
            NoteDrawnChain(draw.Component);
        }

        ApplyEffects(packet);
        ReleaseSlotsOfUndrawn();
    }

    /// <summary>Releases all it holds on the device, for a window that closes or a device made again: the units, the batch
    /// rings and the transform table, which <see cref="DisposeUnits"/> keeps across designer re-renders.</summary>
    public void DisposeDeviceResources()
    {
        // What it recorded stands nowhere now, a page left out of the tree included: whoever draws it next records it.
        foreach (var component in _recordedUnits.Keys)
        {
            component.InvalidateRender(false);
        }

        DisposeUnits();
        var device = _renderUnitFactory?.GraphicsDevice;
        if (device == null) return;

        _rectBatch?.DisposeGpuResources(device);
        _ellipseBatch?.DisposeGpuResources(device);
        _polygonBatch?.DisposeGpuResources(device);
        _textBatch?.DisposeGpuResources(device);
        _gradientRectBatch?.DisposeGpuResources(device);
        _gradientEllipseBatch?.DisposeGpuResources(device);
        _patternBatch?.DisposeGpuResources(device);
        _fractalBatch?.DisposeGpuResources(device);
        _texRectBatch?.DisposeGpuResources(device);
        _materialBatch?.DisposeGpuResources(device);
        _haloUnder?.DisposeGpuResources(device);
        _haloOver?.DisposeGpuResources(device);
        _haloLivingUnder?.DisposeGpuResources(device);
        _haloLivingOver?.DisposeGpuResources(device);
        _canvasGridBatch?.DisposeGpuResources(device);
        _inkBatch?.DisposeGpuResources(device);
        _arrowBatch?.DisposeGpuResources(device);
        _strokeBatch?.DisposeGpuResources(device);
        _instancedFill?.Dispose();
        _transformTable?.Dispose();
        _offscreenLayers?.Dispose();
        DisposeGroupBackdrops();
        DisposeRecordings();

        _rectBatch = null;
        _ellipseBatch = null;
        _polygonBatch = null;
        _textBatch = null;
        _gradientRectBatch = null;
        _gradientEllipseBatch = null;
        _patternBatch = null;
        _fractalBatch = null;
        _texRectBatch = null;
        _materialBatch = null;
        _haloUnder = null;
        _haloOver = null;
        _haloLivingUnder = null;
        _haloLivingOver = null;
        _canvasGridBatch = null;
        _inkBatch = null;
        _arrowBatch = null;
        _strokeBatch = null;
        _instancedFill = null;
        _batches.Clear();
        _transformTable = null;
        _offscreenLayers = null;
    }

    /// <summary>Disposes every cached unit (GPU idle first); the off-screen designer resets with it between renders, since
    /// its controls never detach.</summary>
    public void DisposeUnits()
    {
        AwaitedFrames.Clear();
        foreach (var group in _groupById.Values)
        {
            foreach (var unit in group.Units)
                unit?.Dispose();
        }

        _groupById.Clear();
        _bandedText.Clear();
        ClearOrder();
        _recordedUnits.Clear();   // the recorder's mirror of the above
        // The designer builds a new tree per render (fresh RenderIds), so the old frozen layout would grow unboundedly.
        _snap.Clear();
        _knownToApplier.Clear();
        _applySnap.Clear();
        _readLive.Clear();
        // Nothing is built any more: left set, the next record read "no marks" as a clean frame and replayed the op stream
        // of the scene these units drew.
        _built = false;
        _clipOwners.Clear();
        _innerClipOwners.Clear();
        _fadeOwners.Clear();
        _copyFades.Clear();
        _copyFadeSlots.Clear();
        _compositedFallback.Clear();   // the old tree's, like the rest - and a snapshot cache may not draw again for long
        _drawnApart.Clear();
        _transformTable?.ReleaseAll();
        ReleaseAllPlacements();
    }

    /// <summary>The last packet's projection, captured by the RECORDER from the root visual. The applier uses this, not
    /// the live window (it may be the render thread).</summary>
    public Matrix4x4F AppliedProjection => _projectionMatrix;

    public void ProcessCommands(Matrix4x4F projectionMatrix, double renderScale)
    {
        _renderScale = renderScale;
        _projectionMatrix = projectionMatrix;
        foreach (var group in _groups)
        foreach (var unit in group.Units)
        {
            var transform = World(unit.Component);
            unit.Update(transform, projectionMatrix, renderScale);
        }
    }

    private RenderPacket RentPacket()
    {
        var packet = _spare.TryTake(out var spare) ? spare : new RenderPacket();
        packet.ReleasedBatches = Dirty.Context?.Discards.ReleasedBatches ?? 0;
        packet.Discards = Dirty.Context?.Discards.Discards ?? 0;
        packet.CompositorFrame = Dirty.Context?.Compositor.Frame ?? 0;
        return packet;
    }

    /// <summary>Test hook: snapshot entries actually handed to the applier. It is the number a retained frame lives or
    /// dies by - the applier reads ANY entry as "the layout moved under the recorded stream" and refuses to replay it,
    /// so an idle frame publishing entries costs the whole scene its retained path (measured: 28 fps against ~320).</summary>
    internal static long SnapshotEntriesPublished { get; private set; }

    /// <summary>Test hook: transform-table slots held right now.</summary>
    internal int LiveTransformSlots => _transformTable?.LiveSlotCount ?? 0;

    private void PublishSnapshot(IUIComponent component, LayoutSnapshot snapshot)
    {
        SnapshotEntriesPublished++;
        Core.Diagnostics.RuntimeStats.LastSnapPublished++;
        _packet.SnapDelta.Add(new KeyValuePair<IUIComponent, LayoutSnapshot>(component, snapshot));
    }

    // Only a CLIP has rounded corners worth freezing - everything else paints its own and needs nothing here.
    private static Vector4F ClipRadiiOf(IUIComponent c) => c.ClipToBounds ? c.ClipRadii : Vector4F.Zero;

    internal static float ClipInsetOf(IUIComponent c) => c.ClipToBounds && c.ClipRadii != Vector4F.Zero ? c.ClipInset : 0f;

    // Record one component's frozen layout into the recorder's map AND this frame's delta (the applier's replica is built
    // from nothing else). Memoized: an unchanged component is captured once and never re-sent.
    private LayoutSnapshot Snap(IUIComponent c)
    {
        if (_snap.TryGetValue(c, out var s)) return s;
        s = new LayoutSnapshot(c.LocalTransform, c.RenderSize, c.ClipToBounds, c.IsRenderMotionNode, c.RenderParent,
            (float)c.Opacity, (float)c.SelfOpacity, ClipRadiiOf(c), ClipInsetOf(c));
        if (c is Core.FundamentalUIComponent { IsDiscarded: true })
        {
            return s;
        }

        _snap[c] = s;
        PublishSnapshot(c, s);
        return s;
    }

    // APPLIER's view: its private replica, folded from the packets' deltas. A miss (impossible for anything drawn) falls
    // back to the live component - the ONE live read left on this side, unreachable in the recorded paths.
    private LayoutSnapshot ApplySnap(IUIComponent c)
    {
        if (_applySnap.TryGetValue(c, out var s)) return s;
        s = new LayoutSnapshot(c.LocalTransform, c.RenderSize, c.ClipToBounds, c.IsRenderMotionNode, c.RenderParent,
            (float)c.Opacity, (float)c.SelfOpacity, ClipRadiiOf(c), ClipInsetOf(c));

        // ...but a part the teardown DESTROYED is not cached. This miss-fallback is the third way into the map and the
        // one that put back again what the sweep had just removed: 39 dead controls a swap survived both a sweep taking
        // 762 out and a guard on the packet path. Answer the caller, hold nothing.
        if (c is Core.FundamentalUIComponent { IsDiscarded: true }) return s;

        _applySnap[c] = s;
        _readLive.Add(c);
        return s;
    }

    private readonly HashSet<IUIComponent> _readLive = [];

    private bool DiscardedBeforeApplied(IUIComponent component) =>
        component is Core.FundamentalUIComponent { IsDiscarded: true, DiscardedAt: > 0 } discarded
        && discarded.DiscardedAt <= _appliedDiscards;

    private bool ReleasedBeforeApplied(IUIComponent component) =>
        component is Core.FundamentalUIComponent { ReleasedInBatch: > 0 } released
        && released.ReleasedInBatch <= _releasesSeen;

    private void ForgetReleased()
    {
        foreach (var component in _applySnap.Keys)
        {
            if (ReleasedBeforeApplied(component))
            {
                _releasedSnaps.Add(component);
            }
        }

        foreach (var component in _releasedSnaps)
        {
            _readLive.Remove(component);
            _applySnap.Remove(component);
        }

        _releasedSnaps.Clear();

        ReleaseSlotsOf(_clipOwners, ReleasedBeforeApplied, ReleaseClipSlot);
        ReleaseSlotsOf(_innerClipOwners, ReleasedBeforeApplied, ReleaseInnerClipSlot);
        ReleaseSlotsOf(_fadeOwners, ReleasedBeforeApplied, ReleaseFadeSlot);
        ReleaseSlotsOf(_nodeRefreshed, ReleasedBeforeApplied, ReleaseNodeSlot);
    }

    private void ForgetReleasedLiveReads()
    {
        foreach (var component in _readLive)
        {
            if (component is Core.FundamentalUIComponent { ReleasedInBatch: > 0 })
            {
                _releasedSnaps.Add(component);
            }
        }

        foreach (var component in _releasedSnaps)
        {
            _readLive.Remove(component);
            _applySnap.Remove(component);
        }

        _releasedSnaps.Clear();
    }

    // Freezes the layout of everything the draw will read at the end of the record, so the applier never touches a live
    // component. Incremental: only this frame's changes are re-frozen; a Full packet re-freezes all.
    private void CaptureSnapshot()
    {
        _refreshedThisCapture.Clear();

        if (_snapFullCapture)
        {
            foreach (var group in _groups)
            foreach (var unit in group.Units)
                for (var c = unit.Component; c != null && !_snap.ContainsKey(c); c = c.RenderParent)
                    Snap(c);
            _snapFullCapture = false;
        }

        // Element opacity lives IN the snapshot (unlike a brush recolor, which re-bakes from the brush BY REFERENCE), so a
        // paint-dirty component whose opacity ACTUALLY changed must re-publish its entry - on any build kind. Gated on a
        // real change so the common brush pulse (~470 cards/frame) re-freezes nothing.
        var opacityStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Dirty.SnapshotPaintInto(_opacityCheckBuf);
        foreach (var c in _opacityCheckBuf)
            if (IsDrawn(c) && (!_snap.TryGetValue(c, out var f) || f.Opacity != (float)c.Opacity || f.SelfOpacity != (float)c.SelfOpacity))
                RefreshSnapshot(c);
        Core.Diagnostics.RuntimeStats.LastSnapOpacityMs = System.Diagnostics.Stopwatch.GetElapsedTime(opacityStart).TotalMilliseconds;

        if (_packet.Kind == RenderBuildKind.Full)
        {
            // A FULL walk re-records the whole scene to rebuild the paint ORDER - it does NOT mean the whole scene's LAYOUT
            // changed. Freeze only what a mark says changed, plus first-seen components (Snap fills those lazily).
            // Unnameable changes already cleared the snapshot in RecordFullFrame, so every entry below is genuinely new.
            foreach (var draw in _packet.Draws)
                for (var c = draw.Component; c != null && !_snap.ContainsKey(c); c = c.RenderParent)
                    Snap(c);

            foreach (var component in _geometryDirtyBuffer) RefreshSnapshot(component);   // size / clip may have changed
            foreach (var component in _structuralBuf) RefreshSnapshot(component);         // VisualParent may have changed
            foreach (var node in _movedNodesCapture) RefreshSnapshot(node);
            foreach (var moved in _movedBuf) RefreshSnapshot(moved);
            return;
        }

        // Re-recorded this frame (the dirty/newly-spliced components of a Partial or a Structural).
        var drawsStart = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var draw in _packet.Draws) RefreshSnapshot(draw.Component);
        Core.Diagnostics.RuntimeStats.LastSnapDrawsMs = System.Diagnostics.Stopwatch.GetElapsedTime(drawsStart).TotalMilliseconds;
        var dirtyStart = System.Diagnostics.Stopwatch.GetTimestamp();

        // Every geometry-dirty drawn component, not only re-recorded ones: a size can change without a re-record. Components
        // no longer drawn are skipped so their dropped entries stay dropped.
        foreach (var component in _geometryDirtyBuffer)
        {
            // Cheapest question first: IsDrawn walks the ancestor chain, and most of this set was already re-frozen by
            // the packet's draws just above.
            if (_refreshedThisCapture.Contains(component)) continue;
            if (IsDrawn(component)) RefreshSnapshot(component);
        }
        Core.Diagnostics.RuntimeStats.LastSnapDirtyMs = System.Diagnostics.Stopwatch.GetElapsedTime(dirtyStart).TotalMilliseconds;

        var tailStart = System.Diagnostics.Stopwatch.GetTimestamp();

        // A component that retained its units but MOVED (VisualParent changed) - nothing else would re-freeze it.
        foreach (var rerank in _packet.Reranks) RefreshSnapshot(rerank.Key);
        // Moved this frame. A stale moved-MOTION-NODE entry is the classic O(1)-path regression: World composes it from
        // LAST frame's LocalTransform, so a tilting tile never moves and a flip sticks at its old angle (the angle lives
        // only here). Read off THIS frame's packet: _movedNodesBuf is the APPLIER's copy.
        foreach (var node in _packet.MovedNodes) RefreshSnapshot(node);
        foreach (var moved in _movedBuf) RefreshSnapshot(moved);

        // What this packet takes out of the drawn set stays dropped: the refreshes above can freeze it again through a
        // descendant's chain - a parked page whose surface moved in the same frame - and the applier drops it AFTER the
        // delta, so an entry left here would be a layout the recorder believes it sent and the applier no longer holds.
        foreach (var component in _packet.Removed) _snap.Remove(component);
        foreach (var component in _packet.Undrawn) _snap.Remove(component);
        Core.Diagnostics.RuntimeStats.LastSnapTailMs = System.Diagnostics.Stopwatch.GetElapsedTime(tailStart).TotalMilliseconds;
    }

    // Components already re-frozen this capture: the source sets overlap heavily, and a repeat can only recompute the
    // same value.
    private readonly HashSet<IUIComponent> _refreshedThisCapture = new();

    // Re-freezes one changed component's entry, then snaps its ancestors lazily.
    private void RefreshSnapshot(IUIComponent component)
    {
        if (component == null || !_refreshedThisCapture.Add(component)) return;
        if (component is Core.FundamentalUIComponent { IsDiscarded: true })
        {
            return;
        }

        var snapshot = new LayoutSnapshot(component.LocalTransform, component.RenderSize, component.ClipToBounds,
            component.IsRenderMotionNode, component.RenderParent, (float)component.Opacity, (float)component.SelfOpacity,
            ClipRadiiOf(component), ClipInsetOf(component));

        // Publish explicitly (the delta is the applier's only source), but only on a real change: any delta entry makes
        // the applier refuse the clean-frame replay.
        if (!_snap.TryGetValue(component, out var previous) || !previous.Equals(snapshot))
        {
            _snap[component] = snapshot;
            PublishSnapshot(component, snapshot);
        }

        for (var c = component.RenderParent; c != null && !_snap.ContainsKey(c); c = c.RenderParent)
            Snap(c);
    }

    private Matrix4x4F World(IUIComponent c)
    {
        if (_worldCache.TryGetValue(c, out var m)) return m;
        var s = ApplySnap(c);
        m = s.RenderParent != null ? s.LocalTransform * World(s.RenderParent) : s.LocalTransform;
        _worldCache[c] = m;
        return m;
    }

    /// <summary>Freezes <paramref name="element"/> at the origin with no parent, so an off-screen snapshot into an
    /// element-sized target shares one 0-based space. Call after BuildFromComponents, before ProcessCommands.</summary>
    public void RebaseToOrigin(IUIComponent element) => RebaseToOrigin(element, default, false, false);

    /// <summary>Freezes <paramref name="element"/> with no parent and the point <paramref name="corner"/> of its own
    /// space at the origin: a snapshot of a region of it - its shadow past its edges, a tile of a large one - into a
    /// region-sized target. <paramref name="unfaded"/> takes its opacity as full, for a caller that fades it;
    /// <paramref name="selfUnfaded"/> its own drawing's fade too - a layer keeps that one inside, as on the screen.
    /// </summary>
    public void RebaseToOrigin(IUIComponent element, Vector2<double> corner, bool unfaded, bool selfUnfaded)
    {
        if (element == null) return;
        var s = ApplySnap(element);
        // At the origin itself, the identity: a translation by -0 is a negative zero, read back as such.
        var place = corner == default
            ? Matrix4x4F.Identity
            : Matrix4x4.CreateTranslation((float)-corner.X, (float)-corner.Y, 0f);
        _applySnap[element] = new LayoutSnapshot(place, s.RenderSize, s.ClipToBounds, false, null,
            unfaded ? 1f : s.Opacity, selfUnfaded ? 1f : s.SelfOpacity, s.ClipRadii, s.ClipInset);
        _opacityChain.Clear();  // the chain read the element's fade before; its subtree reads it again
        _worldCache.Clear();    // drop any absolute transforms/clips memoized during the build so ProcessCommands recomputes rebased
        _relWorldCache.Clear();
        _clipCache.Clear();
        _clipOwnerCache.Clear();
        _clipSlotCache.Clear();
        _clipShapeCache.Clear();
        _nodeCache.Clear();
    }

    // Effective alpha the bake folds into a unit's color: SelfOpacity x the OPACITY chain (own Opacity x every
    // ancestor's). Reads ONLY the frozen snapshot - no live property, so no lock/box, render-thread safe
    // (see hot-paths-must-not-use-property-system). Cheaper than World (scalar mul, not matrix).
    private float EffectiveOpacity(IUIComponent c)
    {
        var s = ApplySnap(c);
        return s.SelfOpacity * OpacityChain(c);
    }

    private float OpacityChain(IUIComponent c)
    {
        if (_opacityChain.TryGetValue(c, out var v)) return v;
        var s = ApplySnap(c);
        if (OpensLayer(c) || DrawnAsRaster(c))
        {
            v = 1f;
        }
        else
        {
            v = s.RenderParent != null ? s.Opacity * OpacityChain(s.RenderParent) : s.Opacity;
        }

        _opacityChain[c] = v;
        return v;
    }

    // The opacity slot of the nearest fading ancestor-or-self, so a fade is float writes, not a re-bake. Slots stay
    // at 1.0, since animations pass through opaque constantly.
    private int OpacitySlotOf(IGraphicsDevice device, IUIComponent c)
    {
        if (c == null || _transformTable == null) return -1;
        if (_opacitySlotCache.TryGetValue(c, out var cached)) return cached;

        var s = ApplySnap(c);
        var layer = OpensLayer(c) || DrawnAsRaster(c);
        var parent = s.RenderParent != null && !layer ? OpacitySlotOf(device, s.RenderParent) : -1;
        var alpha = layer ? 1f : s.Opacity;

        int slot;
        var had = _transformTable.TryGetOpacitySlot(c.RenderId, out _);
        if (!had && alpha >= 1f)
        {
            slot = parent;   // draws at its parent's alpha - no link of its own
        }
        else
        {
            // A new slot is structural: the subtree must be re-baked once to pick up the index.
            if (!had) _fadeSlotJustCreated = true;

            slot = _transformTable.AcquireOpacitySlot(c.RenderId);
            _fadeOwners[c] = slot;
            _transformTable.SetAlpha(device, slot, alpha);
            SettleCopyFades(device, c, alpha);
            _transformTable.SetOpacityParent(device, slot, parent);

            // Just allocated past the buffer this frame draws from: grown now. Without a device to grow it, the instance
            // would have the shader read past the allocation - it draws at the parent's alpha for one frame instead.
            KeepSlotLive(device, slot);
            if (!_transformTable.IsSlotLive(slot)) slot = parent;
        }

        _opacitySlotCache[c] = slot;
        return slot;
    }

    // This unit's family READS the element's alpha from its opacity slot, so its color must not carry the chain as
    // well - or the fade lands twice and the element comes out too dark. Called by those branches only; everything else
    // keeps the chain in its color.
    private void FadeBySlot(Core.Graphics.IRenderUnit u)
    {
        if (u.Component == null) return;

        u.SetEffectiveOpacity(ApplySnap(u.Component).SelfOpacity);
    }

    private IUIComponent NodeOf(IUIComponent c)
    {
        if (c == null) return null;
        if (_nodeCache.TryGetValue(c, out var n)) return n;
        var s = ApplySnap(c);
        n = s.IsMotionNode ? c : NodeOf(s.RenderParent);
        _nodeCache[c] = n;
        return n;
    }

    private Matrix4x4F RelWorld(IUIComponent c)
    {
        if (_relWorldCache.TryGetValue(c, out var m)) return m;
        var s = ApplySnap(c);
        m = s.IsMotionNode
            ? Matrix4x4F.Identity
            : (s.RenderParent is { } p ? s.LocalTransform * RelWorld(p) : s.LocalTransform);
        _relWorldCache[c] = m;
        return m;
    }

    // True when a matrix only scales and translates, so an axis-aligned rect stays one under it and the bake can fold it
    // into the instance's bounds. Rotation or shear puts numbers in M12/M21, and no axis-aligned rect can carry those.
    private static bool IsAxisAligned(in Matrix4x4F m)
    {
        const float eps = 1e-4f;   // same threshold the batch collectors use when they check a bake
        return Math.Abs(m.M12) <= eps && Math.Abs(m.M21) <= eps;
    }

    // A unit's bake transform + transform-table slot: node-local + the node's slot when under a motion node (matrix
    // refreshed once per walk), else its OWN slot holding the world. NOTHING is baked into an instance any more.
    // Where a unit's geometry is baked and which transform slot carries the rest; clones fold their offset into the bake,
    // so they ride the node's slot like the tiles.
    private Matrix4x4F ResolveBake(IGraphicsDevice device, IUIComponent component, Matrix4x4F world, out int slot)
    {
        if (!_cloneMatrix.HasValue)
        {
            return ResolveBakeCore(device, component, world, out slot);
        }

        // In a raster tile the matrix to the tile comes after the world, not before it as a copy's offset does: the whole
        // of it is baked, on the identity slot.
        if (_rasterRun != null)
        {
            slot = 0;
            return World(component) * _cloneMatrix.Value;
        }

        return ResolveBakeCore(device, component, World(component), out slot) * _cloneMatrix.Value;
    }

    private Matrix4x4F ResolveBakeCore(IGraphicsDevice device, IUIComponent component, Matrix4x4F world, out int slot)
    {
        var node = NodeOf(component);
        if (node == null)
        {
            // The world always goes to the table, never into the instance, so there is one place a position lives.
            slot = AcquireLiveSlot(device, component.RenderId);
            _transformTable.SetMatrix(device, slot, world);
            return Matrix4x4F.Identity;
        }
        var rel = RelWorld(component);
        // Rotated/sheared UNDER a motion node (a spinner inside a scrolling list): the node's slot carries the NODE's
        // matrix, and node-local bounds would have to carry the rotation - which an axis-aligned rect cannot. Give this
        // unit its own slot holding its FULL world instead, and tell the node it can no longer move everything by
        // writing its own slot (this unit must be re-baked when the node moves, exactly as the per-unit path it replaces).
        if (!IsAxisAligned(rel))
        {
            slot = AcquireLiveSlot(device, component.RenderId);
            _transformTable.SetMatrix(device, slot, World(component));
            MarkNodeNotAware(component);
            return Matrix4x4F.Identity;
        }

        slot = AcquireLiveSlot(device, node.RenderId);
        if (!_nodeRefreshed.TryGetValue(node, out var v) || v != _walkVersion)
        {
            _nodeRefreshed[node] = _walkVersion;
            _transformTable.SetMatrix(device, slot, World(node));

            // ...and every node ABOVE it carries this content too, through this one: an outer node's move takes this
            // node's slot with it. Without saying so, a view whose children are all nodes (a sliding view around a
            // scrolling list) has no unit of its own to vouch for it and refuses every move. TryAdd, never assignment:
            // a "no" recorded by MarkNodeNotAware - which now travels up the same chain - outranks it.
            for (var up = NodeOf(ApplySnap(node).RenderParent); up != null; up = NodeOf(ApplySnap(up).RenderParent))
                _nodeAllAware.TryAdd(up.RenderId, true);
        }
        _nodeAllAware.TryAdd(node.RenderId, true);
        return rel;
    }

    // Whether writing this node's matrix moves everything riding it. Answers propagate up the node chain both ways, and a
    // node with no answer refuses.
    private bool NodeCarriesItsContent(IUIComponent node) => _nodeAllAware.GetValueOrDefault(node.RenderId, false);

    // A unit under a motion node drew a path its slot matrix can't move (world-baked text, per-unit, gradient for now) ->
    // the node loses the slot-write fast path this frame (recorded per walk).
    private void MarkNodeNotAware(IUIComponent component)
    {
        var node = NodeOf(component);
        if (node == null) return;
        _nodeAllAware[node.RenderId] = false;
        NoteStraggler(node, component);

        // ...and every node ABOVE it: what this unit cannot follow, it cannot follow for any of them. Assignment, not
        // TryAdd - a "no" outranks the yes an inner node vouched with (see NodeCarriesItsContent).
        for (var up = NodeOf(ApplySnap(node).RenderParent); up != null; up = NodeOf(ApplySnap(up).RenderParent))
        {
            _nodeAllAware[up.RenderId] = false;
            NoteStraggler(up, component);
        }
    }

    private void NoteStraggler(IUIComponent node, IUIComponent component)
    {
        if (!_nodeStragglers.TryGetValue(node.RenderId, out var behind))
            _nodeStragglers[node.RenderId] = behind = new HashSet<IUIComponent>();
        behind.Add(component);
    }

    // Can this moved node be carried at all? Asked BEFORE anything is written, so a "no" costs the frame a walk and
    // never a half-updated table. A node that carries everything needs nothing; one that does not has to know its
    // stragglers by name (a node NOBODY answered for still refuses - see NodeCarriesItsContent) and every straggler's
    // batched units have to be re-bakeable in place.
    private bool CanCarryStragglers(IUIComponent node)
    {
        if (NodeCarriesItsContent(node)) return true;
        if (!_nodeStragglers.TryGetValue(node.RenderId, out var behind)) return false;

        foreach (var c in behind)
        {
            if (!_groupById.TryGetValue(c.RenderId, out var g)) continue;
            foreach (var u in g.Units)
                if (Drawing(u) && HoldsInstances(u) && (Cloned(u) || !IsSlotPatchable(u))) return false;
        }
        return true;
    }

    // Carry them. A straggler holds its OWN slot with its FULL world (that is why it could not ride the node's), so
    // ResolveBake rewriting that slot is what moves it - and for a per-unit draw that is the whole job, since the
    // replay re-points those under a moved node (RepointIfItMoved). One that holds instances is re-baked too.
    private bool CarryStragglers(IGraphicsDevice device, IUIComponent node)
    {
        if (NodeCarriesItsContent(node) || !_nodeStragglers.TryGetValue(node.RenderId, out var behind)) return true;

        foreach (var c in behind)
        {
            if (!_groupById.TryGetValue(c.RenderId, out var g)) continue;
            foreach (var u in g.Units)
            {
                if (!Drawing(u)) continue;
                var bakeWorld = ResolveBake(device, u, World(u.Component), out var slot);
                if (HoldsInstances(u) && !PatchSlot(device, u, bakeWorld, slot)) return false;
            }
        }
        return true;
    }

    // Apply the moved nodes' new matrices (64B each) before a replay-based draw; stale position memos drop and rebuild
    // lazily O(dirty). Returns false when ANY moved node has non-aware retained content - the caller full-walks.
    private bool RefreshMovedNodes(IGraphicsDevice device)
    {
        try
        {
            return RefreshMovedNodesCore(device);
        }
        finally
        {
            _nestedMovedNodes.Clear();
        }
    }

    private bool RefreshMovedNodesCore(IGraphicsDevice device)
    {
        // Nothing (left) to carry - and the nodes this frame already carried stay named. A patch that hands its frame to
        // the splice runs this a second time with the list drained; clearing them there left every per-unit draw under a
        // moved node where the last frame put it (a zoomed graph's header icons, one step behind).
        if (_movedNodesBuf.Count == 0) return true;
        // NESTED nodes: a node's slot holds its OWN world, so one that moved only because an ANCESTOR node did has to be
        // written too - nothing else writes it, and its whole subtree would stay behind (a list inside a view that
        // slides). Nodes are counted in ones per window, so this is a short list against an ancestor walk rather than a
        // scan of anything.
        _nestedMovedNodes.Clear();
        foreach (var known in _nodeRefreshed.Keys)
            if (!_movedNodesBuf.Contains(known) && IsUnder(known, _movedNodesBuf)) _nestedMovedNodes.Add(known);

        foreach (var node in _movedNodesBuf) if (!CanCarryStragglers(node)) return false;
        foreach (var node in _nestedMovedNodes) if (!CanCarryStragglers(node)) return false;
        // Drop only the world memos: _snap is already fresh, and a move inside a viewport never changes the clip memo.
        _worldCache.Clear();
        _relWorldCache.Clear();
        _movedNodeOwners.Clear();
        foreach (var node in _movedNodesBuf)
        {
            if (_transformTable.TryGetSlot(node.RenderId, out var slot))
                _transformTable.SetMatrix(device, slot, World(node));
            _movedNodeOwners.Add(node);   // the replay re-points the per-unit draws under them
        }
        foreach (var node in _nestedMovedNodes)
        {
            if (_transformTable.TryGetSlot(node.RenderId, out var slot))
                _transformTable.SetMatrix(device, slot, World(node));
            _movedNodeOwners.Add(node);
        }

        // Placed drawings ride slots of their own, each holding its full world: carried here, one write apiece.
        CarryPlacementsUnder(device, _movedNodesBuf);

        // ...and last, whatever could not ride those slots - AFTER the memo flush above, so every straggler is re-baked
        // from the world the node has NOW and not the one it was memoized at.
        foreach (var node in _movedNodesBuf) if (!CarryStragglers(device, node)) return false;
        foreach (var node in _nestedMovedNodes) if (!CarryStragglers(device, node)) return false;

        _movedNodesBuf.Clear();
        return true;
    }

    // The frame's window scissor, for the cull test in CollectMovedSubtree.
    private Rectangle<int> _cullScissor;

    // This frame's full scissor. The WALK is handed it as an argument, but a patch is not - and a patch re-bakes records
    // that carry a clip slot, so it has to be able to ask for one too.
    private Rectangle<int> _frameScissor;

    // Carries ordinary (non-node) movers by re-baking their subtree's drawn units via ResolveBake + PatchSlot, which also
    // works under motion nodes; O(subtree), not O(scene). False hands the frame to the walk.
    // Why the last move could not be carried, for the frame trace.
    private string _moverRefusal;

    // The subtree lists are this pass's scratch and are emptied however it ends: left filled, they held whatever moved
    // last alive until something moved again - in an idle window, a removed inspector's rows and what they showed.
    private bool RefreshMovedComponents(IGraphicsDevice device, Rectangle<int> fullScissor)
    {
        try
        {
            return RefreshMovedSubtrees(device, fullScissor);
        }
        finally
        {
            _movedSubtree.Clear();
            _movedWithWhatTheyHold.Clear();
            _movedNodesInSubtree.Clear();
        }
    }

    private bool RefreshMovedSubtrees(IGraphicsDevice device, Rectangle<int> fullScissor)
    {
        _cullScissor = fullScissor;

        // As RefreshMovedNodes: the owners this frame already carried stay named for the re-point; Render clears them.
        if (_movedOwnersBuf.Count == 0) return true;

        // Validate the WHOLE set before touching anything, as the dirty loop does: a refusal must cost the frame
        // nothing but the walk it was going to take anyway.
        _movedOwners.Clear();
        _movedSubtree.Clear();
        _moverRefusal = null;
        foreach (var mover in _movedOwnersBuf)
        {
            if (CollectMovedSubtree(mover, withWhatItHolds: !_resizedInPlace.Contains(mover))) continue;
            _movedOwners.Clear();
            _movedSubtree.Clear();
            return false;
        }

        // Motion nodes inside an ordinary mover's subtree announce no move, so their matrices are written here; checked
        // before any write, so a refusal costs only the walk.
        _movedNodesInSubtree.Clear();
        foreach (var c in _movedSubtree)
            if (ApplySnap(c).IsMotionNode) _movedNodesInSubtree.Add(c);
        foreach (var node in _movedNodesInSubtree) if (!CanCarryStragglers(node)) return false;

        // Positions moved -> the composed world memos are stale (same reasoning as RefreshMovedNodes; the clip memo is
        // deliberately left as it is - a mover that changes a viewport is structural).
        _worldCache.Clear();
        _relWorldCache.Clear();

        foreach (var node in _movedNodesInSubtree)
        {
            if (_transformTable.TryGetSlot(node.RenderId, out var nodeSlot))
                _transformTable.SetMatrix(device, nodeSlot, World(node));
            _movedNodeOwners.Add(node);   // the replay re-points the per-unit draws under them
        }

        foreach (var c in _movedSubtree)
        {
            if (!_groupById.TryGetValue(c.RenderId, out var g)) continue;
            foreach (var u in g.Units)
            {
                if (!HoldsInstances(u)) continue;   // a per-unit draw - the replay re-points it (RepointIfItMoved)
                var bakeWorld = ResolveBake(device, u, World(u.Component), out var slot);
                if (!PatchSlot(device, u, bakeWorld, slot))
                {
                    _moverRefusal = $"<{c.GetType().Name}>{u.GetType().Name} patch";
                    return false;
                }
            }
        }

        // ...and whatever under those nodes cannot ride their slots, exactly as the node path carries its own.
        foreach (var node in _movedNodesInSubtree) if (!CarryStragglers(device, node)) return false;

        _movedOwnersBuf.Clear();
        _resizedInPlace.Clear();
        return true;
    }

    // Everything in a moved subtree, collected once. The visited sets double as the guard against re-walking: a
    // container and its children can BOTH be named movers (a panel re-arranging its rows), and without it overlapping
    // subtrees would cost the frame O(n^2).
    private bool CollectMovedSubtree(IUIComponent c, bool withWhatItHolds = true)
    {
        if (c == null) return true;
        if (_movedOwners.Add(c) && !CollectMover(c)) return false;

        // A panel resized in place is collected alone - but when its container moved too, what it holds moved with it,
        // and that walk must still happen however the two were announced.
        if (!withWhatItHolds || !_movedWithWhatTheyHold.Add(c)) return true;

        foreach (var child in c.VisualChildren)
            if (!CollectMovedSubtree(child)) return false;

        return true;
    }

    // One component of a moved subtree: false when a unit of it cannot be carried by a patch.
    private bool CollectMover(IUIComponent c)
    {
        if (_groupById.TryGetValue(c.RenderId, out var g))
        {
            foreach (var u in g.Units)
            {
                if (!Drawing(u)) continue;

                // A unit that comes into view or goes out of it needs the walk: a patch can neither remove its old draw
                // nor add one that was never recorded. One out of view before and after draws nothing either way - a
                // map's markers off the screen move with every pan.
                ResolveScissor(u.Component, World(u.Component), _cullScissor, out _, out var culled);
                var wasCulled = _culledWhenRecorded.Contains(u);
                // Only a unit holding no instances: one culled at the walk may hold some since - a copy that drew, a
                // splice that staged it later - and those must move or refuse below.
                if (culled && wasCulled && !HoldsInstances(u))
                {
                    continue;
                }

                if (culled || wasCulled)
                {
                    _moverRefusal = culled ? $"<{c.GetType().Name}>leftView" : $"<{c.GetType().Name}>cameIntoView";
                    return false;
                }

                if (HoldsInstances(u) && (Cloned(u) || !IsSlotPatchable(u)))
                {
                    _moverRefusal = $"<{c.GetType().Name}>{u.GetType().Name}{(Cloned(u) ? " cloned" : " notPatchable")}";
                    return false;
                }
            }
        }

        _movedSubtree.Add(c);
        return true;
    }

    // The clip slot a unit under this component must read, or -1. Memoized per frame like CumulativeClip, and for the
    // same reason: every unit under one clip asks the same question.
    private readonly Dictionary<IUIComponent, int> _clipSlotCache = new();

    // The same clip as a SHAPE, for the draws that cannot read the table by slot - filled by the walk below, in the one
    // place that already computes it, so the two can never disagree. See RenderData.RoundedClipBox.
    private readonly Dictionary<IUIComponent, (Vector4F Box, Vector4F Radii)> _clipShapeCache = new();

    // The clip OWNERS whose slots exist - preserved across frames, unlike the cache above. A clip that changes shape (a radius
    // animating, the container resizing) must reach the screen on a REPLAYED frame too, and a replay re-records nothing:
    // the slot is the only thing that can carry it, so its contents are refreshed per frame from here.
    private readonly Dictionary<IUIComponent, int> _clipOwners = new();

    // The same for the inner clip of an owner with a stroke, which cuts what it holds.
    private readonly Dictionary<IUIComponent, int> _innerClipOwners = new();

    /// <summary>Rewrite every live clip slot from its owner's current shape. One 32-byte write per clip, and it is what
    /// makes a rounded clip follow a resize or an animated radius without the frame being re-recorded.</summary>
    private void RefreshClipSlots(Rectangle<int> fullScissor)
    {
        if (_transformTable == null) return;

        RefreshClipSlots(_clipOwners, inner: false, fullScissor);
        RefreshClipSlots(_innerClipOwners, inner: true, fullScissor);
    }

    private void RefreshClipSlots(Dictionary<IUIComponent, int> owners, bool inner, Rectangle<int> fullScissor)
    {
        foreach (var (owner, slot) in owners)
        {
            var s = ApplySnap(owner);
            if (!s.ClipToBounds) continue;

            // Face-on again, a square clip that took a slot while turned is a box on the screen once more, as the
            // scissor already cuts it: the plane it was cut on is gone.
            WriteClipSlot(owner, s, inner, slot, fullScissor);
        }
    }

    // The owner's clip written to its slot: on its own plane when it is turned in depth, else as a box on the screen. The
    // shape a per-unit draw takes as uniforms comes back - a box on the screen either way: such a draw may have no table
    // to read a slot from, so a clip on its plane cuts it as the box around its trapezoid, as before.
    private (Vector4F Box, Vector4F Radii) WriteClipSlot(IUIComponent owner, LayoutSnapshot s, bool inner, int slot,
        Rectangle<int> fullScissor)
    {
        if (CutsOnItsPlane(owner) && ToOwnerPlane(World(owner)) is { } toLocal)
        {
            var inset = inner ? s.ClipInset : 0f;
            var rect = new Vector4F(inset, inset, (float)s.RenderSize.Width - 2 * inset,
                (float)s.RenderSize.Height - 2 * inset);
            var radii = new Vector4F(System.Math.Max(0, s.ClipRadii.X - inset), System.Math.Max(0, s.ClipRadii.Y - inset),
                System.Math.Max(0, s.ClipRadii.Z - inset), System.Math.Max(0, s.ClipRadii.W - inset));
            _transformTable.SetProjectiveClip(null, slot, rect, radii, toLocal);
            return ClipShape(owner, s, inner, fullScissor);
        }

        var shape = ClipShape(owner, s, inner, fullScissor);
        _transformTable.SetClip(null, slot, shape.Box, shape.Radii);
        return shape;
    }

    // Whether the owner's clip is cut on its own plane, by the shader: turned in depth, its edge on the screen is a
    // trapezoid no scissor holds. Not in an element drawn as a raster, whose tile's pixels are not the window's.
    private bool CutsOnItsPlane(IUIComponent owner) => IsTurnedInDepth(World(owner)) && !InsideRaster(owner);

    private bool InsideRaster(IUIComponent c)
    {
        for (; c != null; c = ApplySnap(c).RenderParent)
        {
            if (c.DrawingMode == DrawingMode.Raster) return true;
        }

        return false;
    }

    private static bool IsTurnedInDepth(Matrix4x4F world) => world.M14 != 0 || world.M24 != 0 || world.M34 != 0;

    // The matrix taking a device pixel to the owner's plane, row by row, for local = M (x, y, 1): the inverse of the
    // plane's map to the screen - rows and columns 1, 2 and 4 of its world, depth leaving x and y alone - through the
    // device's scale; signed so that a pixel the plane is in front of the eye at has a positive third coordinate. Null
    // when the plane is seen edge-on.
    private Matrix3x3<float>? ToOwnerPlane(Matrix4x4F world)
    {
        var scale = _renderScale;
        double a = world.M11 * scale, b = world.M12 * scale, c = world.M14;
        double d = world.M21 * scale, e = world.M22 * scale, f = world.M24;
        double g = world.M41 * scale, h = world.M42 * scale, k = world.M44;
        // The adjugate of the plane's map: its inverse up to a factor, which a point in homogeneous form does not mind.
        double g11 = e * k - f * h, g12 = c * h - b * k, g13 = b * f - c * e;
        double g21 = f * g - d * k, g22 = a * k - c * g, g23 = c * d - a * f;
        double g31 = d * h - e * g, g32 = b * g - a * h, g33 = a * e - b * d;
        var determinant = a * g11 + b * g21 + c * g31;
        var largest = System.Math.Max(System.Math.Max(System.Math.Max(System.Math.Abs(g11), System.Math.Abs(g12)),
                System.Math.Max(System.Math.Abs(g13), System.Math.Abs(g21))),
            System.Math.Max(System.Math.Max(System.Math.Abs(g22), System.Math.Abs(g23)),
                System.Math.Max(System.Math.Max(System.Math.Abs(g31), System.Math.Abs(g32)), System.Math.Abs(g33))));
        if (determinant == 0 || !double.IsFinite(determinant) || largest == 0 || !double.IsFinite(largest)) return null;

        var n = System.Math.Sign(determinant) / largest;
        return new Matrix3x3<float>((float)(g11 * n), (float)(g21 * n), (float)(g31 * n),
            (float)(g12 * n), (float)(g22 * n), (float)(g32 * n),
            (float)(g13 * n), (float)(g23 * n), (float)(g33 * n));
    }

    // A rounded clip in device pixels: its edge, or the inner edge of its stroke, for what it holds.
    private (Vector4F Box, Vector4F Radii) ClipShape(IUIComponent owner, LayoutSnapshot s, bool inner,
        Rectangle<int> fullScissor)
    {
        var world = World(owner);
        var radii = s.ClipRadii * (float)_renderScale;
        if (inner && InnerClipBox(owner, s.RenderSize, s.ClipInset, world, fullScissor) is { } box)
        {
            var stroke = (float)StrokePixels(s.ClipInset, 1, snapped: IsPlainOffset(world));
            return (box, new Vector4F(System.Math.Max(0, radii.X - stroke), System.Math.Max(0, radii.Y - stroke),
                System.Math.Max(0, radii.Z - stroke), System.Math.Max(0, radii.W - stroke)));
        }

        return (ClipBox(owner, EdgeBox(s.RenderSize, world), fullScissor), radii);
    }

    private static Rect EdgeBox(Size<double> size, Matrix4x4F world) =>
        new Rect(0, 0, size.Width, size.Height).TransformToAABB(world);

    // The box inside a stroke, in device pixels, taken off the edge's own ones as the stroke is drawn: rounded apart, the
    // two parted by a pixel at fractional scales. Null when nothing of it shows, which a shader would read as no clip at
    // all: the edge cuts then.
    private Vector4F? InnerClipBox(IUIComponent owner, Size<double> size, float inset, Matrix4x4F world,
        Rectangle<int> fullScissor)
    {
        var edge = EdgeBox(size, world);
        var plain = IsPlainOffset(world);
        var across = StrokePixels(inset, System.Math.Sqrt(world.M11 * world.M11 + world.M21 * world.M21), plain);
        var down = StrokePixels(inset, System.Math.Sqrt(world.M12 * world.M12 + world.M22 * world.M22), plain);
        var left = DevicePixels.ToDevicePixel(edge.X, _renderScale) + across;
        var top = DevicePixels.ToDevicePixel(edge.Y, _renderScale) + down;
        var right = DevicePixels.ToDevicePixel(edge.Right, _renderScale) - across;
        var bottom = DevicePixels.ToDevicePixel(edge.Bottom, _renderScale) - down;
        if (right <= left || bottom <= top) return null;

        var box = ClipBox(owner, new Rect(left / _renderScale, top / _renderScale, (right - left) / _renderScale,
            (bottom - top) / _renderScale), fullScissor);
        return box.Z > 0 && box.W > 0 ? box : null;
    }

    // As a stroke is drawn (DevicePixels.Snap): in whole pixels, never below one, under a plain offset; else as it comes.
    private double StrokePixels(float thickness, double scale, bool snapped) =>
        snapped
            ? System.Math.Max(1, DevicePixels.ToDevicePixel(thickness, _renderScale))
            : thickness * scale * _renderScale;

    private static bool IsPlainOffset(Matrix4x4F world) =>
        System.Math.Abs(world.M11 - 1) < 1e-4f && System.Math.Abs(world.M22 - 1) < 1e-4f
        && System.Math.Abs(world.M12) < 1e-4f && System.Math.Abs(world.M21) < 1e-4f;

    // A rounded clip's box in device pixels, cut to the window - but whole inside a layer drawn whole, which draws past
    // the window and would have the clip's corners come round at the window's edge.
    private Vector4F ClipBox(IUIComponent owner, Rect box, Rectangle<int> fullScissor)
    {
        if (!InsideWhole(owner))
        {
            var cut = ToClipScissor(box, fullScissor);
            return new Vector4F(cut.X, cut.Y, cut.Width, cut.Height);
        }

        var left = DevicePixels.ToDevicePixel(box.X, _renderScale);
        var top = DevicePixels.ToDevicePixel(box.Y, _renderScale);
        return new Vector4F(left, top, DevicePixels.ToDevicePixel(box.Right, _renderScale) - left,
            DevicePixels.ToDevicePixel(box.Bottom, _renderScale) - top);
    }

    private bool InsideWhole(IUIComponent c)
    {
        for (; c != null; c = ApplySnap(c).RenderParent)
        {
            if (DrawsWhole(c)) return true;
        }

        return false;
    }

    // The nearest rounded clip's slot only; outer ancestors still clip rectangularly through the scissor.
    private int RoundedClipSlot(IUIComponent c, Rectangle<int> fullScissor)
    {
        if (c == null || _transformTable == null) return -1;
        if (_clipSlotCache.TryGetValue(c, out var cached)) return cached;

        var slot = -1;
        var adorns = false;
        for (var owner = c; owner != null; owner = ApplySnap(owner).RenderParent)
        {
            var s = ApplySnap(owner);
            if (!s.ClipToBounds || (s.ClipRadii == Vector4F.Zero && !CutsOnItsPlane(owner)))
            {
                // What a layer drawn whole holds is not cut above it: its composite takes those clips.
                if (DrawsWhole(owner)) break;
                adorns |= !owner.ClippedByRenderParent;
                continue;
            }

            // What the owner paints itself - its stroke - is cut by its edge, what it holds by the stroke's inner one. An
            // adorner - a focus ring, a selection's frame - is drawn over the stroke, so the edge cuts it too.
            var inner = !ReferenceEquals(owner, c) && !adorns && s.ClipInset > 0;
            slot = _transformTable.AcquireClipSlot(owner.RenderId, inner);
            _clipShapeCache[c] = WriteClipSlot(owner, s, inner, slot, fullScissor);
            (inner ? _innerClipOwners : _clipOwners)[owner] = slot;   // so a replayed frame can refresh it
            break;
        }

        // Grown into this frame's buffer; without a device to grow it, a slot the shader cannot reach would be indexed out
        // of the allocation, which this device answers with a lost device rather than a wrong pixel.
        KeepSlotLive(_frameDevice, slot);
        if (slot >= 0 && !_transformTable.IsSlotLive(slot)) slot = -1;

        _clipSlotCache[c] = slot;
        return slot;
    }

    /// <summary>The rounded clip as a SHAPE (device px), for a per-unit draw that takes it as a uniform instead of
    /// reading the table by slot. Zero size = no clip. Asks the slot walk above so both answers come from one place.
    /// A slot the shader could not reach also answers "no clip" here, exactly as it does there.</summary>
    private (Vector4F Box, Vector4F Radii) RoundedClipShape(IUIComponent c, Rectangle<int> fullScissor)
    {
        var slot = RoundedClipSlot(c, fullScissor);
        return slot >= 0 && _clipShapeCache.TryGetValue(c, out var shape) ? shape : default;
    }

    /// <summary>The rounded clip that cuts <paramref name="held"/>, laid down on <paramref name="holder"/>: the holder's
    /// inner one where it has a stroke, unless it adorns the holder.</summary>
    private (Vector4F Box, Vector4F Radii) RoundedClipShapeOn(IUIComponent holder, IUIComponent held,
        Rectangle<int> fullScissor)
    {
        var s = ApplySnap(holder);
        return s.ClipInset > 0 && held.ClippedByRenderParent
            ? ClipShape(holder, s, inner: true, fullScissor)
            : RoundedClipShape(holder, fullScissor);
    }

    // The nearest ClipToBounds ancestor-or-self, or null. Segments group by this owner, not by the resulting rect, since
    // a replay re-derives the scissor from its one owner.
    private IUIComponent ClipOwnerOf(IUIComponent c)
    {
        if (c == null) return null;
        if (_clipOwnerCache.TryGetValue(c, out var cached)) return cached;

        var s = ApplySnap(c);
        // An adorner takes its clip from the viewports above its TARGET (see AdornerClip), which no single ancestor
        // names - so it is its own group rather than being merged with anything.
        // A layer drawn whole stops the clip chain too (see CumulativeClip): its subtree is cut by nothing above it.
        var owner = s.ClipToBounds || DrawsWhole(c) ? c
            : !c.ClippedByRenderParent && s.RenderParent != null ? c
            : ClipOwnerOf(s.RenderParent);

        _clipOwnerCache[c] = owner;
        return owner;
    }

    private readonly Dictionary<IUIComponent, IUIComponent> _clipOwnerCache = new();

    private Rect? CumulativeClip(IUIComponent c)
    {
        if (c == null) return null;
        if (_clipCache.TryGetValue(c, out var cached)) return cached;
        var s = ApplySnap(c);
        // An adorner skips its TARGET's own clip and, above it, obeys only the VIEWPORTS - see ClippedByRenderParent.
        // A layer drawn whole holds itself and its subtree cut by its own clip only; see LaidDownClip. So does the texture
        // of an element drawn as a raster while it is drawn, which holds it wherever the window is; drawn from its shapes,
        // it is cut as anything else.
        if (DrawsWhole(c) || ReferenceEquals(_rasterRun?.Element, c))
        {
            var own = OwnClip(c);
            _clipCache[c] = own;
            return own;
        }

        var parentClip = c.ClippedByRenderParent || s.RenderParent == null
            ? CumulativeClip(s.RenderParent)
            : AdornerClip(ApplySnap(s.RenderParent).RenderParent, c);
        var result = parentClip;
        // A clip turned in depth stays in the scissor as the box around its trapezoid - cutting nothing it shows - for
        // what a nearer clip takes the slot from; the slot cuts it exactly on its plane.
        if (s.ClipToBounds)
        {
            var rect = new Rect(0, 0, s.RenderSize.Width, s.RenderSize.Height).TransformToAABB(World(c));
            result = parentClip is { } p ? p.Intersect(rect) : rect;
        }
        _clipCache[c] = result;
        return result;
    }

    // Where a layer drawn whole is laid down: its own clip and every one above it.
    private Rect? LaidDownClip(IUIComponent layer)
    {
        var own = OwnClip(layer);
        var above = CumulativeClip(ApplySnap(layer).RenderParent);
        return own is { } o ? above is { } a ? a.Intersect(o) : o : above;
    }

    private Rect? OwnClip(IUIComponent c)
    {
        var s = ApplySnap(c);
        return s.ClipToBounds ? new Rect(0, 0, s.RenderSize.Width, s.RenderSize.Height).TransformToAABB(World(c)) : null;
    }

    private Rect? AdornerClip(IUIComponent node, IUIComponent adorner)
    {
        var standoff = (adorner as Controls.Adorners.Adorner)?.ClipStandoff ?? 0;
        var reach = standoff > 0
            ? new Rect(-standoff, -standoff, standoff * 2, standoff * 2).TransformToAABB(World(adorner))
            : default;

        Rect? result = null;
        for (var n = node; n != null; n = ApplySnap(n).RenderParent)
        {
            var s = ApplySnap(n);
            if (!s.ClipToBounds || !n.ClipsAdorners)
            {
                continue;
            }

            var rect = new Rect(0, 0, s.RenderSize.Width, s.RenderSize.Height).TransformToAABB(World(n));
            if (standoff > 0)
            {
                rect = new Rect(rect.X - reach.Width / 2, rect.Y - reach.Height / 2,
                    rect.Width + reach.Width, rect.Height + reach.Height);
            }

            result = result is { } r ? r.Intersect(rect) : rect;
        }

        return result;
    }
}


