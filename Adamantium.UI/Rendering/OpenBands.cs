using Adamantium.Graphics.Core;

namespace Adamantium.UI.Rendering;

internal readonly record struct OpenBands(IRenderTarget Texture, CachedLayer Entry, int Slot);
