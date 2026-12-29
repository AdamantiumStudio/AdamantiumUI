using Adamantium.Localization;

namespace Adamantium.UI3D;

/// <summary>The kinds of root the world has (<see cref="UIRoot3D.Kind"/>) and which of them are shown: labels of planets,
/// of stars, a game's own, each switched on or off, or all at once. A root of no kind is always shown. One a universe,
/// among its satellites, given with its instance of the UI (<see cref="UniverseUIBuilder"/>). On the universe's thread.
/// </summary>
public sealed class UIRoot3DKinds
{
    private readonly List<UIRoot3DKind> _present = [];
    // How many roots of each kind the maps have put on the world's entities.
    private readonly Dictionary<string, int> _counts = [];
    private readonly HashSet<string> _hidden = [];
    private bool _areShown = true;

    /// <summary>The kinds the maps have put roots of on the world's entities, in the order they first came.</summary>
    public IReadOnlyList<UIRoot3DKind> Present => _present;

    /// <summary>Whether the roots of any kind are shown: off, all are hidden, whichever are switched on.</summary>
    public bool AreShown
    {
        get => _areShown;
        set
        {
            if (_areShown == value)
            {
                return;
            }

            _areShown = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The kinds switched off, whether present or not.</summary>
    public IReadOnlyCollection<string> Hidden => _hidden;

    /// <summary>Whether the roots of <paramref name="kind"/> are shown: always for none.</summary>
    public bool IsShown(string kind) => kind == null || (_areShown && !_hidden.Contains(kind));

    /// <summary>Switches the roots of <paramref name="kind"/> on or off, present or not.</summary>
    public void Show(string kind, bool shown)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (shown ? _hidden.Remove(kind) : _hidden.Add(kind))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A kind came or went, or what is shown changed. On the universe's thread.</summary>
    public event EventHandler Changed;

    // No root of any kind on the world any more: a new world's placement begins counting. What is switched off stays so.
    internal void ForgetPresent()
    {
        _counts.Clear();
        if (_present.Count > 0)
        {
            _present.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // A root of the kind put on an entity (1) or taken off (-1).
    internal void Count(string kind, LocalizedStrings phrases, int change)
    {
        _counts.TryGetValue(kind, out var count);
        count += change;
        if (count > 0)
        {
            _counts[kind] = count;
            if (count == change)
            {
                _present.Add(new UIRoot3DKind(kind, phrases));
                Changed?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        _counts.Remove(kind);
        if (_present.RemoveAll(each => each.Name == kind) > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
