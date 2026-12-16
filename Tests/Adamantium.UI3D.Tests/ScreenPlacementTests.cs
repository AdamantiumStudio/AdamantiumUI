using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Where an entity's controls stand on the screen: projected by the camera, one above another over the point.
/// </summary>
[TestFixture]
public class ScreenPlacementTests
{
    private const float Width = 200;
    private const float Height = 100;

    // A camera at the origin looking along +Z, 90 degrees wide.
    private static readonly Matrix4x4F ViewProjection =
        Matrix4x4.CreatePerspectiveFovLH(MathF.PI / 2, Width / Height, 0.1f, 1000f);

    [Test]
    public void APointAhead_IsProjected_ToTheMiddleOfTheScreen()
    {
        var shown = ScreenPlacement.TryProject(new Vector3F(0, 0, 10), Vector3F.UnitZ, ViewProjection, Width, Height, 0,
            out var pixel);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.True);
            Assert.That(pixel.X, Is.EqualTo(Width / 2).Within(0.01f));
            Assert.That(pixel.Y, Is.EqualTo(Height / 2).Within(0.01f));
        });
    }

    [Test]
    public void APointBehindTheCamera_IsNotShown()
    {
        var shown = ScreenPlacement.TryProject(new Vector3F(0, 0, -10), Vector3F.UnitZ, ViewProjection, Width, Height,
            0, out _);

        Assert.That(shown, Is.False);
    }

    [TestCase(10f, 20f, ExpectedResult = true)]
    [TestCase(30f, 20f, ExpectedResult = false)]
    [TestCase(30f, 0f, ExpectedResult = true)]
    public bool APoint_IsShown_NoFartherThanTheFarthestDistance(float distance, float farthest)
    {
        return ScreenPlacement.TryProject(new Vector3F(0, 0, distance), Vector3F.UnitZ, ViewProjection, Width, Height,
            farthest, out _);
    }

    [Test]
    public void ARoot_Stretched_StandsByTheMiddleOfItsBottomEdge_OnThePoint_OnWholePixels()
    {
        var placed = ScreenPlacement.Against(new Vector2F(100.4f, 50.6f), new SizeF(61, 20), HorizontalAlignment.Stretch,
            VerticalAlignment.Stretch);

        Assert.Multiple(() =>
        {
            Assert.That(placed.Bounds, Is.EqualTo(new RectangleF(70, 31, 61, 20)));
            Assert.That(placed.Anchor.X, Is.EqualTo(30.4f).Within(0.001f), "the point as it falls in the root");
            Assert.That(placed.Anchor.Y, Is.EqualTo(19.6f).Within(0.001f));
        });
    }

    [TestCase(HorizontalAlignment.Right, VerticalAlignment.Bottom, 100f, 50f)]
    [TestCase(HorizontalAlignment.Left, VerticalAlignment.Top, 40f, 30f)]
    [TestCase(HorizontalAlignment.Center, VerticalAlignment.Center, 70f, 40f)]
    public void ARoot_StandsAgainstThePoint_ByItsAlignment(HorizontalAlignment horizontal, VerticalAlignment vertical,
        float x, float y)
    {
        var placed = ScreenPlacement.Against(new Vector2F(100, 50), new SizeF(60, 20), horizontal, vertical);

        Assert.That(placed.Bounds, Is.EqualTo(new RectangleF(x, y, 60, 20)));
    }

    [TestCase(HorizontalAlignment.Right, VerticalAlignment.Bottom, 92f, 53f)]
    [TestCase(HorizontalAlignment.Left, VerticalAlignment.Top, 36f, 25f)]
    [TestCase(HorizontalAlignment.Center, VerticalAlignment.Center, 64f, 39f)]
    public void ARootsMargin_MovesItOffThePoint_OrOverIt_AndIsNoPartOfIt(HorizontalAlignment horizontal,
        VerticalAlignment vertical, float x, float y)
    {
        var placed = ScreenPlacement.Against(new Vector2F(100, 50), new SizeF(60, 20), horizontal, vertical,
            new Thickness(-8, 3, 4, 5));

        Assert.Multiple(() =>
        {
            Assert.That(placed.Bounds, Is.EqualTo(new RectangleF(x, y, 60, 20)));
            Assert.That(placed.Anchor, Is.EqualTo(new Vector2F(100 - x, 50 - y)), "the point as it falls in the root itself");
        });
    }

    [TestCase(0)]
    [TestCase(-8)]
    [TestCase(30)]
    public void ARoot_StandsByItsOwnCorner_WhateverItsMargin(double margin)
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var plate = new UIRoot3D { Content = new Border { Width = 60, Height = 20 }, Margin = new Thickness(margin) };
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(plate);
        overlay.UpdateLayout(400, 300);

        plate.StandAt(100, 50, 0, Matrix4x4<double>.Identity);

        Assert.That(plate.TransformBoundsToVisual(overlay), Is.EqualTo(new Rect(100, 50, 60, 20)));
    }

    [TestCase(5f, 0f, 10f, ExpectedResult = 0.5f)]
    [TestCase(-1f, 0f, 10f, ExpectedResult = 0f)]
    [TestCase(12f, 0f, 10f, ExpectedResult = 1f)]
    [TestCase(5f, 10f, 10f, ExpectedResult = 0f)]
    public float ABar_IsFilled_AsFarAsItsValueIsFromItsMinimumTowardsItsMaximum(float value, float minimum,
        float maximum)
    {
        return new ProgressBar3D { Value = value, Minimum = minimum, Maximum = maximum }.Filled;
    }
}
