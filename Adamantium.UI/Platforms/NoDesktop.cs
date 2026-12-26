using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms;

/// <summary>A page in a browser and an iPad have no desktop to place windows on and tell of no monitors: what covers a
/// window is drawn inside it.</summary>
internal sealed class NoDesktop : IDisplayPlatform
{
    public IReadOnlyList<ScreenInfo> Screens => [];

    public Rect VirtualScreen => default;

    public bool CanPlaceWindows => false;
}
