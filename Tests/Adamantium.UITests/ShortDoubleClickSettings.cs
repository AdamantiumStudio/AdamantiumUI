using Adamantium.Mathematics;
using Adamantium.UI.Core.Input;

namespace Adamantium.UITests;

/// <summary>A platform whose double click lasts 20 ms, so a test waits a double click's time out quickly.</summary>
internal sealed class ShortDoubleClickSettings : INativePlatformSettings
{
    public uint DoubleClickTime => 20;

    public Size<double> DoubleClickSize => new(4, 4);

    public Size<double> DragThreshold => new(4, 4);

    public uint HoverTime => 400;

    public uint KeyRepeatDelay => 500;

    public uint KeyRepeatInterval => 33;
}
