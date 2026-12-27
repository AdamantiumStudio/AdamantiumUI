using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using NUnit.Framework;

namespace Adamantium.UITests;

[TestFixture]
public class FlexPanelTests
{
    [TestCase(400, new[] { 50.0, 100, 230 })]
    [TestCase(250, new[] { 50.0, 100, 80 })]
    [TestCase(210, new[] { 50.0, 60, 80 })]
    [TestCase(150, new[] { 50.0, 40, 80 })]
    public void ALine_ShortensTheOneThatYields_AndLengthensTheOneThatGrows(double width, double[] lengths)
    {
        var panel = Line(Orientation.Horizontal, Part(50), Part(basis: 100, minLength: 40), Part(basis: 80, grow: 1));

        Lay(panel, width, 30);

        Assert.That(panel.Children.Select(child => child.Bounds.Width), Is.EqualTo(lengths).Within(0.01));
    }

    [Test]
    public void TheLowestPriority_YieldsFirst_AndOfTheSameTheLater()
    {
        var panel = Line(Orientation.Horizontal, Part(basis: 100, minLength: 50, priority: 1),
            Part(basis: 100, minLength: 50), Part(basis: 100, minLength: 50));

        Lay(panel, 250, 30);

        Assert.That(panel.Children.Select(child => child.Bounds.Width), Is.EqualTo(new[] { 100.0, 80, 50 }).Within(0.01));
    }

    [Test]
    public void WithRoomForAnything_TheLineIsAsLongAsItAsks()
    {
        var panel = Line(Orientation.Horizontal, Part(50), Part(basis: 330, minLength: 120), Part(basis: 80, grow: 1));

        panel.Measure(new Size<double>(double.PositiveInfinity, 30));

        Assert.That(panel.DesiredSize.Width, Is.EqualTo(480).Within(0.01));
    }

    [Test]
    public void ACollapsedChild_TakesNeitherLengthNorGap()
    {
        var gone = Part(50);
        gone.Visibility = Visibility.Collapsed;
        var panel = Line(Orientation.Horizontal, Part(50), gone, Part(50));

        Lay(panel, 300, 30);

        Assert.That(panel.Children[2].Bounds.X, Is.EqualTo(60).Within(0.01));
    }

    [Test]
    public void AColumn_SharesItsHeight()
    {
        var panel = Line(Orientation.Vertical, new Border { Height = 20 }, Part(basis: 10, grow: 1), Part(basis: 10, grow: 3));

        Lay(panel, 100, 140);

        Assert.Multiple(() =>
        {
            Assert.That(panel.Children.Select(child => child.Bounds.Height), Is.EqualTo(new[] { 20.0, 30, 70 }).Within(0.01));
            Assert.That(panel.Children[1].Bounds.Width, Is.EqualTo(100).Within(0.01));
        });
    }

    [Test]
    public void ABasisChanged_LaysTheLineAgain()
    {
        var panel = Line(Orientation.Horizontal, Part(basis: 100), Part(basis: 10, grow: 1));
        Lay(panel, 300, 30);

        FlexPanel.SetBasis((Border)panel.Children[0], 200);
        Lay(panel, 300, 30);

        Assert.That(panel.Children[1].Bounds.Width, Is.EqualTo(90).Within(0.01));
    }

    private static FlexPanel Line(Orientation orientation, params Border[] parts)
    {
        var panel = new FlexPanel { Orientation = orientation, Spacing = 10 };
        foreach (var part in parts)
        {
            panel.Children.Add(part);
        }

        return panel;
    }

    private static Border Part(double width = double.NaN, double basis = double.NaN, double minLength = double.NaN,
        double grow = 0, int priority = 0)
    {
        var part = new Border { Width = width };
        FlexPanel.SetBasis(part, basis);
        FlexPanel.SetMinLength(part, minLength);
        FlexPanel.SetGrow(part, grow);
        FlexPanel.SetShrinkPriority(part, priority);
        return part;
    }

    private static void Lay(FlexPanel panel, double width, double height)
    {
        panel.Measure(new Size<double>(width, height));
        panel.Arrange(new Rect(0, 0, width, height));
    }
}
