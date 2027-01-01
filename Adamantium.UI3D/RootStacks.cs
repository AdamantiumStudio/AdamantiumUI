using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>The roots that stack (<see cref="UIRoot3D.CanStack"/>) gathered where they overlap on the screen: one of
/// each stack is shown, told of the rest (<see cref="UIRoot3D.StackedRoots"/>), which are not.</summary>
internal sealed class RootStacks
{
    /// <summary>How far apart, in points, roots already stacked come before they part: what nears and parts by a hair
    /// does not flicker.</summary>
    public const double PartingGap = 12;

    private readonly List<ShownRoot> _candidates = [];
    private readonly List<ShownRoot> _leaders = [];
    private readonly Dictionary<UIRoot3D, List<ShownRoot>> _members = [];
    // Which root each stacked one was under last time.
    private readonly Dictionary<UIRoot3D, UIRoot3D> _under = [];
    private readonly HashSet<UIRoot3D> _told = [];

    /// <summary>Takes the roots stacked under others out of <paramref name="shown"/> and adds them to
    /// <paramref name="hidden"/>; none when not <paramref name="stacks"/>. Whether any stack is other than it was.
    /// </summary>
    public bool Gather(List<ShownRoot> shown, List<UIRoot3D> hidden, bool stacks)
    {
        _candidates.Clear();
        _leaders.Clear();
        _members.Clear();
        if (stacks)
        {
            foreach (var root in shown)
            {
                if (root.Root.CanStack)
                {
                    _candidates.Add(root);
                }
            }
        }

        _candidates.Sort(CompareToLead);
        foreach (var root in _candidates)
        {
            if (!TryFindLeader(root, out var leader))
            {
                _leaders.Add(root);
                continue;
            }

            if (!_members.TryGetValue(leader, out var members))
            {
                _members[leader] = members = [];
            }

            members.Add(root);
        }

        _under.Clear();
        foreach (var (leader, members) in _members)
        {
            // In an order the camera's moving does not change: a list of them stays still under the pointer.
            members.Sort(static (one, other) => CompareRanks(one, other) is var order and not 0
                ? order
                : one.Index.CompareTo(other.Index));
            foreach (var member in members)
            {
                _under[member.Root] = leader;
                hidden.Add(member.Root);
            }
        }

        shown.RemoveAll(root => _under.ContainsKey(root.Root));
        return Tell();
    }

    /// <summary>The root has left the view: nothing is stacked under it, nor it under another.</summary>
    public void Forget(UIRoot3D root)
    {
        root.StackedRoots = [];
        _told.Remove(root);
        _under.Remove(root);
    }

    private bool Tell()
    {
        var changed = false;
        foreach (var root in _told)
        {
            if (!_members.ContainsKey(root))
            {
                root.StackedRoots = [];
                changed = true;
            }
        }

        _told.Clear();
        foreach (var (leader, members) in _members)
        {
            _told.Add(leader);
            if (!members.Select(static member => member.Root).SequenceEqual(leader.StackedRoots))
            {
                leader.StackedRoots = [.. members.Select(static member => member.Root)];
                changed = true;
            }
        }

        return changed;
    }

    private bool TryFindLeader(ShownRoot root, out UIRoot3D leader)
    {
        foreach (var candidate in _leaders)
        {
            if (candidate.Root.GetType() != root.Root.GetType())
            {
                continue;
            }

            var gap = _under.TryGetValue(root.Root, out var before) && ReferenceEquals(before, candidate.Root)
                ? PartingGap
                : 0;
            if (Overlap(candidate.Bounds, root.Bounds, gap))
            {
                leader = candidate.Root;
                return true;
            }
        }

        leader = null;
        return false;
    }

    private static bool Overlap(Rect one, Rect other, double gap) =>
        one.X < other.Right + gap && other.X < one.Right + gap &&
        one.Y < other.Bottom + gap && other.Y < one.Bottom + gap;

    // The highest rank leads; of equals the one that led before, then the nearest.
    private int CompareToLead(ShownRoot one, ShownRoot other)
    {
        var order = CompareRanks(one, other);
        if (order == 0)
        {
            order = _told.Contains(other.Root).CompareTo(_told.Contains(one.Root));
        }

        if (order == 0)
        {
            order = one.Root.CameraDistance.CompareTo(other.Root.CameraDistance);
        }

        return order != 0 ? order : one.Index.CompareTo(other.Index);
    }

    private static int CompareRanks(ShownRoot one, ShownRoot other) =>
        other.Root.StackRank.CompareTo(one.Root.StackRank);
}
