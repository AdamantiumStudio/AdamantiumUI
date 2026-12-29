using System;
using System.Diagnostics;
using Adamantium.MacOS.IOKit;
using Adamantium.Multiverse.Input;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>An Xbox Elite's paddles read from the device itself, where GameController tells nothing of them: once the
/// user allows it.</summary>
internal sealed class MacOSElitePaddles(int vendorId, int productId) : IDisposable
{
    public const GamepadButton All =
        GamepadButton.Paddle1 | GamepadButton.Paddle2 | GamepadButton.Paddle3 | GamepadButton.Paddle4;

    // The usages of its report on the consumer page: the profile set, 0 for none, and a bit for each paddle.
    private const uint ConsumerPage = 0x0C;
    private const uint ProfileUsage = 0x85;
    private const uint PaddlesUsage = 0x81;

    // How often it is tried again: the permission may be given at any moment.
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(2);

    private HidDevice _device;
    private IntPtr _profile;
    private IntPtr _paddles;
    private long _tried;

    /// <summary>The user is yet to allow it, or has and the program is to be started again.</summary>
    public bool IsWithheld { get; private set; }

    /// <summary>The paddles pressed. False while they cannot be told: with no permission, or with a profile set, when
    /// they press what it maps them to.</summary>
    public bool TryRead(out GamepadButton pressed)
    {
        pressed = GamepadButton.None;
        if (!IsOpen() || !_device.TryRead(_profile, out var profile) || profile != 0
            || !_device.TryRead(_paddles, out var bits))
            return false;

        if ((bits & 1) != 0)
            pressed |= GamepadButton.Paddle1;
        if ((bits & 2) != 0)
            pressed |= GamepadButton.Paddle2;
        if ((bits & 4) != 0)
            pressed |= GamepadButton.Paddle3;
        if ((bits & 8) != 0)
            pressed |= GamepadButton.Paddle4;

        return true;
    }

    private bool IsOpen()
    {
        if (_device != null)
            return true;

        if (_tried != 0 && Stopwatch.GetElapsedTime(_tried) < Retry)
            return false;

        _tried = Stopwatch.GetTimestamp();
        IsWithheld = !HidAccess.IsGranted;
        if (IsWithheld)
            return false;

        _device = HidDevice.Open(vendorId, productId, out var isRefused);
        IsWithheld = isRefused;
        if (_device == null)
            return false;

        _profile = _device.FindInput(ConsumerPage, ProfileUsage);
        _paddles = _device.FindInput(ConsumerPage, PaddlesUsage);
        return true;
    }

    public void Dispose()
    {
        _device?.Dispose();
        _device = null;
    }
}
