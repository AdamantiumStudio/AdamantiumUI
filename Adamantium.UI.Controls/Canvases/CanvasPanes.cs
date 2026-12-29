using System;
using Adamantium.Core.Collections;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The application's panes on an <see cref="InfiniteCanvas"/> - see <see cref="InfiniteCanvas.AppPanes"/>.</summary>
public class CanvasPanes : TrackingCollection<CanvasPane>
{
    protected override void CheckItems(ReadOnlySpan<CanvasPane> range)
    {
        base.CheckItems(range);
        ThrowIfAnyNull(range);
    }
}
