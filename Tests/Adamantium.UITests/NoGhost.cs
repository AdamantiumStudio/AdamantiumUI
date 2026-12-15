using System;
using Adamantium.UI.Core.Input;

namespace Adamantium.UITests;

/// <summary>A drag ghost for tests that shows nothing.</summary>
internal sealed class NoGhost : IDragGhost
{
    public void Show(byte[] premultipliedBgra, int width, int height, int screenX, int screenY) { }

    public void Move(int screenX, int screenY) { }

    public void Hide() { }

    public uint Dpi => 96;

    public event Action<uint> DpiChanged { add { } remove { } }

    public void Dispose() { }
}
