using System.Collections.Generic;

namespace Adamantium.UI.Controls.Docking;

/// <summary>
/// A leaf: one area showing several panes as tabs, one of them active. Panes are referenced BY ID, never by object -
/// the moment a node holds a live pane it stops being data and there is nothing left to serialize.
/// </summary>
public class PaneGroupNode : PaneNode
{
    public List<string> PaneIds { get; } = new();

    /// <summary>Which pane is on top. Clamped to the list, and -1 only while the group is empty (which is a transient
    /// state - an empty group is removed by <see cref="DockingLayout.Normalize"/>).</summary>
    public int ActiveIndex { get; set; } = -1;

    public bool IsEmpty => PaneIds.Count == 0;

    /// <summary>Docked, put away, or being looked at (<see cref="PaneGroupState"/>); both unpinned states take only the measured
    /// room of the strip.</summary>
    public PaneGroupState State { get; set; } = PaneGroupState.Docked;

    /// <summary>Whether the group owns a length of its own - true only while DOCKED. In both folded states the length is
    /// <see cref="Panels.PaneUnit.Auto"/>: the strip and nothing more, a value that belongs to the fold rather than to
    /// anything the user dragged. A revealed panel is no exception - its body is a flyout over the neighbors, so in the
    /// tree it is still only a strip.</summary>
    public bool OwnsLength => State == PaneGroupState.Docked;

    /// <summary>What it was worth before collapsing, so expanding it again is not a fresh guess at a size.</summary>
    public Panels.PaneLength RestoreLength { get; set; } = Panels.PaneLength.Star;

    /// <summary>Whether, put away from the top or the bottom, it ran across the whole area rather than under the center
    /// column only - so it shows and comes back as wide as it was.</summary>
    public bool RestoresAcross { get; set; }

    public void Add(string paneId)
    {
        PaneIds.Add(paneId);
        if (ActiveIndex < 0) ActiveIndex = 0;
    }

    public void Insert(int index, string paneId)
    {
        if (index < 0) index = 0;
        if (index > PaneIds.Count) index = PaneIds.Count;
        PaneIds.Insert(index, paneId);
        if (ActiveIndex < 0) ActiveIndex = 0;
        else if (index <= ActiveIndex) ActiveIndex++;   // the active pane stayed in place, its index moved along
    }

    public bool Remove(string paneId)
    {
        var index = PaneIds.IndexOf(paneId);
        if (index < 0) return false;

        PaneIds.RemoveAt(index);
        // Keep pointing at a real pane: one before it gone, at the same one; the active one gone, at the one after it (its
        // neighbor takes its place), or at the last.
        if (PaneIds.Count == 0) ActiveIndex = -1;
        else if (index < ActiveIndex) ActiveIndex--;
        else if (ActiveIndex >= PaneIds.Count) ActiveIndex = PaneIds.Count - 1;
        return true;
    }
}
