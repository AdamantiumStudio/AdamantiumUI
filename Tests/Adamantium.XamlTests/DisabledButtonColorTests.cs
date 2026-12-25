using System.Linq;
using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Buttons;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The label of a disabled button is dimmed once: by its content's opacity, not by its color too.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class DisabledButtonColorTests<TTheme> where TTheme : Theme, new()
{
    [Test]
    public async Task TheLabel_IsDimmedOnce()
    {
        HeadlessApplication.Start<TTheme>();
        var button = new Button { Content = "Sign in", IsEnabled = false };
        await using var session = AutomationSession.InProcess(
            new Window { Width = 300, Height = 100, ClientWidth = 300, ClientHeight = 100, Content = button });
        await session.WaitForIdleAsync();

        var content = button.GetVisualDescendants().OfType<ContentPresenter>().First();
        var color = ((SolidColorBrush)content.Foreground).Color;

        Assert.That(color.A / 255.0 * content.Opacity, Is.InRange(0.35, 0.41));
    }

    // A bright outline round a gray button reads as the ring of the focus.
    [Test]
    public async Task TheAccentButton_LosesItsOutlineWithItsFill()
    {
        HeadlessApplication.Start<TTheme>();
        var button = new Button { Content = "Ready", Classes = Classes.Parse("Accent"), IsEnabled = false };
        await using var session = AutomationSession.InProcess(
            new Window { Width = 300, Height = 100, ClientWidth = 300, ClientHeight = 100, Content = button });
        await session.WaitForIdleAsync();

        var border = button.GetVisualDescendants().OfType<Border>().First();
        var outline = ((SolidColorBrush)border.BorderBrush).Color;

        Assert.That(outline, Is.Not.EqualTo(((SolidColorBrush)button.Background).Color));
    }
}
