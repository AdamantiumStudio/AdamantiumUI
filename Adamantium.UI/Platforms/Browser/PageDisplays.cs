using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>A page knows of no monitors, and its windows are canvases among its elements: what covers a window is drawn
/// inside it.</summary>
[SupportedOSPlatform("browser")]
internal sealed class PageDisplays : IDisplayPlatform
{
    public IReadOnlyList<ScreenInfo> Screens => [];

    public Rect VirtualScreen => default;

    public bool CanPlaceWindows => false;
}
