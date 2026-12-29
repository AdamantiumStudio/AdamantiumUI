using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.UI.Rendering;

internal readonly record struct OpenOffscreenLayer(
    IRenderTarget Color,
    uint TextureWidth,
    uint TextureHeight,
    Rectangle<int> Region,
    CachedLayer Entry,
    int Slot,
    ulong Print,
    bool Reusable,
    bool Reused);
