using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering.Retained;

/// <summary>A pending shape as <see cref="DrawOrderGrid"/> keeps it: its box, where the flush draws it, and the next
/// shape stored in the same cell (-1 for none).</summary>
internal readonly record struct DrawnArea(Rect Bounds, int Order, int Next);
