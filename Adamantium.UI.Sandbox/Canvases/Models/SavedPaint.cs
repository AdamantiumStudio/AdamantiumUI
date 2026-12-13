using System.Collections.Generic;

namespace Adamantium.UI.Sandbox.Canvases.Models;

/// <summary>A node's paint as the graph file writes it: its colors and which way they run.</summary>
internal sealed class SavedPaint
{
    public List<SavedPaintStop> Stops { get; set; } = new();
    public double Angle { get; set; }
}
