using System.Collections.Generic;
using Adamantium.Navigation;
using Adamantium.UI.Controls.Panels;

namespace Adamantium.UI.Controls.Docking;

/// <summary>Where a panel, or one pane of it, stood in a <see cref="DockingLayout"/> before it was carried off.</summary>
internal sealed class PanePlace
{
    public PaneGroupNode Group { get; init; }

    public DockingRoot Root { get; init; }

    public int Index { get; init; }

    public DockZone Zone { get; init; }

    public DockZone Bar { get; init; }

    public int BarIndex { get; init; }

    public bool IsLastOfDocuments { get; init; }

    public bool IsDocument { get; init; }

    public PaneNode Neighbor { get; init; }

    public DockZone SideOfNeighbor { get; init; }

    public PaneLength Length { get; init; }

    public PaneLength RestoreLength { get; init; }

    public bool RestoresAcross { get; init; }

    public Dictionary<PaneNode, PaneLength> RowLengths { get; } = [];
}
