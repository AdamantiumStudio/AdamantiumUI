using System.Reflection;
using Adamantium.Core.DependencyInjection;
using Adamantium.Multiverse;

namespace Adamantium.UI3D;

/// <summary>What the scene's controls resolve their services from - a view model of <c>x:ViewModel</c>: the universe the
/// instance runs in (<see cref="UniverseUI.RunIn"/>) as <see cref="IUniverse"/>, for a view model of a game's HUD to read
/// its world by; anything else from the application's container, as that universe has it. The instance's context takes
/// it as it is made, before any universe: until then it resolves nothing.</summary>
internal sealed class ApplicationServices : IDependencyResolver
{
    private volatile IDependencyResolver _container;
    private volatile IUniverse _universe;

    /// <summary>Resolves from <paramref name="universe"/> and its container from now on.</summary>
    public void ResolveFrom(IUniverse universe)
    {
        _universe = universe;
        _container = universe.Container;
    }

    public T Resolve<T>(string name = "") => Resolve(typeof(T), name) is T found ? found : default;

    public object Resolve(Type type, string name = "")
    {
        if (type == typeof(IUniverse) && string.IsNullOrEmpty(name) && _universe is { } universe)
        {
            return universe;
        }

        // A view model taking the universe, which the application's container does not have: made here, the rest of
        // what it takes from the container - unless the application registered how to make it.
        if (_universe != null && string.IsNullOrEmpty(name) && !type.IsAbstract && !type.IsInterface &&
            !(_container is IContainerRegistry registry && registry.IsRegistered(type)) &&
            TakingTheUniverse(type) is { } constructor && Arguments(constructor) is { } arguments)
        {
            return constructor.Invoke(arguments);
        }

        return _container?.Resolve(type, name);
    }

    // What the constructor takes, each resolved, else its default; none if one of them is neither.
    private object[] Arguments(ConstructorInfo constructor)
    {
        var parameters = constructor.GetParameters();
        var arguments = new object[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var resolved = parameter.ParameterType.IsValueType || parameter.ParameterType == typeof(string)
                ? null
                : Resolve(parameter.ParameterType);
            if (resolved != null) arguments[i] = resolved;
            else if (parameter.HasDefaultValue) arguments[i] = parameter.DefaultValue;
            else return null;
        }

        return arguments;
    }

    // The public constructor of type taking the most, if one of them takes the universe.
    private static ConstructorInfo TakingTheUniverse(Type type)
    {
        var constructor = type.GetConstructors().OrderByDescending(made => made.GetParameters().Length).FirstOrDefault();
        return constructor != null && constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(IUniverse))
            ? constructor
            : null;
    }
}
