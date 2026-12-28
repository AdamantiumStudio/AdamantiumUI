namespace Adamantium.UI.Controls;

/// <summary>A tab a <see cref="Ribbon"/> is given as data (its <c>ItemsSource</c>) that belongs to a context: it is in
/// the strip while that group of <see cref="Ribbon.ContextualGroups"/> is active. What
/// <see cref="RibbonTab.ContextualGroupKey"/> is to a tab written in markup.</summary>
public interface IRibbonContextualTab
{
    /// <summary>The <see cref="RibbonContextualGroup.Key"/> of the group; read as the tab enters the strip.</summary>
    string ContextualGroupKey { get; }
}
