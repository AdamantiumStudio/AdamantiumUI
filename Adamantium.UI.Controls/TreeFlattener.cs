using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Controls;

// Projects a tree into the flat, display-ordered Rows list a virtualizing panel consumes. Expand and collapse splice as
// one range edit; expanded children collections are observed, and so is the member each row's node gives its children
// by: a node that gives another collection is read again. Every shown row, shut too, follows its children for its
// expander: a leaf that gains a child gets one, and a row that loses its last child loses it. With a filter,
// the roots and each open branch's children are shown through a view of their own that filters them.
internal sealed class TreeFlattener
{
    private Predicate<object> _filter;
    private HashSet<object> _openBeforeFilter;   // while the tree is shown through another filter: those open before
    private HashSet<object> _openWithoutFilter;   // while filtered: the branches open before the filter came
    private readonly Func<object, IEnumerable> _childrenOf;
    private readonly Func<object, bool> _isExpanded;
    private readonly Func<object, bool> _isSelected;
    private readonly Func<object, object> _detailsOf;
    private readonly Func<object, bool?> _hasChildren;
    private volatile string[] _childrenMembers;
    private readonly Func<object, string> _childrenMemberOf;
    private readonly string _hasChildrenMember;
    private readonly string _isExpandedMember;
    private readonly Dictionary<TreeRow, Subscription> _subs = new();
    private readonly Dictionary<INotifyPropertyChanged, TreeRow> _nodes = new(ReferenceEqualityComparer.Instance);
    private readonly CrossThreadChanges<(Subscription From, NotifyCollectionChangedEventArgs Change)> _changes;
    private readonly CrossThreadChanges<object> _rereads;
    private readonly CrossThreadChanges<object> _expansions;
    // Each shown row's children, open or shut, both ways: a row follows them for its expander alone, so one gaining its
    // first child or losing its last - from any thread - shows its expander or hides it.
    private readonly Dictionary<TreeRow, INotifyCollectionChanged> _watchedChildren = new();
    private readonly Dictionary<INotifyCollectionChanged, TreeRow> _rowsByChildren = new(ReferenceEqualityComparer.Instance);
    private readonly CrossThreadChanges<object> _childCounts;
    private IEnumerable _roots;
    private Subscription _rootsSub;

    // isExpanded/isSelected restore a node's persisted state on (re)build; detailsOf yields an optional details row
    // after a node; childrenMember names the node's member childrenOf reads, whose change reads the row again;
    // hasChildren says whether a node has children without reading them - children loaded as the branch opens - null
    // from it meaning they are to be read; hasChildrenMember names the member it reads, whose change reads the row
    // again; filter says which nodes are shown, at every level; isExpandedMember names the member isExpanded reads, whose
    // change - made by the application - asks the row open or shut (ExpansionAsked). Null means none.
    public TreeFlattener(Func<object, IEnumerable> childrenOf, Func<object, bool> isExpanded = null,
        Func<object, bool> isSelected = null, Func<object, object> detailsOf = null, string childrenMember = null,
        Func<object, bool?> hasChildren = null, string hasChildrenMember = null, Predicate<object> filter = null,
        string isExpandedMember = null, Func<IDispatcher> dispatcherOf = null,
        Func<object, string> childrenMemberOf = null)
    {
        // A tree of nodes of several kinds: each names its own member, in place of childrenMember.
        _childrenMemberOf = childrenMemberOf;
        _filter = filter;
        _childrenOf = childrenOf;
        _isExpanded = isExpanded ?? (static _ => false);
        _isSelected = isSelected ?? (static _ => false);
        _detailsOf = detailsOf ?? (static _ => null);
        _hasChildren = hasChildren ?? (static _ => null);
        _childrenMembers = childrenMember == null ? [] : [childrenMember];
        _hasChildrenMember = hasChildrenMember;
        _isExpandedMember = isExpandedMember;
        _changes = new CrossThreadChanges<(Subscription, NotifyCollectionChangedEventArgs)>(ApplyChildrenChange);
        _rereads = new CrossThreadChanges<object>(Reread);
        _expansions = new CrossThreadChanges<object>(FollowExpanded);
        _childCounts = new CrossThreadChanges<object>(RecheckFollowed);
        // Changes from other threads are taken in on the loop of the control showing the rows.
        _changes.DispatcherOf = _rereads.DispatcherOf = _expansions.DispatcherOf = _childCounts.DispatcherOf = dispatcherOf;
        Rows.CollectionChanged += OnRowsShownChanged;
        if (WatchesNodes)
        {
            Rows.CollectionChanged += OnRowsChanged;
        }
    }

    // Whether a node's members are followed: what gives its children, says it has any, or says it is open.
    private bool WatchesNodes => _childrenMembers.Length > 0 || _childrenMemberOf != null || _hasChildrenMember != null ||
                                 _isExpandedMember != null;

    /// <summary>The visible rows in display order - the virtualized list binds to this.</summary>
    public FlatRowCollection Rows { get; } = [];

    /// <summary>Raised when a row's node gave its children anew and the row was read again: whether it has children may
    /// have changed, for its container to show.</summary>
    public event Action<TreeRow> RowReread;

    /// <summary>Raised when a row's node says it is open, or shut, and the row is not: the control opens or shuts it as it
    /// does for the user.</summary>
    public event Action<TreeRow> ExpansionAsked;

    /// <summary>Rebuild the flat list from these roots (all collapsed), observing the roots collection for live changes.</summary>
    public void SetRoots(IEnumerable roots)
    {
        UnsubscribeAllNodes();
        Unsubscribe(null);
        _changes.Clear();
        _changes.TakeThisThread();
        _rereads.Clear();
        _rereads.TakeThisThread();
        _expansions.Clear();
        _expansions.TakeThisThread();
        _childCounts.Clear();
        _childCounts.TakeThisThread();
        _roots = roots;
        Rows.ResetTo(FollowAndBuild(null, roots, 0));
    }

    /// <summary>Shows the tree again through another filter, or none. Filtered, every branch with a child to show is open,
    /// so what the filter passes is in sight; the filter taken off, the branches open before it are open again.</summary>
    public void SetFilter(Predicate<object> filter)
    {
        var open = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var row in Rows)
        {
            if (row.IsExpanded)
            {
                open.Add(row.Node);
            }
        }

        if (_filter == null && filter != null)
        {
            _openWithoutFilter = open;
        }
        else if (filter == null && _openWithoutFilter != null)
        {
            open = _openWithoutFilter;
            _openWithoutFilter = null;
        }

        _filter = filter;
        _openBeforeFilter = open;
        try
        {
            RebuildChildrenRegion(null);
        }
        finally
        {
            _openBeforeFilter = null;
        }
    }

    /// <summary>Detach every subscription (roots + expanded nodes) - called before this flattener is discarded so its
    /// handlers don't keep the old collections alive or fire into a stale list. The Rows collection is dropped with it.</summary>
    public void Clear()
    {
        UnsubscribeAllNodes();
        Unsubscribe(null);
        _changes.Clear();
        _rereads.Clear();
        _expansions.Clear();
        _childCounts.Clear();
        UnwatchAllNodes();
        UnfollowAllChildren();
        Rows.CollectionChanged -= OnRowsShownChanged;
        if (WatchesNodes)
        {
            Rows.CollectionChanged -= OnRowsChanged;
        }

        _roots = null;
    }

    // ---- Expanders following children ---------------------------------------------------------------------------

    // The rows shown changed: each that came follows its children for its expander, each that went lets them go.
    private void OnRowsShownChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            UnfollowAllChildren();
            foreach (var row in Rows)
            {
                FollowChildren(row);
            }

            return;
        }

        if (e.OldItems != null)
        {
            foreach (TreeRow row in e.OldItems)
            {
                UnfollowChildren(row);
            }
        }

        if (e.NewItems != null)
        {
            foreach (TreeRow row in e.NewItems)
            {
                FollowChildren(row);
            }
        }
    }

    // A row whose node says whether it has children without reading them is told so by the node, not followed.
    private void FollowChildren(TreeRow row)
    {
        UnfollowChildren(row);
        if (row.IsDetails || _hasChildren(row.Node) != null ||
            _childrenOf(row.Node) is not INotifyCollectionChanged children)
        {
            return;
        }

        if (_rowsByChildren.TryGetValue(children, out var other))
        {
            // One collection under two rows - a node shown twice - is followed for the one shown last.
            _watchedChildren.Remove(other);
        }
        else
        {
            children.CollectionChanged += OnFollowedChildrenChanged;
        }

        _watchedChildren[row] = children;
        _rowsByChildren[children] = row;

        // A child that came or went on another thread between the row being read and followed said so to no one: read
        // again now it is followed, and put right on a later turn - not inside the rows' own change, which told of it.
        if (HasAny((IEnumerable)children) != row.HasChildren)
        {
            _childCounts.Later(children);
        }
    }

    private void UnfollowChildren(TreeRow row)
    {
        if (!_watchedChildren.Remove(row, out var children))
        {
            return;
        }

        _rowsByChildren.Remove(children);
        children.CollectionChanged -= OnFollowedChildrenChanged;
    }

    private void UnfollowAllChildren()
    {
        foreach (var children in _rowsByChildren.Keys)
        {
            children.CollectionChanged -= OnFollowedChildrenChanged;
        }

        _rowsByChildren.Clear();
        _watchedChildren.Clear();
    }

    private void OnFollowedChildrenChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_childCounts.Defer(sender))
        {
            RecheckFollowed(sender);
        }
    }

    // Carried over from another thread, the row may have gone meanwhile: only a row still following them is rechecked.
    private void RecheckFollowed(object children)
    {
        if (children is INotifyCollectionChanged followed && _rowsByChildren.TryGetValue(followed, out var row))
        {
            RecheckChildren(row);
        }
    }

    // ---- Nodes giving their children anew -----------------------------------------------------------------------

    // The rows shown changed: follow the nodes of those that came, let go of those of the rows that went.
    private void OnRowsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            UnwatchAllNodes();
            foreach (var row in Rows)
            {
                Watch(row);
            }

            return;
        }

        if (e.OldItems != null)
        {
            foreach (TreeRow row in e.OldItems)
            {
                if (row.Node is INotifyPropertyChanged node && _nodes.TryGetValue(node, out var watched) &&
                    ReferenceEquals(watched, row))
                {
                    _nodes.Remove(node);
                    node.PropertyChanged -= OnNodePropertyChanged;
                }
            }
        }

        if (e.NewItems != null)
        {
            foreach (TreeRow row in e.NewItems)
            {
                Watch(row);
            }
        }
    }

    private void Watch(TreeRow row)
    {
        if (row.IsDetails || row.Node is not INotifyPropertyChanged node)
        {
            return;
        }

        if (_childrenMemberOf?.Invoke(row.Node) is { } member && Array.IndexOf(_childrenMembers, member) < 0)
        {
            _childrenMembers = [.. _childrenMembers, member];
        }

        if (!_nodes.ContainsKey(node))
        {
            node.PropertyChanged += OnNodePropertyChanged;
        }

        _nodes[node] = row;
    }

    private void UnwatchAllNodes()
    {
        foreach (var node in _nodes.Keys)
        {
            node.PropertyChanged -= OnNodePropertyChanged;
        }

        _nodes.Clear();
    }

    private void OnNodePropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        var all = string.IsNullOrEmpty(e.PropertyName);
        // Told on any thread: only names are compared, the node's template is not asked for here.
        var members = _childrenMembers;
        if ((all || Array.IndexOf(members, e.PropertyName) >= 0 || e.PropertyName == _hasChildrenMember) &&
            (members.Length > 0 || _hasChildrenMember != null) && !_rereads.Defer(sender))
        {
            Reread(sender);
        }

        // Only the member itself: a change of all of them told for something else is no ask to open a row the user shut.
        if (_isExpandedMember != null && e.PropertyName == _isExpandedMember && !_expansions.Defer(sender))
        {
            FollowExpanded(sender);
        }
    }

    // The node says it is open or shut: its row, shown and not so, is asked to be.
    private void FollowExpanded(object node)
    {
        if (node is not INotifyPropertyChanged observed || !_nodes.TryGetValue(observed, out var row) ||
            Rows.IndexOf(row) < 0 || _isExpanded(row.Node) == row.IsExpanded)
        {
            return;
        }

        ExpansionAsked?.Invoke(row);
    }

    // The node gave another children collection: the row knows again whether it has children, and an open branch shows
    // and follows the new ones.
    private void Reread(object node)
    {
        if (node is not INotifyPropertyChanged observed || !_nodes.TryGetValue(observed, out var row) ||
            Rows.IndexOf(row) < 0)
        {
            return;
        }

        var children = _childrenOf(row.Node);
        row.HasChildren = _hasChildren(row.Node) ?? HasAny(children);
        FollowChildren(row);
        if (row.IsExpanded)
        {
            RebuildChildrenRegion(row);
        }

        RowReread?.Invoke(row);
    }

    public void Toggle(TreeRow row)
    {
        if (row.IsExpanded)
        {
            Collapse(row);
        }
        else
        {
            Expand(row);
        }
    }

    /// <summary>Open a branch: splice its direct children in right after it (collapsed - one level per expand) and start
    /// observing its children collection.</summary>
    public void Expand(TreeRow row)
    {
        if (row.IsExpanded)
        {
            return;
        }

        // Re-evaluate children LIVE rather than trusting the cached flag: a node that was a leaf when its row was built may
        // have gained children since (a drop into it, a lazy load). Refresh the row's flag too, so a former leaf now shows
        // an expander and can open - a stale HasChildren=false would silently swallow the new child. One said to have
        // children opens on none yet: they come as it loads them.
        var children = _childrenOf(row.Node);
        row.HasChildren = _hasChildren(row.Node) ?? HasAny(children);
        if (!row.HasChildren)
        {
            return;
        }

        row.IsExpanded = true;
        var index = Rows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        Rows.InsertRange(AfterDetailsOf(index), FollowAndBuild(row, children, row.Depth + 1));
    }

    // Where a row's children begin: after the row, and after the details panel it may have open - the panel belongs to
    // the row itself, so children spliced in front of it would stand between a record and its own long form.
    private int AfterDetailsOf(int rowIndex)
    {
        var next = rowIndex + 1;
        return next < Rows.Count && Rows[next].IsDetails ? next + 1 : next;
    }

    /// <summary>Close a branch: drop the contiguous run of deeper rows that follows it - its whole VISIBLE subtree -
    /// unsubscribing any expanded descendants along the way, and stop observing its own children.</summary>
    public void Collapse(TreeRow row)
    {
        if (!row.IsExpanded)
        {
            return;
        }

        row.IsExpanded = false;
        Unsubscribe(row);
        var index = Rows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        var end = SubtreeEnd(index, row.Depth);
        var from = AfterDetailsOf(index);
        UnsubscribeRange(from, end);
        Rows.RemoveRange(from, end - from);
    }

    // ---- Children observability ---------------------------------------------------------------------------------

    // A node's (or the roots') children changed while it is expanded/visible: reconcile just that node's direct-child
    // region of the flat list. parent == null means the roots collection.
    private void OnChildrenChanged(Subscription from, NotifyCollectionChangedEventArgs e)
    {
        if (!_changes.Defer((from, e))) ApplyChildrenChange((from, e));
    }

    private void ApplyChildrenChange((Subscription From, NotifyCollectionChangedEventArgs Change) change)
    {
        var (from, e) = change;
        var parent = from.Parent;

        // Carried over from another thread after the branch closed, or was read again, or the roots were let go of:
        // what it says is no longer to be applied, or is in the rows already.
        if (!ReferenceEquals(parent == null ? _rootsSub : _subs.GetValueOrDefault(parent), from)) return;

        if (parent != null && Rows.IndexOf(parent) < 0)
        {
            Unsubscribe(parent);   // parent scrolled out of existence
            return;
        }

        var baseDepth = parent == null ? 0 : parent.Depth + 1;

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
            {
                var pos = FlatIndexForChild(parent, e.NewStartingIndex);
                var rows = new List<TreeRow>(e.NewItems.Count);
                AppendRows(rows, e.NewItems, baseDepth);
                Rows.InsertRange(pos, rows);
                if (parent is { HasChildren: false })
                {
                    RecheckChildren(parent);
                }

                break;
            }
            case NotifyCollectionChangedAction.Remove:
            {
                foreach (var item in e.OldItems)
                {
                    var idx = FindDirectChildRow(parent, item);
                    if (idx < 0)
                    {
                        continue;
                    }

                    var end = SubtreeEnd(idx, Rows[idx].Depth);
                    UnsubscribeRange(idx, end);
                    Rows.RemoveRange(idx, end - idx);
                }

                if (parent is { HasChildren: true })
                {
                    RecheckChildren(parent);
                }

                break;
            }
            default:   // Reset / Replace / Move: rebuild this parent's visible child region.
                RebuildChildrenRegion(parent);
                break;
        }
    }

    private void RebuildChildrenRegion(TreeRow parent)
    {
        if (parent == null)
        {
            UnsubscribeAllNodes();
            Rows.ResetTo(FollowAndBuild(null, _roots, 0));
            return;
        }

        var index = Rows.IndexOf(parent);
        if (index < 0)
        {
            return;
        }

        var end = SubtreeEnd(index, parent.Depth);
        var from = AfterDetailsOf(index);
        UnsubscribeRange(from, end);
        Rows.RemoveRange(from, end - from);
        Rows.InsertRange(from, FollowAndBuild(parent, _childrenOf(parent.Node), parent.Depth + 1));
    }

    // ---- Geometry over the flat list ----------------------------------------------------------------------------

    // First index after `rowIndex` whose Depth is <= `depth` (i.e. one past the row's visible subtree), or Rows.Count.
    private int SubtreeEnd(int rowIndex, int depth)
    {
        var i = rowIndex + 1;

        // The row's OWN details panel comes first and stands at the row's depth, not below it - so the test that
        // follows would stop dead on it and a collapse would take nothing away at all.
        if (i < Rows.Count && Rows[i].IsDetails)
        {
            i++;
        }

        while (i < Rows.Count && Rows[i].Depth > depth)
        {
            i++;
        }

        return i;
    }

    // The flat index at which the child at source position `childIndex` of `parent` (null = roots) belongs - i.e. before
    // the current childIndex-th DIRECT child, skipping the descendant runs of earlier siblings; end of region if past all.
    private int FlatIndexForChild(TreeRow parent, int childIndex)
    {
        var baseDepth = parent == null ? 0 : parent.Depth + 1;
        var i = parent == null ? 0 : Rows.IndexOf(parent) + 1;
        var seen = 0;
        for (; i < Rows.Count; i++)
        {
            // A details panel is not a child of anything - it is the row above it, said at length - and it stands at
            // that row's depth. Read as structure it would be counted as a sibling, and the parent's own panel would
            // read as leaving the parent's subtree on the very first step.
            if (Rows[i].IsDetails)
            {
                continue;
            }

            var depth = Rows[i].Depth;
            if (parent != null && depth <= parent.Depth)
            {
                break;   // left the parent's subtree
            }

            if (depth != baseDepth)
            {
                continue;   // a deeper descendant of an earlier sibling
            }

            if (seen == childIndex)
            {
                return i;
            }

            seen++;
        }

        return i;
    }

    // Flat index of `parent`'s direct child row whose Node equals `item`, or -1.
    private int FindDirectChildRow(TreeRow parent, object item)
    {
        var baseDepth = parent == null ? 0 : parent.Depth + 1;
        var i = parent == null ? 0 : Rows.IndexOf(parent) + 1;
        for (; i < Rows.Count; i++)
        {
            if (Rows[i].IsDetails)
            {
                continue;   // not structure - see FlatIndexForChild
            }

            var depth = Rows[i].Depth;
            if (parent != null && depth <= parent.Depth)
            {
                break;
            }

            if (depth == baseDepth && Equals(Rows[i].Node, item))
            {
                return i;
            }
        }

        return -1;
    }

    private List<TreeRow> FollowAndBuild(TreeRow parent, IEnumerable children, int depth)
    {
        var list = new List<TreeRow>();
        FollowAndAppend(list, parent, children, depth);
        return list;
    }

    // Follows a children collection (null parent = the roots) and reads it in one step under its lock: a change from
    // another thread is either in the rows built or comes after them, and one waiting for the subscription this
    // replaces is not applied. Only the copy is taken under the lock; the rows are built after it is let go.
    private void FollowAndAppend(List<TreeRow> list, TreeRow parent, IEnumerable children, int depth)
    {
        var shown = FilteredView(children);
        var followed = (IEnumerable)shown ?? children;
        object[] copy;
        int count;
        using (var gate = SourceGate.Hold(followed))
        {
            Unsubscribe(parent);
            Subscribe(parent, followed, shown);
            copy = gate.Copy(followed, out count);
        }

        try
        {
            AppendRows(list, copy == null ? followed : new ArraySegment<object>(copy, 0, count), depth);
        }
        finally
        {
            SourceGate.Return(copy);
        }
    }

    // Flatten items at `depth`, RESTORING each node that the view-model still marks expanded (its row is built open and its
    // subtree appended recursively + observed) - so rebuilding the tree (a recreated view over a persisted view-model)
    // comes back with the same branches open, not all collapsed.
    private void AppendRows(List<TreeRow> list, IEnumerable items, int depth)
    {
        if (items == null)
        {
            return;
        }

        foreach (var item in items)
        {
            var hasChildren = HasChildren(item);
            var row = new TreeRow(item, depth, hasChildren) { IsSelected = _isSelected(item) };
            list.Add(row);

            // BEFORE the children and AFTER the row: the panel belongs to the record above it, so it has to sit against
            // that record and not after a subtree that may be a thousand rows long. At the OWNER'S depth, because it is
            // the same record said at length - not a step further into the tree.
            if (_detailsOf(item) is { } details) list.Add(new TreeRow(details, depth, false) { IsDetails = true });

            if (hasChildren && (_filter != null || _isExpanded(item) || _openBeforeFilter?.Contains(item) == true))
            {
                row.IsExpanded = true;
                FollowAndAppend(list, row, _childrenOf(item), depth + 1);
            }
        }
    }

    private bool HasChildren(object node) => _hasChildren(node) ?? HasAny(_childrenOf(node));

    // Whether any child is shown - one the filter passes; looked at under the children's lock, as they are read.
    private bool HasAny(IEnumerable children)
    {
        if (children == null)
        {
            return false;
        }

        using (SourceGate.Hold(children))
        {
            foreach (var child in children)
            {
                if (_filter == null || _filter(child))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // An open branch gained its first shown child or lost its last: its expander comes or goes.
    private void RecheckChildren(TreeRow parent)
    {
        var hasChildren = _hasChildren(parent.Node) ?? HasAny(_childrenOf(parent.Node));
        if (hasChildren == parent.HasChildren)
        {
            return;
        }

        parent.HasChildren = hasChildren;
        RowReread?.Invoke(parent);
    }

    // A view filtering the children, followed and let go of with them; null without a filter. The filter is given before
    // the source, so the source is read once.
    private CollectionView FilteredView(IEnumerable children)
    {
        if (_filter == null || children == null)
        {
            return null;
        }

        var view = new CollectionView { Filter = _filter };
        view.ShownOn(_changes.DispatcherOf);
        view.Source = children;
        return view;
    }

    // ---- Subscriptions ------------------------------------------------------------------------------------------

    // madeHere: the view the children are shown through, let go of with the subscription.
    private void Subscribe(TreeRow parent, IEnumerable children, CollectionView madeHere)
    {
        if (children is not INotifyCollectionChanged incc)
        {
            return;
        }

        var sub = new Subscription(this, parent, incc, madeHere);
        if (parent == null)
        {
            _rootsSub = sub;
        }
        else
        {
            _subs[parent] = sub;
        }
    }

    private void Unsubscribe(TreeRow parent)
    {
        if (parent == null)
        {
            _rootsSub?.Detach();
            _rootsSub = null;
        }
        else if (_subs.Remove(parent, out var sub))
        {
            sub.Detach();
        }
    }

    // Unsubscribe every expanded row in the flat range [start, end) that is about to be removed.
    private void UnsubscribeRange(int start, int end)
    {
        for (var i = start; i < end && i < Rows.Count; i++)
        {
            if (_subs.Remove(Rows[i], out var sub))
            {
                sub.Detach();
            }
        }
    }

    private void UnsubscribeAllNodes()
    {
        foreach (var sub in _subs.Values)
        {
            sub.Detach();
        }

        _subs.Clear();
    }

    // One following of one children collection: a change carries the subscription it came through, so one that waited
    // while the branch was closed or read again is told from one that still applies.
    private sealed class Subscription
    {
        private readonly TreeFlattener _owner;
        private readonly INotifyCollectionChanged _collection;
        private readonly CollectionView _madeHere;

        public Subscription(TreeFlattener owner, TreeRow parent, INotifyCollectionChanged collection,
            CollectionView madeHere)
        {
            _owner = owner;
            _collection = collection;
            _madeHere = madeHere;
            Parent = parent;
            collection.CollectionChanged += OnChanged;
        }

        public TreeRow Parent { get; }

        public void Detach()
        {
            _collection.CollectionChanged -= OnChanged;
            _madeHere?.LetGoOfSource();
        }

        private void OnChanged(object sender, NotifyCollectionChangedEventArgs e) => _owner.OnChildrenChanged(this, e);
    }
}
