using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.EntityServices;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI.Rendering;

/// <summary>Draws the open popups shown over a root's content - a window's, or the scene's plates': records them when
/// they could look other than last time, applies the record after the fence wait, and draws it over the content. Built
/// from the marks it is given, not the content's: a hovered menu row has the content look for nothing.</summary>
internal sealed class PopupDrawing : IDisposable
{
    private readonly RenderUnitFactory _units;
    private readonly RenderCache _cache;
    private readonly RenderDirtyScope _marks;
    private readonly OverlayRebuildGate _gate = new();

    /// <summary>Draws with <paramref name="units"/>, which it then owns, from <paramref name="marks"/>, which stay the
    /// caller's to retire.</summary>
    public PopupDrawing(RenderUnitFactory units, RenderDirtyScope marks)
    {
        _units = units;
        _marks = marks;
        _cache = new RenderCache(new DrawingContext(), units) { Dirty = marks };
    }

    /// <summary>Records <paramref name="painted"/> - <paramref name="roots"/> and what is drawn with them, in paint order -
    /// only when it could look other than the last record. On the thread of the trees, after their popups' layout.</summary>
    public void Record(IUIContext context, IReadOnlyList<IUIComponent> roots, IReadOnlyList<IUIComponent> painted,
        double renderScale, Matrix4x4F projection)
    {
        // The marks are the instance's it draws: cleared and woken with it, whatever a popup root is of.
        context?.RenderMarks.Add(_marks);
        foreach (var root in roots)
        {
            (root as Core.Controls.UIComponent)?.ClaimRenderScope(_marks);
        }

        if (_gate.HasChanged(painted, _marks, renderScale, projection))
        {
            _cache.RecordComponents(painted, projection);
        }
    }

    /// <summary>Applies what was last recorded, after the fence wait, then runs the frame's GPU work.</summary>
    public void PreRender(double renderScale)
    {
        if (_cache.ApplyComponents())
        {
            _cache.ProcessCommands(_cache.AppliedProjection, renderScale);
        }

        _cache.PreRender();
    }

    /// <summary>Runs the frame's GPU work for the record already applied: a breakpoint keeps the last one.</summary>
    public void PreRenderAsApplied() => _cache.PreRender();

    public void Render(IGraphicsDevice device, Rectangle<int> scissor) => _cache.Render(device, scissor);

    public bool HasRecordedFrame => _cache.PublishedCount > 0;

    public bool AwaitsFrame => _cache.AwaitsFrame;

    public bool Moves => _cache.Moves;

    /// <summary>Frees its GPU resources, with the device already idle.</summary>
    public void Dispose()
    {
        _cache.DisposeUnits();
        _cache.DisposeDeviceResources();
        _units.Dispose();
    }

    /// <summary>The roots in paint order, each followed by nothing else: what a root of no adorners of its own draws.
    /// </summary>
    public static IReadOnlyList<IUIComponent> InPaintOrder(IReadOnlyList<IUIComponent> roots)
    {
        var painted = new List<IUIComponent>();
        foreach (var root in roots)
        {
            RenderCache.FlattenInPaintOrder(root, painted);
        }

        return painted;
    }
}
