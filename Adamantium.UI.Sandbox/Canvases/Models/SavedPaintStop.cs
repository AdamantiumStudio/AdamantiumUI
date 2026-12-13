namespace Adamantium.UI.Sandbox.Canvases.Models;

/// <summary>One color of a <see cref="SavedPaint"/> and where it stands.</summary>
internal sealed class SavedPaintStop
{
    /// <summary>R, G, B, A.</summary>
    public int[] Color { get; set; }
    public double Offset { get; set; }
}
