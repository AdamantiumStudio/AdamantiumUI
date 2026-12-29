using System;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The gamepads a Mac knows, each asked for what only its device tells as well.</summary>
internal sealed class MacOSGamepadBackend : AppleGamepadBackend
{
    protected override AppleGamepad Open(IntPtr controller) => new MacOSGamepad(controller);
}
