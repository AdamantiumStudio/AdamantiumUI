using Adamantium.Multiverse.Input;
using Adamantium.UI.Platforms.MacOS;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A gamepad whose numbers the system does not tell: its category tells what it can.</summary>
[TestFixture]
public class MacOSGamepadModelTests
{
    [TestCase("DualSense", GamepadModel.DualSense)]
    [TestCase("DualShock 4", GamepadModel.DualShock4)]
    [TestCase("Xbox One", GamepadModel.Xbox)]
    [TestCase("MFi", GamepadModel.Unknown)]
    [TestCase(null, GamepadModel.Unknown)]
    public void TheCategory_TellsTheModel(string category, GamepadModel model) =>
        Assert.That(MacOSGamepad.ModelOf(category), Is.EqualTo(model));
}
