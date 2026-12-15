using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.EntityServices;

/// <summary>
/// The popup stage: draws the open popups' children (tooltips, in-window popups) ON TOP of the content AND the adorner
/// overlay, in the SAME frame, within the window. It builds + renders the subtrees the window's layout pass laid out
/// (<see cref="IWindow.LayoutPopups"/>, on the loop thread) - it measures nothing itself. Runs like the adorner stage
/// (PreRender dispatches stroke compute in beforeRenderPass; Draw rasterizes in the render pass).
/// </summary>
public class PopupRenderProcessor : EntityProcessor<WindowRenderService>, IRecordingStage
{
    private PopupDrawing _drawing;

    // After the adorner stage (1000) so popups/tooltips sit on top of everything, including selection frames.
    public override int Order => 2000;

    protected override void OnAttached()
    {
        var device = AssociatedService.GraphicsDevice;
        var resourceFactory = AssociatedService.EntityWorld.DependencyResolver.Resolve<IResourceFactory>();
        // This stage builds from ITS marks, not from the window content's.
        _drawing = new PopupDrawing(new RenderUnitFactory(device, resourceFactory), _scope);
    }

    /// <summary>Frees this stage's GPU resources. The window service calls it with the device already idle.</summary>
    public override void UnloadContent()
    {
        _drawing?.Dispose();
        _drawing = null;
    }

    /// <summary>This stage is going: its marks go with it, or a window opened and closed all session would leave one
    /// scope behind per stage per window - and every frame of its instance walks them all.</summary>
    protected override void OnDetached() => _scope.Retire();

    public override void Update(AppTime appTime) { }

    /// <summary>Records the open popups on the loop thread, right after the window's layout pass laid them out - only when
    /// they could look different from the last record.</summary>
    public void Record()
    {
        if (_drawing == null) return;

        var window = AssociatedService.Window;
        var roots = window.PopupRoots;
        // The stage is its window's: its marks are cleared and woken with that instance, whatever a popup root is of.
        _drawing.Record((window as IDispatcherComponent)?.UIContext, roots, Flatten(roots, window),
            AssociatedService.RenderScale, window.GetProjectionMatrix());
    }

    /// <summary>Applies what <see cref="Record"/> recorded, after the fence wait, and runs the per-frame GPU work.</summary>
    public override void PreRender() => _drawing?.PreRender(AssociatedService.RenderScale);

    public bool HasRecordedFrame => _drawing?.HasRecordedFrame == true;

    public bool AwaitsFrame => _drawing?.AwaitsFrame == true;

    public bool Moves => _drawing?.Moves == true;

    // This stage's own marks. One per stage, not per popup: they are recorded, gated and cleared together - and the
    // stage's CACHE builds from them, so "is there work?" is asked of this scope and answered by this stage alone.
    private readonly RenderDirtyScope _scope = new();

    // Same device and full-window scissor as the content pass, so popups get batching, per-unit clips and culling.
    public override void Draw(AppTime appTime)
    {
        if (_drawing == null) return;
        var window = AssociatedService.Window;
        var scale = AssociatedService.RenderScale;
        var scissor = new Rect2D
        {
            Offset = new Offset2D(),
            Extent = new Extent2D { Width = (uint)(window.ClientWidth * scale), Height = (uint)(window.ClientHeight * scale) }
        };
        AssociatedService.GraphicsDevice.SetScissors(scissor);
        _drawing.Render(AssociatedService.GraphicsDevice, scissor);
    }

    // Pre-order flatten, each popup followed by the adorners of what it hosts, so an overlay's focus ring layers with it.
    private static IReadOnlyList<IUIComponent> Flatten(IReadOnlyList<IUIComponent> roots, IWindow window)
    {
        var list = new List<IUIComponent>();
        if (roots == null) return list;

        foreach (var root in roots)
        {
            RenderCache.FlattenInPaintOrder(root, list);
            foreach (var adorner in window.Adorners)
            {
                if (AdornsSomethingIn(adorner, root)) AdornerRenderProcessor.Collect(adorner, list);
            }
        }

        return list;
    }

    /// <summary>Whether what <paramref name="adorner"/> decorates stands in <paramref name="root"/>, a popup: then it is drawn
    /// right behind that popup, a window's or a scene plate's.</summary>
    internal static bool AdornsSomethingIn(IUIComponent adorner, IUIComponent root)
    {
        if (adorner is not Adamantium.UI.Controls.Adorners.Adorner { AdornedElement: { } target }) return false;

        for (IUIComponent node = target; node != null; node = node.VisualParent)
            if (ReferenceEquals(node, root)) return true;

        return false;
    }
}
