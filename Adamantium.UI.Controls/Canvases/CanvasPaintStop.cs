using Adamantium.Mathematics;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>One color of a <see cref="CanvasPaint"/> and where along it the color stands: 0 at the start, 1 at the end.
/// </summary>
public readonly record struct CanvasPaintStop(Color Color, double Offset);
