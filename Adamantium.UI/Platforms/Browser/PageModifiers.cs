using System;

namespace Adamantium.UI.Platforms.Browser;

/// <summary>The keys held as an event came, as <c>modifiersOf</c> in input.js packs them.</summary>
[Flags]
internal enum PageModifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4,
    Meta = 8,
    AltGraph = 16,
    CapsLock = 32,
    NumLock = 64
}
