namespace Adamantium.UI.Core.Resources;

/// <summary>Style sets given to every theme, each as a type with the sets it has for some themes: what a library gives its
/// controls (<see cref="Shared"/>, from their static constructors, for every instance's themes) or an application its own
/// (one theme manager's).</summary>
internal sealed class StyleSetsOfEveryTheme
{
    private readonly Lock _gate = new();
    private readonly List<StyleSetOfEveryTheme> _sets = [];

    /// <summary>What libraries give their controls, taken up by the theme manager of every instance.</summary>
    public static StyleSetsOfEveryTheme Shared { get; } = new();

    private volatile int _count;

    /// <summary>How many sets were added so far: read without the lock, as every element styled asks.</summary>
    public int Count => _count;

    /// <summary>Adds <paramref name="styleSetType"/> with the sets <paramref name="byTheme"/> names; false when it was
    /// added already with the same ones.</summary>
    /// <exception cref="ArgumentException">A set given is not a style set made without arguments.</exception>
    /// <exception cref="InvalidOperationException">It was added with other sets per theme.</exception>
    public bool Add(Type styleSetType, IReadOnlyDictionary<Type, Type> byTheme)
    {
        foreach (var (theme, styleSet) in byTheme ?? new Dictionary<Type, Type>())
        {
            if (!typeof(StyleSet).IsAssignableFrom(styleSet) || styleSet.GetConstructor(Type.EmptyTypes) == null)
            {
                throw new ArgumentException(
                    $"The style set for {theme.Name}, {styleSet.Name}, must be a StyleSet made without arguments.",
                    nameof(byTheme));
            }
        }

        lock (_gate)
        {
            foreach (var added in _sets)
            {
                if (added.Default != styleSetType) continue;
                if (!SameSets(added.ByTheme, byTheme))
                {
                    throw new InvalidOperationException(
                        $"{styleSetType.Name} was added already, with other style sets for some themes.");
                }

                return false;
            }

            _sets.Add(new StyleSetOfEveryTheme(styleSetType, byTheme));
            _count = _sets.Count;
            return true;
        }
    }

    /// <summary>The sets added from the <paramref name="first"/> on.</summary>
    public StyleSetOfEveryTheme[] From(int first)
    {
        lock (_gate) return first >= _sets.Count ? [] : _sets[first..].ToArray();
    }

    private static bool SameSets(IReadOnlyDictionary<Type, Type> left, IReadOnlyDictionary<Type, Type> right) =>
        (left?.Count ?? 0) == (right?.Count ?? 0) &&
        (left ?? new Dictionary<Type, Type>()).All(pair =>
            right != null && right.TryGetValue(pair.Key, out var other) && other == pair.Value);
}

/// <summary>A style set given to every theme: <see cref="Default"/>, or for a theme <see cref="ByTheme"/> names by its type
/// (or a type it derives from) the set given there.</summary>
internal readonly record struct StyleSetOfEveryTheme(Type Default, IReadOnlyDictionary<Type, Type> ByTheme)
{
    /// <summary>A new set of the type this gives <paramref name="theme"/>.</summary>
    public StyleSet MakeFor(ITheme theme)
    {
        if (ByTheme != null)
        {
            for (var type = theme.GetType(); type != null; type = type.BaseType)
            {
                if (ByTheme.TryGetValue(type, out var styleSet)) return (StyleSet)Activator.CreateInstance(styleSet);
            }
        }

        return (StyleSet)Activator.CreateInstance(Default);
    }
}
