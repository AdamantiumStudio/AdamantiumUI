using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering;

/// <summary>Where a unit is drawn now, and by which op of its layer; one flushed form by form is of no order in its op.</summary>
internal readonly record struct LayerDraw(int Op, bool ByForm, long Rank, Rect Bounds);
