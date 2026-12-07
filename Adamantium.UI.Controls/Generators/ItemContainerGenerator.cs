using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls.Generators;

/// <summary>Maps an <see cref="ItemsControl"/>'s items to UI containers by index. A container is a pure projection of its
/// item: state that must survive recycling lives on the item, never on the container.</summary>
public class ItemContainerGenerator
{
    private readonly ItemsControl _owner;
    private readonly Dictionary<int, IUIComponent> _byIndex = new();
    private readonly Dictionary<IUIComponent, int> _indexByContainer = new();
    private readonly List<IUIComponent> _recyclePool = [];

    // Membership mirror of _recyclePool: List<T>.Contains is a linear re-read, and the pool is unbounded, so the
    // duplicate guard in ReclaimDetached was quadratic in the pool depth. Written only through PoolPush/PoolPop/PoolClear.
    private readonly HashSet<IUIComponent> _pooledSet = new();

    // Containers whose index mapping was dropped and not re-taken, and those that took one. HideUnmappedContainers and
    // the panel's arrange loop used to look for these by reading EVERY child on EVERY pass (measured at 130-205 thousand
    // reads a second, finding nothing); recording them where the mapping changes makes both O(what changed).
    private readonly HashSet<IUIComponent> _unmapped = new();
    private readonly List<IUIComponent> _unmappedDrainBuf = new();
    private readonly HashSet<IUIComponent> _newlyMapped = new();
    private readonly List<IUIComponent> _newlyMappedDrainBuf = new();

    private readonly HashSet<IUIComponent> _generated = new();   // containers we created (recyclable); item-is-own are not

    // Items that are their own containers the panel hid out of its window: only those it shows again. Such an item's
    // visibility is otherwise its author's - a menu row bound to hide itself was shown by being laid out.
    private readonly HashSet<IUIComponent> _parkedOwnItems = new(ReferenceEqualityComparer.Instance);
    private readonly List<IUIComponent> _donorBuf = new();       // reused across SetWindow calls - zero per-scroll-frame alloc
    private readonly List<int> _outKeysBuf = new();
    private readonly List<IUIComponent> _surplusBuf = new();

    private readonly List<int> _pendingBuf = new();              // in-window slots deferred this pass (budget spent) - skeletons
    private int _lastWindowFirst;                                // previous window start - fallback direction on a far jump
    private readonly List<int> _bindOrderBuf = new();            // missing slots in nearest-to-realized-first bind order
    private List<int> _waveBuf = new();                          // current expansion layer (swapped with next - not readonly)
    private List<int> _nextWaveBuf = new();
    private bool[] _reachedBuf = [];                             // per-window-slot visited marks for the expansion
    private IUIComponent _held;

    public ItemContainerGenerator(ItemsControl owner)
    {
        _owner = owner;
    }

    /// <summary>Keeps <paramref name="container"/> realized, with its index, while that index is outside the window - the
    /// tab a drag carries past the visible part of its strip, which would otherwise be parked from under the pointer.
    /// Null lets it go; the next window then treats it as any other.</summary>
    public void Hold(IUIComponent container) => _held = container;

    private void PoolPush(IUIComponent container)
    {
        if (_pooledSet.Add(container))
        {
            _owner.LetGoOfFocus(container);
            _recyclePool.Add(container);
            // Out of the tree, but waiting to be re-bound to another item - not dead. Saying so is what keeps a
            // teardown from releasing a container that is about to be handed straight back out.
            (container as Core.FundamentalUIComponent)?.MarkRecycled();
        }
    }

    private IUIComponent PoolPop() => PoolTake(_recyclePool.Count - 1);

    private int PoolFitFor(object item)
    {
        for (var i = _recyclePool.Count - 1; i >= 0; i--)
        {
            if (_owner.CanReuseContainer(_recyclePool[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    private IUIComponent PoolTake(int at)
    {
        var container = _recyclePool[at];
        _recyclePool.RemoveAt(at);
        _pooledSet.Remove(container);
        (container as Core.FundamentalUIComponent)?.Revive();
        ReactivateBindings(container);
        return container;
    }

    // Parking closed this container's bindings; a rebind to the SAME item is a no-op DataContext write that would leave
    // them dead, so reopen them unconditionally.
    private static void ReactivateBindings(IUIComponent node)
    {
        Core.Data.BindingEngine.RefreshBindings(node);
        foreach (var child in node.VisualChildren) ReactivateBindings(child);
    }

    private void PoolClear()
    {
        _recyclePool.Clear();
        _pooledSet.Clear();
    }

    private void NoteUnmapped(IUIComponent container)
    {
        if (container != null)
        {
            _unmapped.Add(container);
        }
    }

    // Recorded HERE rather than in the panel's onBound callback: RealizeInWindow can bind through Realize() without that
    // callback ever firing, and a missed binding is a tile left at its old position.
    private void NoteMapped(IUIComponent container)
    {
        if (container == null)
        {
            return;
        }

        _unmapped.Remove(container);
        _newlyMapped.Add(container);
    }

    /// <summary>The containers that lost their index mapping since the last drain - the panel's candidates for parking.
    /// Returns them and forgets them: the caller parks every one it is given, so anything still wrong afterwards was
    /// unmapped AGAIN, and that re-records itself.</summary>
    public IReadOnlyList<IUIComponent> DrainUnmapped()
    {
        if (_unmapped.Count == 0)
        {
            return System.Array.Empty<IUIComponent>();
        }

        _unmappedDrainBuf.Clear();
        _unmappedDrainBuf.AddRange(_unmapped);
        _unmapped.Clear();
        return _unmappedDrainBuf;
    }

    /// <summary>The containers that took an index mapping since the last drain - the panel's incremental arrange set. An
    /// arrange that follows no rebinding gets an empty list, which is the correct answer: nothing moved.</summary>
    public IReadOnlyList<IUIComponent> DrainNewlyMapped()
    {
        if (_newlyMapped.Count == 0)
        {
            return System.Array.Empty<IUIComponent>();
        }

        _newlyMappedDrainBuf.Clear();
        _newlyMappedDrainBuf.AddRange(_newlyMapped);
        _newlyMapped.Clear();
        return _newlyMappedDrainBuf;
    }

    /// <summary>The indices currently realized (for a virtualizing panel: only the visible window).</summary>
    public IReadOnlyCollection<int> RealizedIndices => _byIndex.Keys;

    /// <summary>In-window slots the last <see cref="SetWindow(int, int, double, int, Action{IUIComponent})"/>
    /// DEFERRED because the per-frame rebind budget was spent.
    /// They have no real container yet (the panel shows a skeleton there); the next pass rebinds them. Empty when the
    /// whole window fit the budget (normal/slow scroll).</summary>
    public IReadOnlyList<int> PendingIndices => _pendingBuf;

    /// <summary>How many containers are currently realized.</summary>
    public int RealizedCount => _byIndex.Count;

    public IUIComponent ContainerFromIndex(int index) => _byIndex.GetValueOrDefault(index);

    /// <summary>Any currently-realized container, or null if none. Lets the panel sample a real item (e.g. to read the
    /// tile margin a skeleton card must mirror) without knowing which indices are realized.</summary>
    public IUIComponent AnyRealizedContainer()
    {
        foreach (var container in _byIndex.Values) return container;
        return null;
    }

    public int IndexFromContainer(IUIComponent container) =>
        container != null && _indexByContainer.TryGetValue(container, out var i) ? i : -1;

    /// <summary>Returns the (cached) container for the item at <paramref name="index"/>, creating/recycling one if needed.</summary>
    public IUIComponent Realize(int index)
    {
        if (_byIndex.TryGetValue(index, out var existing)) return existing;

        var item = _owner.Items[index];
        var container = ProduceContainer(item);
        _byIndex[index] = container;
        NoteMapped(container);
        _indexByContainer[container] = index;
        if (!ReferenceEquals(container, item))
        {
            _owner.FollowKeyboard(container, index);
            _owner.OnContainerPlaced(container, index);
        }

        return container;
    }

    /// <summary>What <paramref name="read"/> says of the container of the item at <paramref name="index"/>, without
    /// keeping one: a realized container is read as it is, an item that is its own container as written; otherwise a
    /// container is made or taken from the pool, read and pooled again. An element item that is not its own container is
    /// not taken from where it stands to be looked at: <paramref name="read"/> gets null.</summary>
    public T Inspect<T>(int index, Func<IUIComponent, T> read)
    {
        if (_byIndex.TryGetValue(index, out var existing)) return read(existing);

        var item = _owner.Items[index];
        if (item is IUIComponent element) return read(_owner.IsItemItsOwnContainer(item) ? element : null);

        var fit = PoolFitFor(item);
        var container = fit >= 0 ? PoolTake(fit) : _owner.GetContainerForItem(item);
        _generated.Add(container);
        _owner.PrepareContainer(container, item);
        try
        {
            return read(container);
        }
        finally
        {
            _owner.ClearContainer(container);
            PoolPush(container);
        }
    }

    // The next index from `index` one way, over any skipped run in one step.
    private static int StepOver(IReadOnlyList<ItemRange> skipped, int index, int direction)
    {
        var next = index + direction;
        if (skipped == null)
        {
            return next;
        }

        for (var moved = true; moved;)
        {
            moved = false;
            foreach (var range in skipped)
            {
                if (range.Contains(next))
                {
                    next = direction > 0 ? range.Last + 1 : range.First - 1;
                    moved = true;
                }
            }
        }

        return next;
    }

    private static bool IsSkipped(IReadOnlyList<ItemRange> skipped, int index)
    {
        if (skipped == null)
        {
            return false;
        }

        for (var i = 0; i < skipped.Count && skipped[i].First <= index; i++)
        {
            if (skipped[i].Contains(index))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reconciles the realized set to exactly [<paramref name="first"/>, <paramref name="last"/>], rebinding
    /// containers that left the window in place. Idempotent; returns the surplus containers when the window shrank.</summary>
    public IReadOnlyList<IUIComponent> SetWindow(int first, int last, double budgetMs = double.MaxValue, int minBinds = 0,
        Action<IUIComponent> onBound = null) => SetWindow(first, last, null, budgetMs, minBinds, onBound);

    /// <summary>As <see cref="SetWindow(int, int, double, int, Action{IUIComponent})"/>, leaving out the items of
    /// <paramref name="skipped"/> - folded groups' - as if they were outside the window; ascending, null for none.</summary>
    internal IReadOnlyList<IUIComponent> SetWindow(int first, int last, IReadOnlyList<ItemRange> skipped,
        double budgetMs = double.MaxValue, int minBinds = 0, Action<IUIComponent> onBound = null)
    {
        var budgetStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Core.Diagnostics.LayoutTrace.Count(typeof(ItemContainerGenerator), "*setwindow*");
        // 1. Unmap every realized index now outside the window; its generated container becomes a reusable donor (kept
        //    fully intact - same visual, same DataContext - until step 2 rebinds it). Item-is-own-container isn't reused.
        // Reused buffers + a plain loop (no LINQ closure/ToList): SetWindow runs every scroll frame, so the old per-call
        // Where().ToList() + two fresh Lists were the GC spikes (25-57 ms pauses) seen under scroll.
        var donors = _donorBuf;
        donors.Clear();
        _outKeysBuf.Clear();
        foreach (var (idx, realized) in _byIndex)
            if ((idx < first || idx > last || IsSkipped(skipped, idx)) && !ReferenceEquals(realized, _held)) _outKeysBuf.Add(idx);   // snapshot: can't remove from _byIndex mid-enumeration
        foreach (var idx in _outKeysBuf)
        {
            Core.Diagnostics.LayoutTrace.Count(typeof(ItemContainerGenerator), "*unmapped*");
            var container = _byIndex[idx];
            _byIndex.Remove(idx);
            NoteUnmapped(container);
            _indexByContainer.Remove(container);
            if (_generated.Contains(container)) donors.Add(container);
        }
        // Parked containers are taken one at a time below, as slots need them; draining the pool into `donors` would
        // report it as surplus again and re-park it on every measure.

        // 2. Give every in-window index without a container a donor or a fresh one. Rebinds are budgeted; slots past the
        //    budget are deferred to _pendingBuf and shown as skeletons until the next pass.
        _pendingBuf.Clear();
        var next = 0;
        var rebinds = 0;
        // Bind missing slots nearest to realized content first, so the budget always defers the far edge rather than a
        // mid-viewport strip. With nothing kept in-window (a far jump), fall back to scroll direction.
        _bindOrderBuf.Clear();
        var winSize = last - first + 1;
        if (winSize > 0)
        {
            if (_reachedBuf.Length < winSize) _reachedBuf = new bool[Math.Max(winSize, _reachedBuf.Length * 2)];
            Array.Clear(_reachedBuf, 0, winSize);
            _waveBuf.Clear();
            foreach (var idx in _byIndex.Keys)
                if (idx >= first && idx <= last) { _reachedBuf[idx - first] = true; _waveBuf.Add(idx); }
            // The steps go over the skipped items in one: a folded group of thousands costs no more than one item.
            if (_waveBuf.Count == 0)
            {
                var reverse = first < _lastWindowFirst;   // far jump: realize from the edge the content enters
                if (reverse)
                {
                    for (var at = StepOver(skipped, last + 1, -1); at >= first; at = StepOver(skipped, at, -1)) _bindOrderBuf.Add(at);
                }
                else
                {
                    for (var at = StepOver(skipped, first - 1, 1); at <= last; at = StepOver(skipped, at, 1)) _bindOrderBuf.Add(at);
                }
            }
            else
            {
                while (_waveBuf.Count > 0)
                {
                    _nextWaveBuf.Clear();
                    foreach (var idx in _waveBuf)
                    {
                        var up = StepOver(skipped, idx, -1);
                        var down = StepOver(skipped, idx, 1);
                        if (up >= first && !_reachedBuf[up - first]) { _reachedBuf[up - first] = true; _bindOrderBuf.Add(up); _nextWaveBuf.Add(up); }
                        if (down <= last && !_reachedBuf[down - first]) { _reachedBuf[down - first] = true; _bindOrderBuf.Add(down); _nextWaveBuf.Add(down); }
                    }
                    (_waveBuf, _nextWaveBuf) = (_nextWaveBuf, _waveBuf);
                }
            }
        }
        _lastWindowFirst = first;
        foreach (var i in _bindOrderBuf)
        {
            if (_byIndex.ContainsKey(i)) continue;   // stayed in the window - keep its container + binding
            if (IsSkipped(skipped, i)) continue;     // a folded group's: in the window's span, not in what it shows
            var item = _owner.Items[i];
            IUIComponent container;
            if (!_owner.TryTake(item))
            {
                container = new ContentPresenter();
            }
            else if (_owner.IsItemItsOwnContainer(item))
            {
                container = (IUIComponent)item;
                _owner.PrepareContainer(container, item);
            }
            else if (rebinds >= minBinds &&
                     System.Diagnostics.Stopwatch.GetElapsedTime(budgetStart).TotalMilliseconds >= budgetMs)
            {
                // Time budget spent (after at least minBinds, to guarantee progress): defer this slot to the next pass.
                // Time-based so an expensive burst stops early while cheap rebinds still fit many per frame.
                Core.Diagnostics.LayoutTrace.Count(typeof(ItemContainerGenerator), "*deferred*");
                _pendingBuf.Add(i);
                continue;
            }
            else if (next < donors.Count || _pooledSet.Count > 0)
            {
                Core.Diagnostics.LayoutTrace.Count(typeof(ItemContainerGenerator), "*rebound*");
                // A donor unmapped THIS pass first (it is warm and still holds a live subtree); only then a parked one
                // from the pool, whose bindings PrepareContainer re-establishes via the DataContext change.
                container = next < donors.Count ? donors[next++] : PoolPop();
                rebinds++;
                _owner.PrepareContainer(container, item);   // rebind: DataContext/content -> the new item
            }
            else
            {
                container = _owner.GetContainerForItem(item);
                _generated.Add(container);
                rebinds++;
                _owner.PrepareContainer(container, item);
                _owner.HoldContainer(container);
            }

            _byIndex[i] = container;
            NoteMapped(container);
            _indexByContainer[container] = i;
            // In-window => visible: a recycled donor parked as surplus was Collapsed and now holds a new item, so re-show
            // it (keeps the panel's IsMeasureValid-only skip correct + stops a rebound tile silently going missing). Guard
            // the set: an out-of-window donor reused in place is ALREADY Visible, and Visibility set would otherwise
            // re-propagate down its whole subtree every rebind on the scroll hot path.
            ShowInWindow(container);
            // Attach + MEASURE this tile now, INSIDE the time budget (via the panel's callback): a rebind is cheap but the
            // measure that follows it is the expensive part, so measuring here (not in a separate unbudgeted loop) is what
            // makes the budget actually bound the frame - the next iteration's time check sees the measure cost too.
            onBound?.Invoke(container);

            if (!ReferenceEquals(container, item))
            {
                _owner.FollowKeyboard(container, i);
                _owner.OnContainerPlaced(container, i);
            }
        }

        // 3. Donors not reused (the window shrank) - park them for when it grows again, and report them so the panel hides
        //    (and deactivates the bindings of) ONLY these. During steady scroll donors == orphans, so this is empty and
        //    nothing is ever parked. A parked container stays attached + pooled for cheap reuse; the panel's ParkContainer
        //    deactivates its bindings so it also leaves any shared source's fan-out (no storm on a shared-property change).

        if (next >= donors.Count) return System.Array.Empty<IUIComponent>();
        _surplusBuf.Clear();   // reused; the caller iterates it synchronously before the next SetWindow
        for (; next < donors.Count; next++)
        {
            PoolPush(donors[next]);
            _surplusBuf.Add(donors[next]);
        }
        return _surplusBuf;
    }

    private IUIComponent ProduceContainer(object item)
    {
        // An element that stands elsewhere keeps its place; its slot here gets an empty stand-in, never recycled.
        if (!_owner.TryTake(item))
        {
            return new ContentPresenter();
        }

        // The item already is its own container (e.g. a Button authored directly): host it as-is and never recycle it.
        // It is still PREPARED - a control hooking its containers (a selection to reflect, an event to subscribe) has
        // nowhere else to do it, and skipping the call left everything an author wrote in markup silently inert.
        if (_owner.IsItemItsOwnContainer(item))
        {
            var own = (IUIComponent)item;
            _owner.PrepareContainer(own, item);
            return own;
        }

        var fit = PoolFitFor(item);
        var container = fit >= 0 ? PoolTake(fit) : _owner.GetContainerForItem(item);
        _generated.Add(container);
        _owner.PrepareContainer(container, item);
        _owner.HoldContainer(container);
        return container;
    }

    /// <summary>Whether this generator made the container, as against an item that is its own container.</summary>
    internal bool IsGenerated(IUIComponent container) => _generated.Contains(container);

    /// <summary>Notes that the panel hid <paramref name="container"/> out of its window.</summary>
    internal void NoteParked(IUIComponent container)
    {
        if (!IsGenerated(container))
        {
            _parkedOwnItems.Add(container);
        }
    }

    /// <summary>Lets go of an item that is its own container as it leaves the list: shown again if the panel had hid
    /// it, so it does not stay hidden wherever it goes next.</summary>
    internal void LetGoOfParked(IUIComponent item)
    {
        if (_parkedOwnItems.Remove(item))
        {
            item.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Lets go, as <see cref="LetGoOfParked"/> does, of every hidden item no longer among
    /// <paramref name="items"/>.</summary>
    internal void LetGoOfParkedNotAmong(IList<object> items)
    {
        if (_parkedOwnItems.Count == 0)
        {
            return;
        }

        var gone = new List<IUIComponent>();
        foreach (var parked in _parkedOwnItems)
        {
            if (!items.Contains(parked))
            {
                gone.Add(parked);
            }
        }

        foreach (var item in gone)
        {
            LetGoOfParked(item);
        }
    }

    /// <summary>Shows <paramref name="container"/> back in the window: one this generator made, or an item the panel hid
    /// itself - never one its author hid.</summary>
    internal void ShowInWindow(IUIComponent container)
    {
        if (container.Visibility == Visibility.Visible)
        {
            return;
        }

        if (IsGenerated(container) || _parkedOwnItems.Remove(container))
        {
            container.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Pools a generated container that is attached but no longer mapped to any index (a scroll/recycle edge
    /// case left it visible). Returning it to the pool makes it reusable instead of leaking - the panel hides it and the
    /// next <see cref="SetWindow(int, int, double, int, Action{IUIComponent})"/> draws it as a donor again.</summary>
    public void ReclaimDetached(IUIComponent container)
    {
        if (container == null) return;
        if (_indexByContainer.ContainsKey(container)) return;   // still realized -> keep
        if (!_generated.Contains(container)) return;            // item-is-own-container -> not ours to pool
        PoolPush(container);   // the duplicate guard is the set's own Add now, not a linear re-read of the stack
    }

    /// <summary>Releases the container at <paramref name="index"/> back to the pool (generated containers) so it can be reused.</summary>
    public void Recycle(int index)
    {
        if (!_byIndex.Remove(index, out var container)) return;
        if (ReferenceEquals(container, _held))
        {
            _held = null;   // its item left: held on, it would be rebound to another and kept out of the window
        }

        _indexByContainer.Remove(container);
        NoteUnmapped(container);
        if (_generated.Contains(container))
        {
            _owner.ClearContainer(container);
            PoolPush(container);
        }
    }

    /// <summary>Drops every realized container and the recycle pool (e.g. on a Reset / ItemTemplate change). Nothing hands
    /// those containers out again, so they are announced discarded: whatever inside them listens to something longer-lived
    /// - a shared icon, a record - lets go of it. An item that is an element of its own is not: the list shows it again.
    /// </summary>
    public void Clear()
    {
        _held = null;

        // Items that are their own containers are shown again if the panel had hid them: what the list shows next, or
        // wherever they go, starts from what their author gave them.
        foreach (var parked in _parkedOwnItems)
        {
            parked.Visibility = Visibility.Visible;
        }

        _parkedOwnItems.Clear();

        // Every generated container is CLEARED first, exactly as recycling one clears it: a container may hold a
        // subscription to the item it was showing, and the ITEM is the long-lived end - dropping the container without
        // clearing leaves the item holding it, and a closed page never goes away.
        foreach (var container in _generated)
        {
            _owner.ClearContainer(container);
        }

        foreach (var pooled in _pooledSet)
        {
            (pooled as Core.FundamentalUIComponent)?.Revive();
        }

        // Nothing generated - a template removed again, a control discarded after its template went - nothing to read the
        // items for, which can be a whole source.
        if (_generated.Count > 0)
        {
            var handedIn = new HashSet<IUIComponent>();
            foreach (var item in _owner.Items)
            {
                if (item is IUIComponent element)
                {
                    handedIn.Add(element);
                }
            }

            foreach (var container in _generated)
            {
                Discard(container, handedIn);
            }
        }

        foreach (var container in _generated)
        {
            _owner.LetGoOfContainer(container);
        }

        _owner.ContainersLetGo();
        _byIndex.Clear();
        _indexByContainer.Clear();
        PoolClear();
        _generated.Clear();
        // Not NoteUnmapped for each: a Reset tears the containers out of the tree entirely, so there is nothing left for
        // the panel to park - handing it a list of dead containers would be worse than handing it none.
        _unmapped.Clear();
        _newlyMapped.Clear();
    }

    private static void Discard(IUIComponent node, HashSet<IUIComponent> handedIn)
    {
        if (handedIn.Contains(node))
        {
            return;
        }

        if (node is IContentControl { Content: IUIComponent item } container && handedIn.Contains(item))
        {
            container.Content = null;
        }

        DiscardedVisuals.Publish(node);
        foreach (var child in node.VisualChildren)
        {
            Discard(child, handedIn);
        }
    }

    /// <summary>Shifts realized indices to account for <paramref name="count"/> items inserted at <paramref name="index"/>.</summary>
    public void OnItemsInserted(int index, int count) => Reindex(k => k >= index ? k + count : k);

    /// <summary>Shifts realized indices after <paramref name="count"/> items were removed at <paramref name="index"/>
    /// (recycle the removed indices first).</summary>
    public void OnItemsRemoved(int index, int count) => Reindex(k => k >= index + count ? k - count : k);

    /// <summary>Moves the realized index of the item moved from <paramref name="from"/> to <paramref name="to"/>, and
    /// of those it passed over.</summary>
    public void OnItemMoved(int from, int to) => Reindex(k =>
        k == from ? to
        : from < to && k > from && k <= to ? k - 1
        : from > to && k >= to && k < from ? k + 1
        : k);

    private void Reindex(System.Func<int, int> map)
    {
        var snapshot = new List<KeyValuePair<int, IUIComponent>>(_byIndex);
        _byIndex.Clear();
        _indexByContainer.Clear();
        foreach (var pair in snapshot)
        {
            var newIndex = map(pair.Key);
            _byIndex[newIndex] = pair.Value;
            _indexByContainer[pair.Value] = newIndex;

            // A new index is a new slot: a panel that arranges only what was mapped since its last pass has to place this
            // one again, or a move - a removal and an insertion, the count unchanged - left the shifted tiles where they
            // were, holes and overlaps among them.
            if (newIndex != pair.Key)
            {
                NoteMapped(pair.Value);
            }
        }
    }
}
