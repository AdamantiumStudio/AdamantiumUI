using System.Linq;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The color controls by the keyboard: Tab stops at the wheel, the square and each bar, and the arrows move
/// the marker there, a hundredth of the surface a press, a tenth with Shift.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class ColorKeysThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task TheArrows_MoveTheWheelsMarker_ThatWay_AndHoldItToTheRim()
    {
        var wheel = new ColorWheel { SelectedColor = Colors.White };
        await using var session = await ShowAsync(wheel);
        await session.PressKeysAsync("Tab");

        for (var i = 0; i < 4; i++) await session.PressKeysAsync("Shift+Up");
        await session.PressKeysAsync("Shift+Up");
        var top = wheel.SelectedColor;
        await session.PressKeysAsync("Shift+Up");
        var held = wheel.SelectedColor;
        for (var i = 0; i < 5; i++) await session.PressKeysAsync("Shift+Down");

        Assert.Multiple(() =>
        {
            Assert.That(top, Is.EqualTo(Colors.Red), "the hue at the top, whole");
            Assert.That(held, Is.EqualTo(Colors.Red), "no further than the rim");
            Assert.That(wheel.SelectedColor, Is.EqualTo(Colors.White), "back in the middle");
        });
    }

    [Test]
    public async Task TabStopsAtTheSquareAndTheBars_AndTheArrowsMoveTheirMarkers()
    {
        var picker = new ColorPicker { SelectedColor = Colors.Red };
        await using var session = await ShowAsync(picker);

        await session.PressKeysAsync("Tab");
        await session.PressKeysAsync("Shift+Left");
        await session.PressKeysAsync("Shift+Down");
        var shade = picker.SelectedColor;
        await session.PressKeysAsync("Tab");
        for (var i = 0; i < 5; i++) await session.PressKeysAsync("Shift+Down");
        var hue = picker.SelectedColor;
        await session.PressKeysAsync("Tab");
        await session.PressKeysAsync("Shift+Down");

        Assert.Multiple(() =>
        {
            Assert.That(shade, Is.EqualTo(new Color(230, 23, 23, 255)), "paler and darker by a tenth");
            Assert.That(hue, Is.EqualTo(new Color(23, 230, 230, 255)), "the hue half the way down");
            Assert.That(picker.SelectedColor, Is.EqualTo(new Color(23, 230, 230, 230)), "a tenth more transparent");
        });
    }

    [Test]
    public async Task AcrossABar_AnArrowGoesToWhatStandsBesideIt()
    {
        var picker = new ColorPicker { SelectedColor = Colors.Red };
        await using var session = await ShowAsync(picker);
        await session.PressKeysAsync("Tab");
        await session.PressKeysAsync("Tab");
        await session.PressKeysAsync("Right");

        var alpha = (IUIComponent)picker.GetTemplateChild("PART_AlphaArea");
        Assert.That(picker.UIContext.Focus.Focused, Is.SameAs(alpha.VisualParent));
        Assert.That(picker.SelectedColor, Is.EqualTo(Colors.Red));
    }

    private static async Task<AutomationSession> ShowAsync(IUIComponent content)
    {
        HeadlessApplication.Start<TTheme>();
        var session = AutomationSession.InProcess(
            new Window { Width = 700, Height = 500, ClientWidth = 700, ClientHeight = 500, Content = content });
        await session.WaitForIdleAsync();
        return session;
    }
}
