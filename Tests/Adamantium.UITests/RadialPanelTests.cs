using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A radial panel places each child by the angle, radius and anchor set on it, as markup sets them: a panel
/// 200 across, its radius 100.</summary>
public class RadialPanelTests
{
    private static RadialPanel Laid(params Border[] children)
    {
        var panel = new RadialPanel { Width = 200, Height = 200 };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        panel.Measure(new Size<double>(200, 200), force: true);
        panel.Arrange(new Rect(0, 0, 200, 200));
        return panel;
    }

    [Test]
    public void AChild_StandsCenteredOnItsAngleAndRadius()
    {
        var right = new Border { Width = 20, Height = 10 };
        RadialPanel.SetAngle(right, 90);
        RadialPanel.SetRadius(right, 0.5);
        var top = new Border { Width = 20, Height = 10 };
        RadialPanel.SetRadius(top, 1);

        Laid(right, top);

        Assert.Multiple(() =>
        {
            Assert.That(right.Bounds, Is.EqualTo(new Rect(140, 95, 20, 10)), "a quarter turn, halfway out");
            Assert.That(top.Bounds, Is.EqualTo(new Rect(90, -5, 20, 10)), "at the top, on the edge");
        });
    }

    [Test]
    public void AHand_HangsFromTheMiddle_AndADiscFillsItsRadius()
    {
        var hand = new Border { Width = 4 };
        RadialPanel.SetRadius(hand, 0.8);
        RadialPanel.SetAnchor(hand, RadialAnchor.Hand);
        var disc = new Border();
        RadialPanel.SetRadius(disc, 0.5);
        RadialPanel.SetAnchor(disc, RadialAnchor.Disc);

        Laid(hand, disc);

        Assert.Multiple(() =>
        {
            Assert.That(hand.Bounds, Is.EqualTo(new Rect(98, 20, 4, 80)));
            Assert.That(disc.Bounds, Is.EqualTo(new Rect(50, 50, 100, 100)));
        });
    }

    [Test]
    public void AChildMoved_IsPlacedAnew()
    {
        var child = new Border { Width = 10, Height = 10 };
        var panel = Laid(child);

        RadialPanel.SetAngle(child, 180);
        RadialPanel.SetRadius(child, 1);
        panel.Measure(new Size<double>(200, 200), force: true);
        panel.Arrange(new Rect(0, 0, 200, 200));

        Assert.Multiple(() =>
        {
            Assert.That(child.Bounds.X, Is.EqualTo(95).Within(1e-9));
            Assert.That(child.Bounds.Y, Is.EqualTo(195).Within(1e-9));
        });
    }
}
