using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.XamlTests;

/// <summary>The system cursor of a desktop nobody sees: at its corner, moved by nothing.</summary>
internal sealed class CursorInTheCorner : INativeMouse
{
    public PixelPoint Position { get; set; }
}
