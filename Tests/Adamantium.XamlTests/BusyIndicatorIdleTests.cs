using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A busy indicator with nothing going on is out of sight, and leaves its place empty.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class BusyIndicatorIdleTests<TTheme> where TTheme : Theme, new()
{
    [TestCase(null)]
    [TestCase("Arc")]
    public async Task AnIdleOne_IsOutOfSight(string look)
    {
        HeadlessApplication.Start<TTheme>();
        var indicator = new BusyIndicator { IsActive = false };
        if (look != null) indicator.Classes.Add(look);
        await using var session = AutomationSession.InProcess(
            new Window { Width = 200, Height = 200, ClientWidth = 200, ClientHeight = 200, Content = indicator });
        await session.WaitForIdleAsync();
        var idle = indicator.Visibility;
        var place = indicator.DesiredSize;

        indicator.IsActive = true;
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(idle, Is.EqualTo(Visibility.Hidden));
            Assert.That(indicator.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(indicator.DesiredSize, Is.EqualTo(place));
        });
    }
}
