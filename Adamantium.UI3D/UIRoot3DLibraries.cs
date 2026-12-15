using System.Reflection;

namespace Adamantium.UI3D;

/// <summary>The libraries whose maps of roots (<see cref="UIRoot3DMap"/>) a universe uses besides its world's code - the
/// labels a library brings for its own components, say: given as the universe is made
/// (<see cref="UniverseUIBuilder.WithMapOf{TUniverse}"/>). One a universe, among its satellites.</summary>
public sealed class UIRoot3DLibraries
{
    private readonly List<Assembly> _assemblies = [];

    /// <summary>The libraries given, in the order given.</summary>
    public IReadOnlyList<Assembly> Assemblies => _assemblies;

    /// <summary>Uses the map of <paramref name="library"/>; one given already is used once.</summary>
    public void Add(Assembly library)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (!_assemblies.Contains(library))
        {
            _assemblies.Add(library);
        }
    }
}
