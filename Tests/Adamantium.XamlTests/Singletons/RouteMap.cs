using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;

namespace Adamantium.XamlTests.Singletons;

/// <summary>A kind of markup singleton for the generator's tests: one route map to an assembly, its stops in markup.
/// </summary>
public class RouteMap : IMarkupSingleton
{
    [Content]
    public List<Stop> Stops { get; } = [];
}
