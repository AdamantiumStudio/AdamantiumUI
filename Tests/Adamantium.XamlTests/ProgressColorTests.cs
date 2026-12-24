using System.Threading.Tasks;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A progress bar and a progress ring are the theme's accent unless they are given a brush of their own.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class ProgressColorTests<TTheme> where TTheme : Theme, new()
{
    [SetUp]
    public void Fresh() => HeadlessApplication.Start<TTheme>();

    [Test]
    public async Task ABar_IsTheAccent_UntilItIsGivenABrush()
    {
        var bar = new ProgressBar { Width = 200, Value = 50 };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();
        var fill = (Border)bar.GetTemplateChild("PART_Indicator");
        var first = fill.Background;

        bar.IndicatorBrush = Brushes.OrangeRed;
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Not.Null.And.SameAs(UIAppContext.Current.ThemeManager.CurrentTheme.AccentFillColorDefault));
            Assert.That(fill.Background, Is.SameAs(Brushes.OrangeRed));
        });
    }

    [Test]
    public async Task ThePieceOfABarOfUnknownLength_HasTheSameBrush()
    {
        var bar = new ProgressBar { Width = 200, IsIndeterminate = true, IndicatorBrush = Brushes.OrangeRed };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();

        var piece = (Border)((Adamantium.UI.Controls.Panels.Grid)bar.GetTemplateChild("Across")).Children[0];

        Assert.That(piece.Background, Is.SameAs(Brushes.OrangeRed));
    }

    [Test]
    public async Task ARing_IsTheAccent_UntilItIsGivenABrush()
    {
        var ring = new RingProgressBar { Value = 50 };
        await using var session = Show(ring);
        await session.WaitForIdleAsync();
        var arc = (Ellipse)ring.GetTemplateChild("PART_Indicator");
        var first = arc.Fill;

        ring.IndicatorBrush = Brushes.OrangeRed;
        await session.WaitForIdleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Not.Null.And.SameAs(UIAppContext.Current.ThemeManager.CurrentTheme.AccentFillColorDefault));
            Assert.That(arc.Fill, Is.SameAs(Brushes.OrangeRed));
        });
    }

    [Test]
    public async Task ABar_FollowsItsRange_WhileItsValueStays()
    {
        var bar = new ProgressBar { Width = 200, Value = 50 };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();

        bar.Maximum = 200;
        await session.WaitForIdleAsync();

        Assert.That(((IUIComponent)bar.GetTemplateChild("PART_Indicator")).Bounds.Width, Is.EqualTo(50).Within(0.5));
    }

    private static AutomationSession Show(IUIComponent content) => AutomationSession.InProcess(
        new Window { Width = 400, Height = 400, ClientWidth = 400, ClientHeight = 400, Content = content });
}
