using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The label of a check box and a radio button goes on to a second line where one line has no room for it.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class LongChoiceLabelTests<TTheme> where TTheme : Theme, new()
{
    private const string Long = "I have read the rules of the station and agree to follow them";

    [SetUp]
    public void Fresh() => HeadlessApplication.Start<TTheme>();

    [Test]
    public Task ACheckBox_WrapsItsLabel() => WrapsItsLabel(new CheckBox(), new CheckBox());

    [Test]
    public Task ARadioButton_WrapsItsLabel() => WrapsItsLabel(new RadioButton(), new RadioButton());

    private static async Task WrapsItsLabel(ToggleButton narrow, ToggleButton free)
    {
        narrow.Content = free.Content = Long;
        narrow.Width = 160;
        free.HorizontalAlignment = HorizontalAlignment.Left;
        var stack = new Adamantium.UI.Controls.Panels.StackPanel { Children = { narrow, free } };
        await using var session = AutomationSession.InProcess(
            new Window { Width = 900, Height = 400, ClientWidth = 900, ClientHeight = 400, Content = stack });
        await session.WaitForIdleAsync();
        var label = (IUIComponent)narrow.GetTemplateChild("PART_ContentPresenter");

        Assert.Multiple(() =>
        {
            Assert.That(label.Bounds.Right, Is.LessThanOrEqualTo(160.5), "the label stays inside");
            Assert.That(narrow.Bounds.Height, Is.GreaterThan(free.Bounds.Height + 12), "on several lines");
            Assert.That(free.Bounds.Width, Is.GreaterThan(300).And.LessThan(700), "one with room takes what its text takes");
        });
    }
}
