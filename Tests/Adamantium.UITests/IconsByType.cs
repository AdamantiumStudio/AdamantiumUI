using Adamantium.UI.Controls;

namespace Adamantium.UITests;

/// <summary>A section's icon by the name of its object's type; asked of no object, it throws, as an application's
/// would.</summary>
internal sealed class IconsByType : IPropertySectionIcons
{
    public object IconOf(object target) => target.GetType().Name;
}
