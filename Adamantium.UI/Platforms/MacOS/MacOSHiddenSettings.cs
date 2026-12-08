using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>What a hidden application reads of the system: the user's languages, which the keyboard and the text go by.
/// Its timings and distances stay the desktop defaults: those of the hand at the computer, and of the screen its cursor
/// is on, are not the hidden run's, which would then differ from Mac to Mac.</summary>
internal sealed class MacOSHiddenSettings(MacOSInput input) : INativePlatformSettings
{
    public uint DoubleClickTime => PlatformSettings.DefaultDoubleClickTime;

    public Size<double> DoubleClickSize =>
        new(PlatformSettings.DefaultDragDistance, PlatformSettings.DefaultDragDistance);

    public uint HoverTime => PlatformSettings.DefaultHoverTime;

    public Size<double> DragThreshold =>
        new(PlatformSettings.DefaultDragDistance, PlatformSettings.DefaultDragDistance);

    public uint KeyRepeatDelay => PlatformSettings.DefaultKeyRepeatDelay;

    public uint KeyRepeatInterval => PlatformSettings.DefaultKeyRepeatInterval;

    public IReadOnlyList<string> UserLanguages => input.UserLanguages;
}
