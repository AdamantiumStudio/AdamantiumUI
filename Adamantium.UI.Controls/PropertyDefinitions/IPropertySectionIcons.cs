namespace Adamantium.UI.Controls;

/// <summary>Gives each section of a <see cref="PropertyGrid"/> the icon its header shows, by the object it shows - the
/// application's own knowledge of what that object is. Asked at every rebuild of the grid.</summary>
public interface IPropertySectionIcons
{
    /// <summary>The <see cref="PropertySection.Icon"/> of the section showing <paramref name="target"/> - a target the
    /// grid never asks of without; null for none. The same target gives an equal icon each time: an unequal one draws the header anew.</summary>
    object IconOf(object target);
}
