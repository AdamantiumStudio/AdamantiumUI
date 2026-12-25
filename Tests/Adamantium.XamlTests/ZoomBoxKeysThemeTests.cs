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

/// <summary>With the focus in a zoom box, its keys zoom it and its arrows move the view over content larger than it.
/// </summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class ZoomBoxKeysThemeTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task TheKeys_ZoomInAndOut_ToTheOwnSize_AndToTheWhole()
    {
        var box = new ZoomBox
        {
            Width = 300, Height = 200, ZoomStep = 2, ZoomSmoothRate = 0,
            Content = new Border { Width = 600, Height = 400 }
        };
        await using var session = await ShowAsync(box);
        await session.PressKeysAsync("Tab");

        await session.PressKeysAsync("Ctrl+OemPlus");
        var larger = box.ScaleX;
        await session.PressKeysAsync("Ctrl+OemMinus");
        await session.PressKeysAsync("Ctrl+OemMinus");
        var smaller = box.ScaleX;
        await session.PressKeysAsync("Ctrl+D0");
        var own = box.ScaleX;
        await session.PressKeysAsync("Ctrl+D9");
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(larger, Is.EqualTo(2).Within(0.001));
            Assert.That(smaller, Is.EqualTo(0.5).Within(0.001));
            Assert.That(own, Is.EqualTo(1).Within(0.001));
            Assert.That(box.FitsContent, Is.True);
            Assert.That(box.ScaleX, Is.InRange(0.4, 0.5));
        });
    }

    [Test]
    public async Task TheArrows_MoveTheView_AndLeaveItAtItsEnds()
    {
        var box = new ZoomBox { Width = 300, Height = 200, Content = new Border { Width = 600, Height = 400 } };
        var beside = new Button { Content = "Beside" };
        await using var session = await ShowAsync(new StackPanel { Children = { beside, box } });
        box.Focus();

        await session.PressKeysAsync("Right");
        await session.PressKeysAsync("Down");
        await session.WaitForIdleAsync();
        var moved = new Vector2<double>(box.OffsetX, box.OffsetY);
        for (var i = 0; i < 4; i++) await session.PressKeysAsync("Up");

        Assert.That(moved, Is.EqualTo(new Vector2<double>(40, 40)));
        Assert.That(beside.UIContext.Focus.Focused, Is.SameAs(beside), "at the top the arrow goes on to the button above");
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
