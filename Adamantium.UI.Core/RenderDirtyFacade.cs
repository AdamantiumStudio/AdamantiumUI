namespace Adamantium.UI.Core;

/// <summary>Render marks for components, routed to the <see cref="RenderDirtyScope"/> of the stage drawing each one (see
/// <see cref="RenderDirtyRouter"/>), so controls need not know about stages. A component in no instance's tree marks
/// nothing: nothing draws it, and joining a tree marks it whole.</summary>
public static class RenderDirty
{
    public static void MarkGeometry(IUIComponent component) => RenderDirtyRouter.Of(component)?.MarkGeometry(component);

    public static void MarkPaint(IUIComponent component) => RenderDirtyRouter.Of(component)?.MarkPaint(component);

    public static void MarkEffects(IUIComponent component) => RenderDirtyRouter.Of(component)?.MarkEffects(component);

    public static void MarkSubtreeGeometry(IUIComponent root) => RenderDirtyRouter.Of(root)?.MarkSubtreeGeometry(root);

    /// <summary>Something MOVED.</summary>
    public static void MarkTransform(IUIComponent component) => RenderDirtyRouter.Of(component)?.MarkTransform(component);

    /// <summary>A mover with no element to name - a transform a drawing holds: every scope of the instance its holder
    /// draws in hears a move nobody can place. One held by nothing that draws is drawn by nobody.</summary>
    public static void MarkUnnamedTransform(AdamantiumComponent mover) =>
        Data.BindingExpressionBase.NearestElement(mover)?.Dispatcher?.Loop.RenderMarks.MarkTransform();

    public static void MarkNodeTransform(IUIComponent node) => RenderDirtyRouter.Of(node)?.MarkNodeTransform(node);

    /// <summary>A <see cref="Graphics.Placement"/> of <paramref name="owner"/> was moved.</summary>
    public static void MarkPlacement(IUIComponent owner, Graphics.Placement placement) =>
        RenderDirtyRouter.Of(owner)?.MarkPlacement(placement);

    /// <summary>A structural change of <paramref name="component"/>: which elements are drawn, or in what order.</summary>
    public static void MarkStructural(IUIComponent component) => RenderDirtyRouter.Of(component)?.MarkStructural(component);

    /// <summary>A subtree LEFT the tree. Told to the scope that drew it: that cache is the one holding its units.</summary>
    public static void MarkDetached(IUIComponent root) => RenderDirtyRouter.Of(root)?.MarkDetached();

    /// <summary>A state swap began where <paramref name="component"/> is (a theme, a DPI change): every scope of its
    /// instance walks in full until the cascade drains.</summary>
    public static void ForceStructuralUntilSettled(IUIComponent component) =>
        component?.Dispatcher?.Loop.RenderMarks.ForceStructuralUntilSettled();

    public static bool IsNodeMoved(IUIComponent node) => RenderDirtyRouter.Of(node)?.IsNodeMoved(node) == true;

    public static bool IsGeometryDirty(IUIComponent component) =>
        RenderDirtyRouter.Of(component)?.IsGeometryDirty(component) == true;
}
