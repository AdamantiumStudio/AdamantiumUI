using Adamantium.Core.DependencyInjection;

namespace Adamantium.UI3D;

/// <summary>What the scene's controls resolve their services from - a view model of <c>x:ViewModel</c>: the application's
/// container, as the universe the instance runs in has it (<see cref="UniverseUI.RunIn"/>). The instance's context takes
/// it as it is made, before any universe: until then it resolves nothing.</summary>
internal sealed class ApplicationServices : IDependencyResolver
{
    private volatile IDependencyResolver _container;

    /// <summary>Resolves from <paramref name="container"/> from now on.</summary>
    public void ResolveFrom(IDependencyResolver container) => _container = container;

    public T Resolve<T>(string name = "") => _container is { } container ? container.Resolve<T>(name) : default;

    public object Resolve(Type type, string name = "") => _container?.Resolve(type, name);
}
