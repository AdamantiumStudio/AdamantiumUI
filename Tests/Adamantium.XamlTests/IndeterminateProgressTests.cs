using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI;
using Adamantium.UI.Automation;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI.Themes.MacOsTheme;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A progress bar that does not know how much is left runs a piece along its track in place of the fill.</summary>
[TestFixture(typeof(Fluent))]
[TestFixture(typeof(Graphite))]
[TestFixture(typeof(MacOs))]
public class IndeterminateProgressTests<TTheme> where TTheme : Theme, new()
{
    [SetUp]
    public void Fresh() => HeadlessApplication.Start<TTheme>();

    [Test]
    public async Task ThePiece_RunsAcrossTheTrack()
    {
        var bar = new ProgressBar { Width = 300, Value = 50, IsIndeterminate = true };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();
        AnimationTime.Pass(0.4);
        var early = Slide(bar, "AcrossSlide").ShiftX;
        AnimationTime.Pass(0.6);

        Assert.Multiple(() =>
        {
            Assert.That(Slide(bar, "AcrossSlide").ShiftX, Is.GreaterThan(early));
            Assert.That(IsShown(bar, "Sweep"), Is.True);
            Assert.That(IsShown(bar, "Across"), Is.True);
            Assert.That(IsShown(bar, "Up"), Is.False);
            Assert.That(IsShown(bar, "PART_Indicator"), Is.False, "half full says nothing here");
        });
    }

    [Test]
    public async Task OnAVerticalBar_ThePiece_RunsUp()
    {
        var bar = new ProgressBar { Height = 300, Orientation = Orientation.Vertical, IsIndeterminate = true };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();
        AnimationTime.Pass(0.4);
        var early = Slide(bar, "UpSlide").ShiftY;
        AnimationTime.Pass(0.6);

        Assert.Multiple(() =>
        {
            Assert.That(Slide(bar, "UpSlide").ShiftY, Is.LessThan(early));
            Assert.That(IsShown(bar, "Up"), Is.True);
            Assert.That(IsShown(bar, "Across"), Is.False);
            Assert.That(((IUIComponent)bar.GetTemplateChild("Sweep")).Bounds.Height, Is.EqualTo(300).Within(0.5));
        });
    }

    [Test]
    public async Task OnceTheAmountIsKnown_TheFillIsBack_AtTheValueOfNow()
    {
        var bar = new ProgressBar { Width = 300, Value = 10, IsIndeterminate = true };
        await using var session = Show(bar);
        await session.WaitForIdleAsync();

        bar.Value = 50;
        bar.IsIndeterminate = false;
        await session.WaitForIdleAsync();
        var stopped = Slide(bar, "AcrossSlide").ShiftX;
        AnimationTime.Pass(0.5);

        Assert.Multiple(() =>
        {
            Assert.That(IsShown(bar, "Sweep"), Is.False);
            Assert.That(IsShown(bar, "PART_Indicator"), Is.True);
            Assert.That(((IUIComponent)bar.GetTemplateChild("PART_Indicator")).Bounds.Width, Is.EqualTo(150).Within(0.5));
            Assert.That(Slide(bar, "AcrossSlide").ShiftX, Is.EqualTo(stopped), "nothing runs on unseen");
        });
    }

    private static AutomationSession Show(ProgressBar bar) => AutomationSession.InProcess(
        new Window { Width = 400, Height = 400, ClientWidth = 400, ClientHeight = 400, Content = bar });

    private static Transform Slide(ProgressBar bar, string name) => (Transform)bar.GetTemplateChild(name);

    private static bool IsShown(ProgressBar bar, string name) =>
        ((IUIComponent)bar.GetTemplateChild(name)).Visibility == Visibility.Visible;
}
