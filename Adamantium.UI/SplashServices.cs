using System;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Platforms;

namespace Adamantium.UI;

/// <summary>The application's services with the splash window's own connection to the desktop in place of the
/// application's: what the splash window's context resolves.</summary>
internal sealed class SplashServices(IDependencyResolver application, IApplicationPlatform platform) : IDependencyResolver
{
    public T Resolve<T>(string name = "") => (T)Resolve(typeof(T), name);

    public object Resolve(Type type, string name = "") =>
        type == typeof(IApplicationPlatform) ? platform : application.Resolve(type, name);
}
