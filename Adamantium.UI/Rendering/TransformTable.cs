using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.Rendering;

// GPU transform table: one world matrix per motion node, read by slot index in the vertex shader, so moving a node is
// one 64-byte write. One copy per frame in flight, caught up lazily, so writes never hit memory a frame still reads.
internal sealed class TransformTable
{
    private const int InitialCapacity = 256;

    // One entry: the node's world matrix and its alpha, sharing one device address, slot, lifetime and catch-up.
    [StructLayout(LayoutKind.Sequential, Size = SlotStride)]
    internal struct NodeSlot
    {
        public Matrix4x4F World;
        public Vector4F Params;   // X = alpha (1 = opaque); YZW reserved. Pads the record to 16-byte alignment.
    }

    private const int SlotStride = 80;

    private NodeSlot[] _cpu = NewSlots(InitialCapacity);

    private int[] _version = new int[InitialCapacity];   // content version of each slot, bumped on every real change
    private int[][] _uploaded;                           // per copy: the version each slot was last sent with
    // One BUFFER per copy, not one buffer holding all copies at different offsets. Same guarantee either way, but a
    // separate allocation is what makes "is this buffer being rewritten before the pipeline drained?" answerable per
    // copy - with a shared allocation every writer looks like it is rewriting the same buffer every frame.
    private Buffer<NodeSlot>[] _gpu;
    private int _gpuCapacity;                            // slots per copy
    private int _copies;                                 // = MaxFramesInFlight
    private int _current;                                // copy this frame writes and draws from
    private int _count;
    private readonly Stack<int> _free = new();
    private readonly Dictionary<Guid, int> _slotByNode = new();   // motion node (component RenderId) -> slot
    private readonly Dictionary<(Guid Owner, int Key), int> _opacitySlotByOwner = new();   // fade root (RenderId, shared key or -1) -> opacity slot

    // The element's OWN opacity, kept apart from the composed value the shader reads: re-composing a subtree needs both,
    // and the slot record has room for one.
    private float[] _ownAlpha = NewOwnAlpha(InitialCapacity);

    // Fade slot -> the fade slots that inherit from it. Only elements that actually fade own a slot, so this tree is
    // tiny however large the element tree is - which is what makes composing on the CPU cheaper than a shader walk.
    private readonly Dictionary<int, List<int>> _fadeChildren = new();

    /// <summary>Device address of THIS FRAME's copy for the shader's BDA fetch. Valid after <see cref="EnsureResources"/>;
    /// re-read every frame (the copy moves, and a reallocation moves the whole buffer). The batch collectors push it as a
    /// constant on every draw, so a changing address costs nothing.</summary>
    public ulong DeviceAddress => _gpu == null ? 0 : _gpu[_current].GetDeviceAddress();

    /// <summary>Bumped on every matrix that ACTUALLY changed. A replay records this value with its op stream; if it has
    /// moved by the time the stream is re-issued, that frame is drawing instances baked against older matrices.</summary>
    public ulong MatrixVersion { get; private set; }

    /// <summary>The version of matrix writes that did NOT come from the compositor. A recorded op stream survives a
    /// compositor move - the batches read their slot matrix LIVE and the composited per-unit draws are re-pointed at
    /// replay - but it does NOT survive a LAYOUT move, which is baked into the ops themselves. Comparing the two versions
    /// separately is what lets one spinning loader keep animating without forcing the whole window to re-record.</summary>
    public ulong LayoutMatrixVersion { get; private set; }

    /// <summary>Set while the COMPOSITOR is writing (its own matrices for this frame), so those writes do not count as
    /// layout movement.</summary>
    public bool CompositedWrite { get; set; }

    /// <summary>Allocated slot count / GPU capacity (diagnostics).</summary>
    public int SlotCount => _count;

    /// <summary>Slots held right now: allocated minus the free list (diagnostics).</summary>
    public int LiveSlotCount => _count - _free.Count;
    public int GpuCapacity => _gpuCapacity;

    /// <summary>Reserves <paramref name="extraSlots"/> before <see cref="EnsureResources"/> sizes the buffer, so large
    /// clone runs never index past it.</summary>
    public void Reserve(int extraSlots)
    {
        var needed = _count + extraSlots;
        if (needed <= _cpu.Length) return;

        var length = _cpu.Length;
        while (length < needed) length *= 2;

        var was = _cpu.Length;
        Array.Resize(ref _cpu, length);
        Array.Resize(ref _version, length);
        InitSlots(_cpu, was, length);
        GrowOwnAlpha(length);
    }

    /// <summary>Picks this frame's copy, (re)creates the buffer when capacity outgrew it and catches that copy up with
    /// the changes it missed. Called as a frame begins, and again within it when slots were handed out past the buffer:
    /// the replaced buffers are released only once no frame reads them, so draws recorded before stay valid.</summary>
    public void EnsureResources(IGraphicsDevice device)
    {
        var copies = (int)Math.Max(1, device.MaxFramesInFlight);
        if (_gpu == null || _gpuCapacity < _cpu.Length || _copies != copies)
        {
            // The new copies first: the GPU out of memory, the old ones stay and the next frame asks again.
            var capacity = _cpu.Length;
            var made = GpuRing.Make(copies, _ =>
                Adamantium.Graphics.Buffer.New<NodeSlot>(device, (uint)capacity,
                    BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress,
                    MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.DeviceLocal));

            // Never Dispose here: frames still in flight are reading this buffer. Hand it to the device's deferred queue,
            // which drains it a full pipeline lap later.
            if (_gpu != null)
            {
                foreach (var buffer in _gpu)
                {
                    if (buffer != null) device.AddToDeferDisposeQueue(buffer);
                }
            }
            _copies = copies;
            _gpu = made;
            _gpuCapacity = capacity;
            _uploaded = new int[_copies][];
            for (var i = 0; i < _copies; i++)
            {
                _uploaded[i] = new int[_gpuCapacity];
                Array.Fill(_uploaded[i], -1);   // nothing in a fresh buffer matches any version
            }
        }

        _current = (int)(device.CurrentFrame % (uint)_copies);
        CatchUpCurrentCopy();
    }

    // Re-send the slots this copy last saw at an older version. On a still frame nothing differs and nothing is sent;
    // after a scroll each of the other copies re-sends the handful of slots that moved, once.
    private void CatchUpCurrentCopy()
    {
        var uploaded = _uploaded[_current];
        for (var slot = 0; slot < _count; slot++)
        {
            if (uploaded[slot] == _version[slot]) continue;
            Upload(slot);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Upload(int slot)
    {
        // Matrix and alpha travel together - one record, one write, one address.
        _gpu[_current].SetData(_cpu.AsSpan(slot, 1), (uint)(slot * SlotStride));
        _uploaded[_current][slot] = _version[slot];
    }

    /// <summary>Sets the element's own opacity and re-composes effective alpha here and on fade slots below, so shaders
    /// read one composed value.</summary>
    public void SetAlpha(IGraphicsDevice device, int slot, float alpha)
    {
        if (_ownAlpha[slot] == alpha && _cpu[slot].Params.X == Compose(slot, alpha)) return;

        _ownAlpha[slot] = alpha;
        Recompose(device, slot);
    }

    private float Compose(int slot, float own)
    {
        var parent = (int)_cpu[slot].Params.Y;
        return parent >= 0 ? own * _cpu[parent].Params.X : own;
    }

    // Write this slot's effective alpha, then every fade slot that inherits from it. Depth-first over the fade tree.
    private void Recompose(IGraphicsDevice device, int slot)
    {
        var effective = Compose(slot, _ownAlpha[slot]);
        if (_cpu[slot].Params.X != effective)
        {
            _cpu[slot].Params.X = effective;
            _version[slot]++;

            // The MATRIX versions are deliberately NOT bumped. They exist to tell a recorded op stream that the
            // transforms under it moved, and an alpha is not a transform: the instances are unchanged and the shader
            // reads this value live. Counting it made every step of a fade declare the stream stale, so each one fell
            // back to a full walk - the drag ran at 16 fps with `why=3` (transform-dirty) on every heavy frame.
            if (_gpu != null && slot < _gpuCapacity && _uploaded[_current][slot] != _version[slot]) Upload(slot);
        }

        if (!_fadeChildren.TryGetValue(slot, out var children)) return;
        foreach (var child in children) Recompose(device, child);
    }

    private static NodeSlot[] NewSlots(int length)
    {
        var slots = new NodeSlot[length];
        InitSlots(slots, 0, length);
        return slots;
    }

    // The own-alpha array shadows the slot array one-for-one, so it grows with it - said here, next to the slot growth
    // it mirrors, because the table grows from two places and a mirror that misses one of them reads a stale alpha.
    private void GrowOwnAlpha(int to)
    {
        if (_ownAlpha.Length >= to) return;

        var was = _ownAlpha.Length;
        Array.Resize(ref _ownAlpha, to);
        Array.Fill(_ownAlpha, 1f, was, to - was);
    }

    private static float[] NewOwnAlpha(int length)
    {
        var own = new float[length];
        Array.Fill(own, 1f);
        return own;
    }

    // What a slot MEANS before anyone writes it: opaque, and rooted (no parent to inherit alpha from). Said in one place
    // because there are three that hand out fresh slots, and the first time this state lived in three copies one of them
    // was missed - every slot past the initial capacity came out fully transparent while its element still answered the
    // mouse. A second field in the same record would be the same bug again, three times over.
    private static void InitSlots(NodeSlot[] slots, int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            slots[i].Params.X = 1f;    // composed alpha (own x every fade root above)
            slots[i].Params.Y = -1f;   // parent opacity slot: none
        }
    }

    /// <summary>The opacity slot for <paramref name="ownerId"/>, allocated if needed; separate from transform slots,
    /// which a whole subtree shares.</summary>
    public int AcquireOpacitySlot(Guid ownerId) => AcquireOpacitySlot(ownerId, -1);

    /// <summary>One of the opacity slots the drawn copies of <paramref name="ownerId"/> share (see RenderClones),
    /// allocated if needed; <paramref name="key"/> -1 is the element's own.</summary>
    public int AcquireOpacitySlot(Guid ownerId, int key)
    {
        if (_opacitySlotByOwner.TryGetValue((ownerId, key), out var slot)) return slot;

        slot = AcquireFreeSlot();

        // A slot off the FREE LIST still carries whatever its previous owner left in it. Taken as-is, the element
        // inherits a stranger's alpha and comes out half-transparent for no reason traceable to itself - the thumbs.
        // Fresh slots get this from InitSlots; a recycled one has to be told again, here, at the one door it comes in by.
        _ownAlpha[slot] = 1f;
        _cpu[slot].Params.X = 1f;
        _cpu[slot].Params.Y = -1f;
        _version[slot]++;

        // ...and the copy this frame draws from: it was brought up to date before the slot was handed out, so a draw this
        // frame would read the stranger's alpha there - none, at worst - until the next frame caught up.
        if (_gpu != null && slot < _gpuCapacity) Upload(slot);

        _opacitySlotByOwner[(ownerId, key)] = slot;
        return slot;
    }

    public bool TryGetOpacitySlot(Guid ownerId, out int slot) => _opacitySlotByOwner.TryGetValue((ownerId, -1), out slot);

    /// <summary>The alpha the copy this frame draws from holds for <paramref name="slot"/>, read back - for tests.</summary>
    internal float DrawnAlphaAt(int slot) =>
        _gpu == null || slot >= _gpuCapacity ? float.NaN : _gpu[_current].GetData<NodeSlot>()[slot].Params.X;

    /// <summary>The alpha a slot carries RIGHT NOW, chain already folded in - the same number the shaders read. For the
    /// draws that cannot read the table themselves: a per-unit overlay (a stroke, a fringe) is re-issued by the CPU on
    /// every replayed frame, so it can simply ask here instead of being re-baked when an ancestor fades. A slot of -1
    /// (nothing above this element fades) answers 1.</summary>
    public float AlphaAt(int slot) => slot >= 0 && slot < _count ? _cpu[slot].Params.X : 1f;

    /// <summary>Is this slot inside THIS FRAME's GPU buffer? A slot allocated after <see cref="EnsureResources"/> sized
    /// the buffer is not there until it runs again, and a shader that indexes by it reads past the allocation - which
    /// this device answers with DEVICE LOST, not with a wrong pixel. Callers that hand a slot INDEX to a shader have to
    /// ask, and grow the buffer when the answer is no; the ones that only write a value do not.</summary>
    public bool IsSlotLive(int slot) => _gpu != null && slot >= 0 && slot < _gpuCapacity;

    /// <summary>Releases an element's opacity slot (it stopped being a fade root, or left the tree).</summary>
    public void ReleaseOpacitySlot(Guid ownerId) => ReleaseOpacitySlot(ownerId, -1);

    /// <summary>Releases one of the opacity slots the drawn copies of <paramref name="ownerId"/> share; -1 is the
    /// element's own.</summary>
    public void ReleaseOpacitySlot(Guid ownerId, int key)
    {
        if (!_opacitySlotByOwner.Remove((ownerId, key), out var slot)) return;

        var parent = (int)_cpu[slot].Params.Y;
        if (parent >= 0 && _fadeChildren.TryGetValue(parent, out var siblings)) siblings.Remove(slot);
        _fadeChildren.Remove(slot);

        _cpu[slot].Params.X = 1f;
        _cpu[slot].Params.Y = -1f;
        _ownAlpha[slot] = 1f;
        _version[slot]++;
        _free.Push(slot);
    }

    /// <summary>Points one opacity slot at the next one UP the chain (-1 = none). Structure, not value: this changes when
    /// the TREE changes, never when a fade plays, which is what keeps an animation down to a few writes.</summary>
    public void SetOpacityParent(IGraphicsDevice device, int slot, int parentSlot)
    {
        var was = (int)_cpu[slot].Params.Y;
        if (was == parentSlot) return;

        if (was >= 0 && _fadeChildren.TryGetValue(was, out var old)) old.Remove(slot);
        _cpu[slot].Params.Y = parentSlot;
        _version[slot]++;   // the record changed; the MATRIX versions do not - see Recompose
        if (parentSlot >= 0)
        {
            if (!_fadeChildren.TryGetValue(parentSlot, out var kids)) _fadeChildren[parentSlot] = kids = [];
            kids.Add(slot);
        }

        // The link decides what the alpha composes FROM, so the value it produces is no longer the one on record.
        Recompose(device, slot);
    }

    /// <summary>The slot for <paramref name="nodeId"/>, allocating one if needed (from the free-list, else grown).</summary>
    public int AcquireSlot(Guid nodeId)
    {
        if (_slotByNode.TryGetValue(nodeId, out var slot)) return slot;
        if (_free.Count > 0) slot = _free.Pop();
        else
        {
            slot = _count++;
            if (_count > _cpu.Length) Grow();
        }
        _slotByNode[nodeId] = slot;
        return slot;
    }


    // ---- CLIP SLOTS ---------------------------------------------------------------------------------------------
    // Rounded clips travel in slots: matrix row 0 = rect in device px, row 1 = radii; Params.X marks a clip.
    // An owner with a stroke has two: its edge, and the inner one for what it holds.
    private readonly System.Collections.Generic.Dictionary<Guid, int> _clipSlotByOwner = new();
    private readonly System.Collections.Generic.Dictionary<Guid, int> _innerClipSlotByOwner = new();

    public int AcquireClipSlot(Guid ownerId, bool inner = false)
    {
        var slots = inner ? _innerClipSlotByOwner : _clipSlotByOwner;
        if (slots.TryGetValue(ownerId, out var slot)) return slot;

        slot = AcquireFreeSlot();
        _cpu[slot].Params.X = 0f;   // a recycled slot carries a stranger's clip until the first SetClip
        _version[slot]++;
        slots[ownerId] = slot;
        return slot;
    }

    public void ReleaseClipSlot(Guid ownerId, bool inner = false)
    {
        var slots = inner ? _innerClipSlotByOwner : _clipSlotByOwner;
        if (!slots.Remove(ownerId, out var slot)) return;

        _cpu[slot].Params.X = 0f;
        _version[slot]++;
        _free.Push(slot);
    }

    /// <summary>The clip's rectangle and corner radii, both in DEVICE pixels - the space a fragment's own position is
    /// already in, so the shader needs no matrix to compare them.</summary>
    public void SetClip(IGraphicsDevice device, int slot, Vector4F rect, Vector4F radii)
    {
        ref var s = ref _cpu[slot];
        if (s.World.M11 == rect.X && s.World.M12 == rect.Y && s.World.M13 == rect.Z && s.World.M14 == rect.W
            && s.World.M21 == radii.X && s.World.M22 == radii.Y && s.World.M23 == radii.Z && s.World.M24 == radii.W
            && s.Params.X == 1f && s.Params.Y == 0f)
        {
            if (_gpu != null && slot < _gpuCapacity && _uploaded[_current][slot] != _version[slot]) Upload(slot);
            return;
        }

        s.World.M11 = rect.X; s.World.M12 = rect.Y; s.World.M13 = rect.Z; s.World.M14 = rect.W;
        s.World.M21 = radii.X; s.World.M22 = radii.Y; s.World.M23 = radii.Z; s.World.M24 = radii.W;
        s.Params.X = 1f;
        s.Params.Y = 0f;
        _version[slot]++;

        if (_gpu == null || slot >= _gpuCapacity) return;
        if (_uploaded[_current][slot] != _version[slot]) Upload(slot);
    }

    /// <summary>A clip whose owner is turned in depth: its rectangle and corner radii in the OWNER's units, and the matrix
    /// that takes a device pixel to the owner's plane - rows 2 and 3 and <c>Params.Z</c> hold its nine numbers, row by
    /// row, for local = M (x, y, 1). <c>Params.Y</c> = 1 marks it: the shader cuts on the owner's plane, where the clip is
    /// a rectangle, not on the screen, where it is a trapezoid.</summary>
    public void SetProjectiveClip(IGraphicsDevice device, int slot, Vector4F rect, Vector4F radii, Matrix3x3<float> toLocal)
    {
        ref var s = ref _cpu[slot];
        if (s.Params.X == 1f && s.Params.Y == 1f
            && s.World.M11 == rect.X && s.World.M12 == rect.Y && s.World.M13 == rect.Z && s.World.M14 == rect.W
            && s.World.M21 == radii.X && s.World.M22 == radii.Y && s.World.M23 == radii.Z && s.World.M24 == radii.W
            && s.World.M31 == toLocal.M11 && s.World.M32 == toLocal.M12 && s.World.M33 == toLocal.M13
            && s.World.M34 == toLocal.M21 && s.World.M41 == toLocal.M22 && s.World.M42 == toLocal.M23
            && s.World.M43 == toLocal.M31 && s.World.M44 == toLocal.M32 && s.Params.Z == toLocal.M33)
        {
            if (_gpu != null && slot < _gpuCapacity && _uploaded[_current][slot] != _version[slot]) Upload(slot);
            return;
        }

        s.World.M11 = rect.X; s.World.M12 = rect.Y; s.World.M13 = rect.Z; s.World.M14 = rect.W;
        s.World.M21 = radii.X; s.World.M22 = radii.Y; s.World.M23 = radii.Z; s.World.M24 = radii.W;
        s.World.M31 = toLocal.M11; s.World.M32 = toLocal.M12; s.World.M33 = toLocal.M13; s.World.M34 = toLocal.M21;
        s.World.M41 = toLocal.M22; s.World.M42 = toLocal.M23; s.World.M43 = toLocal.M31; s.World.M44 = toLocal.M32;
        s.Params.X = 1f;
        s.Params.Y = 1f;
        s.Params.Z = toLocal.M33;
        _version[slot]++;

        if (_gpu == null || slot >= _gpuCapacity) return;
        if (_uploaded[_current][slot] != _version[slot]) Upload(slot);
    }

    // ---- EFFECT SLOTS ---------------------------------------------------------------------------------------------
    // A text's glyph effects, one slot each, chained (see Adamantium.Graphics.Fonts.GlyphEffect.ToSlot).
    private readonly Dictionary<int, Guid> _effectSlotOwner = new();

    public bool HasEffectSlots => _effectSlotOwner.Count > 0;

    /// <summary>A slot for one glyph effect of <paramref name="ownerId"/>'s text; an owner takes as many as its text has
    /// effects.</summary>
    public int AcquireEffectSlot(Guid ownerId)
    {
        var slot = AcquireFreeSlot();
        _cpu[slot] = default;
        _version[slot]++;
        _effectSlotOwner[slot] = ownerId;
        return slot;
    }

    public void ReleaseEffectSlot(int slot)
    {
        if (!_effectSlotOwner.Remove(slot)) return;

        InitSlots(_cpu, slot, slot + 1);
        _version[slot]++;
        _free.Push(slot);
    }

    /// <summary>Writes one glyph effect as <see cref="Adamantium.Graphics.Fonts.GlyphEffect.ToSlot"/> lays it out. Like
    /// a clip, not a matrix: the shaders read it live, so a recorded op stream survives it. Written when a packet is
    /// applied, before this frame's copy is picked, so it reaches the GPU at the next <see cref="EnsureResources"/> - the
    /// copy picked now may still be read by a frame in flight.</summary>
    public void SetEffect(int slot, in Matrix4x4F rows, in Vector4F color)
    {
        ref var s = ref _cpu[slot];
        if (!SameBytes(s.World, rows) || s.Params != color)
        {
            s.World = rows;
            s.Params = color;
            _version[slot]++;
        }
    }

    private int AcquireFreeSlot()
    {
        if (_free.Count > 0) return _free.Pop();

        var slot = _count++;
        if (_count > _cpu.Length) Grow();

        return slot;
    }

    // Doubles the table. Growth lived in TWO places, and only one of them made the new slots OPAQUE - so every slot past
    // the initial capacity came out of the other one with alpha 0 and drew its element fully transparent, while the
    // element still answered the mouse. The fill starts at the OLD length, not at _count: the slot being handed out right
    // now IS the first of the new range, and starting a step later left exactly it invisible.
    private void Grow()
    {
        var was = _cpu.Length;
        Array.Resize(ref _cpu, was * 2);   // the GPU side follows at the next EnsureResources - within this frame when asked
        Array.Resize(ref _version, _cpu.Length);
        InitSlots(_cpu, was, _cpu.Length);
        GrowOwnAlpha(_cpu.Length);
    }

    /// <summary>Releases a promoted node's slot back to the pool (its instances re-point to an ancestor slot first).</summary>
    public void ReleaseSlot(Guid nodeId)
    {
        if (!_slotByNode.Remove(nodeId, out var slot)) return;
        _free.Push(slot);
    }

    public bool TryGetSlot(Guid nodeId, out int slot) => _slotByNode.TryGetValue(nodeId, out slot);

    /// <summary>What each slot is held for right now and by whom, for the frame verifier: matrices, opacities and clips
    /// share one table and one free list, so an index kept past its release reads a stranger's record.</summary>
    internal Dictionary<int, (SlotUse Use, Guid Owner)> DescribeSlots()
    {
        var uses = _describedSlots;
        uses.Clear();
        foreach (var slot in _free) uses[slot] = (SlotUse.Free, Guid.Empty);
        foreach (var (node, slot) in _slotByNode) uses[slot] = (SlotUse.Matrix, node);
        foreach (var (owner, slot) in _opacitySlotByOwner) uses[slot] = (SlotUse.Opacity, owner.Owner);
        foreach (var (owner, slot) in _clipSlotByOwner) uses[slot] = (SlotUse.Clip, owner);
        foreach (var (owner, slot) in _innerClipSlotByOwner) uses[slot] = (SlotUse.Clip, owner);
        foreach (var (slot, owner) in _effectSlotOwner) uses[slot] = (SlotUse.Effect, owner);
        return uses;
    }

    /// <summary>Whether <paramref name="slot"/> is the owner's inner clip, for the frame verifier.</summary>
    internal bool IsInnerClip(Guid ownerId, int slot) =>
        _innerClipSlotByOwner.TryGetValue(ownerId, out var inner) && inner == slot;

    /// <summary>The matrix a shader reads from <paramref name="slot"/>, for the frame verifier.</summary>
    internal Matrix4x4F MatrixAt(int slot) => slot >= 0 && slot < _count ? _cpu[slot].World : Matrix4x4F.Identity;

    /// <summary>Whether <paramref name="slot"/> holds a clip cut on its owner's plane: its rectangle is in the owner's
    /// units, not device pixels.</summary>
    internal bool IsPlaneClip(int slot) => slot >= 0 && slot < _count && _cpu[slot].Params.Y == 1f;

    /// <summary>The clip rectangle (device px) a shader reads from <paramref name="slot"/>, for the frame verifier.</summary>
    internal Vector4F ClipBoxAt(int slot)
    {
        if (slot < 0 || slot >= _count) return default;
        ref var s = ref _cpu[slot];
        return new Vector4F(s.World.M11, s.World.M12, s.World.M13, s.World.M14);
    }

    private readonly Dictionary<int, (SlotUse, Guid)> _describedSlots = new();

    internal enum SlotUse
    {
        Free,
        Matrix,
        Opacity,
        Clip,
        Effect
    }

    /// <summary>Hands back every slot but the identity one, each as a fresh slot: for a cache that drops a whole tree at
    /// once, whose nodes never detach to release their slots one by one.</summary>
    public void ReleaseAll()
    {
        var hasIdentity = _slotByNode.TryGetValue(Guid.Empty, out var identity);

        _slotByNode.Clear();
        _clipSlotByOwner.Clear();
        _innerClipSlotByOwner.Clear();
        _opacitySlotByOwner.Clear();
        _effectSlotOwner.Clear();
        _fadeChildren.Clear();
        _free.Clear();

        InitSlots(_cpu, 0, _count);
        Array.Fill(_ownAlpha, 1f, 0, _count);
        for (var slot = _count - 1; slot >= 0; slot--)
        {
            if (hasIdentity && slot == identity)
            {
                continue;
            }

            _version[slot]++;
            _free.Push(slot);
        }

        if (hasIdentity)
        {
            _slotByNode[Guid.Empty] = identity;
        }
    }

    /// <summary>Writes a node's world matrix into this frame's copy; unchanged matrices write nothing.</summary>
    public void SetMatrix(IGraphicsDevice device, int slot, in Matrix4x4F world)
    {
        if (!SameBytes(_cpu[slot].World, world))
        {
            // Record the value FIRST, always. A slot allocated past the current buffer (the table grew mid-frame; the GPU
            // side follows at the next EnsureResources) still has to keep its matrix and bump its version, or the catch-up
            // that runs after the reallocation sees "already up to date" and the node draws with a stale matrix - which is
            // every node past slot 256 the first time a long tab strip pushes the table over its initial capacity.
            _cpu[slot].World = world;
            _version[slot]++;
            MatrixVersion++;
            if (!CompositedWrite) LayoutMatrixVersion++;
        }

        if (_gpu == null || slot >= _gpuCapacity) return;   // no GPU room yet: the next EnsureResources sends it
        if (_uploaded[_current][slot] != _version[slot]) Upload(slot);
    }

    // BYTEWISE, not Matrix4x4F.Equals: that one compares NearEqual, so a sub-pixel scroll step would read as "unchanged"
    // and the write would be skipped - the node would freeze on screen until the step grew past the tolerance.
    private static bool SameBytes(in Matrix4x4F a, in Matrix4x4F b)
        => MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in a), 1))
            .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in b), 1)));

    /// <summary>Drops everything (device loss / cache reset).</summary>
    public void Dispose()
    {
        if (_gpu != null)
        {
            foreach (var buffer in _gpu)
            {
                buffer?.Dispose();
            }
        }
        _gpu = null;
        _gpuCapacity = 0;
        _copies = 0;
        _current = 0;
        _uploaded = null;
        _count = 0;
        _free.Clear();
        _slotByNode.Clear();
        _effectSlotOwner.Clear();
    }
}
