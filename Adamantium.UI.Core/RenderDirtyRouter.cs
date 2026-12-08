namespace Adamantium.UI.Core;

/// <summary>Routes a render mark to the scope of the stage drawing its component (content, overlay, adorners); a subtree
/// no stage claimed marks into its instance's <see cref="RenderMarks.Default"/>.</summary>
public static class RenderDirtyRouter
{
    /// <summary>The scope this component's marks belong to - a field read, because marking is the hottest path there is:
    /// a scrolling frame marks thousands of components. None for a component in no instance's tree: nothing draws it,
    /// and joining a tree marks it whole.</summary>
    public static RenderDirtyScope Of(IUIComponent component) =>
        component?.RenderScope ?? component?.Dispatcher?.Loop.RenderMarks.Default;
}
