using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;

namespace Adamantium.XamlTests;

/// <summary>A page cached between visits (<c>x:KeepAlive</c> Required).</summary>
internal sealed class CachedPage : Border
{
    public override NavigationCacheMode KeepAlive => NavigationCacheMode.Required;
}
