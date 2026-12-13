using Adamantium.Mathematics;
using Adamantium.UI.Controls.Canvases;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A graph's paint is a value: equal by what it says, and turned into a brush and back without changing.</summary>
[TestFixture]
public class CanvasPaintTests
{
    private static CanvasPaint Glow(double angle) =>
        new([new CanvasPaintStop(Colors.Red, 0), new CanvasPaintStop(Colors.Gold, 0.6)], angle);

    [Test]
    public void TwoPaintsThatSayTheSameAreEqual()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Glow(30), Is.EqualTo(Glow(30)));
            Assert.That(Glow(30) == Glow(390), Is.True, "a full turn is the same direction");
            Assert.That(Glow(30), Is.Not.EqualTo(Glow(31)));
            Assert.That((CanvasPaint)Colors.Red, Is.EqualTo(new CanvasPaint([new CanvasPaintStop(Colors.Red, 0)], 45)),
                "a plain color has no direction");
            Assert.That((CanvasPaint)Colors.Red == null, Is.False);
        });
    }

    [TestCase(0)]
    [TestCase(90)]
    [TestCase(-135)]
    public void APaintMadeIntoABrushReadsBackTheSame(double angle)
    {
        var brush = Glow(angle).MakeBrush();

        Assert.That(brush, Is.TypeOf<LinearGradientBrush>());
        Assert.That(CanvasPaint.From(brush), Is.EqualTo(Glow(angle)));
    }

    [Test]
    public void APlainPaintIsAPlainBrush()
    {
        var brush = ((CanvasPaint)Colors.Blue).MakeBrush();

        Assert.That(brush, Is.TypeOf<SolidColorBrush>());
        Assert.That(((SolidColorBrush)brush).Color, Is.EqualTo(Colors.Blue));
        Assert.That(CanvasPaint.From(new RadialGradientBrush()), Is.Null, "a paint cannot say a radial gradient");
    }
}
