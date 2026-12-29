using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI3D.Tests;

/// <summary>The desktop's mouse of an application around the scene, standing wherever it is put.</summary>
internal sealed class DesktopMouse : INativeMouse
{
    public PixelPoint Position { get; set; }
}
