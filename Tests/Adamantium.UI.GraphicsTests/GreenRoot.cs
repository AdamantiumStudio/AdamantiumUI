using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI3D;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's root showing a view model by the template its map's resources give (<see cref="GreenPlates"/>), as
/// its markup is compiled: <c>ContentTemplateSelector="{ResourceReference GreenTemplates}"</c>, no resources of its own.
/// </summary>
public sealed class GreenRoot : UIRoot3D
{
    public GreenRoot()
    {
        ResourceResolver.SetDeferred(this, nameof(ContentTemplateSelector), GreenPlates.Key, ValuePriority.Local);
    }
}
