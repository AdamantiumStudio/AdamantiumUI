using System;
using Adamantium.Apple.GameController;
using Adamantium.Apple.ObjectiveC;
using Adamantium.MacOS.IOKit;
using Adamantium.Multiverse.Input;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>A gamepad on a Mac, where the device itself can be asked for what GameController does not tell: its maker's
/// numbers, and an Elite's paddles.</summary>
internal sealed class MacOSGamepad : AppleGamepad
{
    private static readonly IntPtr FirstPaddleProperty = ObjCRuntime.RegisterSelector("paddleButton1");

    // Null for a gamepad with no paddles.
    private readonly MacOSElitePaddles _paddles;

    internal MacOSGamepad(IntPtr controller) : base(controller)
    {
        // GameController tells no numbers: the device of the same name among the system's has them.
        Model = HidDevices.TryFind(Name, out var vendor, out var product)
            ? GamepadModels.Of(vendor, product)
            : base.Model;
        if (Model == GamepadModel.XboxElite)
            _paddles = new MacOSElitePaddles(vendor, product);
    }

    public override GamepadModel Model { get; }

    public override void RequestWithheldButtons() => HidAccess.Request();

    protected override GamepadButton FindButtons(IntPtr gamepad)
    {
        var found = base.FindButtons(gamepad);
        if (ReadsPaddlesItself(found) && _paddles.TryRead(out _))
            found |= MacOSElitePaddles.All;

        return found;
    }

    protected override GamepadButton FindWithheldButtons(IntPtr gamepad)
    {
        if (!ReadsPaddlesItself(FindButtons(gamepad)) || !_paddles.IsWithheld)
            return GamepadButton.None;

        return MacOSElitePaddles.All;
    }

    protected override GamepadButton ReadButtons(IntPtr gamepad)
    {
        var pressed = base.ReadButtons(gamepad);
        if (_paddles != null && GCController.PartOf(gamepad, FirstPaddleProperty) == IntPtr.Zero
            && _paddles.TryRead(out var paddles))
            pressed |= paddles;

        return pressed;
    }

    protected override void CloseDevice() => _paddles?.Dispose();

    // GameController gives some Elites' paddles and says nothing of others'.
    private bool ReadsPaddlesItself(GamepadButton found) =>
        _paddles != null && (found & MacOSElitePaddles.All) == 0;
}
