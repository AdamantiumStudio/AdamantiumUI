using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Animation;
using Adamantium.UI.Rendering;
using Adamantium.UI.Rendering.RenderUnits;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UITests.Rendering;

// Soft edges and a reflection are an element's own, as its shadow is: drawn through a layer, the edge melting in from the
// element's outline, the mirror image laid under its bottom edge and fading away downward.
[TestFixture]
[Category("Gpu")]
public class SoftEdgeReflectionRenderTests
{
    private IGraphicsDevice _device;

    [SetUp]
    public void SetUp() => _device = GpuTestDevice.Device;

    [TearDown]
    public void TearDown() => TreeLoop.Animations.Reset();

    // A 40x40 element at (4,4) painting its top half red and its bottom half lime, over blue.
    private static (TestRoot Root, TestControl Element) Element(Action<TestControl> set)
    {
        var root = new TestRoot(64, 128);
        var element = new TestControl
        {
            RenderAction = s => s
                .DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 20))
                .DrawRectangle(Brushes.Lime, new Rect(0, 20, 40, 20))
        };
        element.Bounds = new Rect(4, 4, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        set(element);
        root.Add(element);
        return (root, element);
    }

    private uint[] Render(TestRoot root, params (int X, int Y)[] at) => Render(root, new StubResourceFactory(), at);

    private uint[] Render(TestRoot root, IResourceFactory resources, params (int X, int Y)[] at)
    {
        var factory = new RenderUnitFactory(_device, resources);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(renderer.RenderFrame(root), Is.True);
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"soft_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            var pixels = new uint[at.Length];
            for (var i = 0; i < at.Length; i++)
            {
                pixels[i] = px.GetPixel<uint>(at[i].X, at[i].Y);
            }

            return pixels;
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // Drawn, changed, drawn again by the same renderer: what the cache keeps across the change is what is tested.
    private uint[] RenderChanged(TestRoot root, Action change, params (int X, int Y)[] at) =>
        RenderChanged(root, new StubResourceFactory(), change, at);

    private uint[] RenderChanged(TestRoot root, IResourceFactory resources, Action change, params (int X, int Y)[] at)
    {
        var factory = new RenderUnitFactory(_device, resources);
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();
        change();
        Assert.That(renderer.RenderFrame(root), Is.True);
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"soft_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0);
            var pixels = new uint[at.Length];
            for (var i = 0; i < at.Length; i++)
            {
                pixels[i] = px.GetPixel<uint>(at[i].X, at[i].Y);
            }

            return pixels;
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private static int Red(uint pixel) => (int)(pixel & 0xFF);

    private static int Green(uint pixel) => (int)((pixel >> 8) & 0xFF);

    private static int Blue(uint pixel) => (int)((pixel >> 16) & 0xFF);

    [Test]
    public void ASoftEdge_MeltsTheElementFromItsOutlineIn()
    {
        var (root, _) = Element(e => e.SoftEdge = 10);

        var px = Render(root, (5, 19), (9, 19), (24, 19));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.LessThan(90), "faint a pixel in from the edge");
            Assert.That(Red(px[1]), Is.InRange(150, 225), "half way through the fade, most of it - it eases in");
            Assert.That(Red(px[2]), Is.GreaterThan(240), "past the fade, all of it");
        });
    }

    // The fade follows what the element draws, not its box: a corner the clip rounds fades along the curve.
    [Test]
    public void ASoftEdge_FollowsWhatTheElementDraws()
    {
        var (square, _) = Element(e => e.SoftEdge = 4);
        var (rounded, _) = Element(e =>
        {
            e.SoftEdge = 4;
            e.ClipToBounds = true;
            e.ClipCornerRadius = new ProceduralGeometry.CornerRadius(12);
        });

        var px = (8, 8);
        Assert.Multiple(() =>
        {
            Assert.That(Red(Render(square, px)[0]), Is.GreaterThan(220), "four pixels in from both square edges, nearly all");
            Assert.That(Red(Render(rounded, px)[0]), Is.InRange(40, 190), "a pixel and a half inside the curve, fading");
        });
    }

    [Test]
    public void ASoftEdge_FollowsAnEllipse()
    {
        var (root, _) = Element(e =>
        {
            e.SoftEdge = 6;
            e.RenderAction = s => s.DrawEllipse(new Rect(0, 0, 40, 40), Brushes.Red, 0, 360, ProceduralGeometry.Shapes.EllipseType.EdgeToEdge);
        });

        // On the diagonal, two pixels inside the circle; and its middle.
        var px = Render(root, (11, 11), (24, 24));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.LessThan(170), "near the curve, fading");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "the middle in full");
        });
    }

    // A layer kept from the frame before is faded again when only the width changes.
    [Test]
    public void ASoftEdgeChanged_OnAKeptLayer_FadesAgain()
    {
        var (root, element) = Element(e => e.SoftEdge = 2);

        var px = RenderChanged(root, () => element.SoftEdge = 12, (6, 19), (24, 19));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.LessThan(120), "two pixels in, deep in the wider fade");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "the middle in full");
        });
    }

    // A container that draws nothing itself keeps its layer when only its child is drawn; widening its soft edge must
    // fade that kept drawing again, over the target it was laid on.
    [Test]
    public void ASoftEdgeChanged_OnAContainerKeptWhole_FadesAgain()
    {
        var root = new TestRoot(64, 128);
        var holder = new TestControl { SoftEdge = 2 };
        holder.Bounds = new Rect(4, 4, 40, 40);
        holder.RenderSize = new Size<double>(40, 40);
        var child = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Lime, new Rect(0, 0, 40, 40)) };
        child.Bounds = new Rect(0, 0, 40, 40);
        child.RenderSize = new Size<double>(40, 40);
        holder.Add(child);
        root.Add(holder);

        var px = RenderChanged(root, () => holder.SoftEdge = 12, (6, 24));

        Assert.That(Green(px[0]), Is.LessThan(120), "two pixels in, deep in the wider fade");
    }

    // The window's edge is no outline: an element running past it does not fade there.
    [Test]
    public void ASoftEdge_DoesNotFadeWhereAClipCutsTheDrawing()
    {
        var (root, _) = Element(e =>
        {
            e.SoftEdge = 8;
            e.Bounds = new Rect(-30, 4, 60, 40);
            e.RenderSize = new Size<double>(60, 40);
            e.RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 60, 40));
        });

        var px = Render(root, (1, 24), (28, 24));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(240), "thirty pixels in, at the window's edge: in full");
            Assert.That(Red(px[1]), Is.LessThan(120), "two pixels in from its own edge: fading");
        });
    }

    // An element that clips itself fades at its own edge even where its content runs on past the window: its own clip,
    // not the window's, is what cuts it there.
    [Test]
    public void ASoftEdge_FadesAtItsOwnClip_ThoughItsContentRunsPastTheWindow()
    {
        var root = new TestRoot(64, 128);
        var holder = new TestControl { SoftEdge = 8, ClipToBounds = true };
        holder.Bounds = new Rect(20, 4, 30, 40);
        holder.RenderSize = new Size<double>(30, 40);
        var child = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Lime, new Rect(0, 0, 100, 40)) };
        child.Bounds = new Rect(-40, 0, 100, 40);
        child.RenderSize = new Size<double>(100, 40);
        holder.Add(child);
        root.Add(holder);

        var px = Render(root, (21, 24));

        Assert.That(Green(px[0]), Is.LessThan(120), "a pixel inside its own left edge, faded");
    }

    // A shape whose band reads a distance field baked from its mesh wears it from its very first frame, soft-edged too.
    [TestCase(false)]
    [TestCase(true)]
    public void AShapesGlow_ShowsFromItsFirstFrame_UnderASoftEdge(bool shownLater)
    {
        var root = new TestRoot(64, 128);
        var star = new Adamantium.UI.Controls.Shapes.Polygon
        {
            Points = new Adamantium.UI.Core.Collections.PointsCollection
            {
                new Vector2<double>(20, 0), new Vector2<double>(26, 14), new Vector2<double>(40, 14), new Vector2<double>(29, 23), new Vector2<double>(33, 38),
                new Vector2<double>(20, 29), new Vector2<double>(7, 38), new Vector2<double>(11, 23), new Vector2<double>(0, 14), new Vector2<double>(14, 14)
            },
            Fill = Brushes.Lime,
            Aura = new Aura { Radius = 8, Color = Colors.White, Opacity = 1 },
            SoftEdge = 4
        };
        root.Add(star);
        star.Measure(new Size<double>(40, 40));
        star.Arrange(new Rect(12, 12, 40, 40));

        // Just above the top point, outside the shape: only the glow can be there.
        var resources = new DeviceResourceFactory(_device);
        uint[] px;
        if (shownLater)
        {
            star.Visibility = Visibility.Collapsed;
            px = RenderChanged(root, resources, () =>
            {
                star.Visibility = Visibility.Visible;
                star.Measure(new Size<double>(40, 40));
                star.Arrange(new Rect(12, 12, 40, 40));
            }, (32, 10));
        }
        else
        {
            px = Render(root, resources, (32, 10));
        }

        Assert.That(Red(px[0]), Is.GreaterThan(40));
    }

    // An opacity mask reaches everything the element shows, its glow included.
    [Test]
    public void AnOpacityMask_HidesASoftEdgedElementsGlowToo()
    {
        var (root, _) = Element(e =>
        {
            e.Aura = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
            e.SoftEdge = 6;
            e.OpacityMask = new SolidColorBrush(Colors.White) { Opacity = 0 };
        });

        Assert.That(Red(Render(root, (24, 2))[0]), Is.LessThan(10));
    }

    // Under a translucent soft-edged element its glow lies only under the fading rim, not across it.
    [Test]
    public void ASoftEdgedGlow_LiesUnderTheRimOnly()
    {
        var glow = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
        var (soft, _) = Element(e =>
        {
            e.Aura = glow;
            e.SoftEdge = 6;
            e.Opacity = 0.3;
        });
        var (plain, _) = Element(e =>
        {
            e.Aura = glow;
            e.IsLayer = true;
            e.Opacity = 0.3;
        });

        // In the lime half, which has no red: any red there is the white glow showing through.
        var middle = (24, 30);
        Assert.Multiple(() =>
        {
            Assert.That(Red(Render(plain, middle)[0]), Is.LessThan(10), "a translucent layer with no glow beneath it");
            Assert.That(Red(Render(soft, middle)[0]), Is.LessThan(10), "nor under the soft-edged one's middle");
        });
    }

    [Test]
    public void ASoftEdgedElement_IsAsTranslucentAsItsOpacity()
    {
        var (soft, _) = Element(e =>
        {
            e.SoftEdge = 6;
            e.Opacity = 0.3;
        });

        Assert.That(Green(Render(soft, (24, 30))[0]), Is.InRange(66, 86), "lime at three tenths");
    }

    [Test]
    public void AnOpacityChange_ReachesTheGlowUnderASoftEdge()
    {
        var glow = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
        var (changed, element) = Element(e =>
        {
            e.Aura = glow;
            e.SoftEdge = 6;
        });
        var (fresh, _) = Element(e =>
        {
            e.Aura = glow;
            e.SoftEdge = 6;
            e.Opacity = 0.3;
        });

        var outside = (24, 2);
        var afterChange = RenderChanged(changed, () => element.Opacity = 0.3, outside)[0];

        Assert.That(Red(afterChange), Is.EqualTo(Red(Render(fresh, outside)[0])).Within(4));
    }

    // A soft-edged element's own glow is part of it: its reflection mirrors that too.
    [Test]
    public void ASoftEdgedElementsReflection_MirrorsItsGlowToo()
    {
        var glow = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
        var (plain, _) = Element(e =>
        {
            e.Aura = glow;
            e.Reflection = new Reflection { Size = 1, Opacity = 1 };
        });
        var (soft, _) = Element(e =>
        {
            e.Aura = glow;
            e.SoftEdge = 4;
            e.Reflection = new Reflection { Size = 1, Opacity = 1 };
        });

        // The floor at the element's edge, row 44: the glow over the top edge, row 1, mirrored at row 86.
        var mirroredGlow = (24, 86);
        var p = Red(Render(plain, mirroredGlow)[0]);
        Assert.Multiple(() =>
        {
            Assert.That(p, Is.GreaterThan(40));
            Assert.That(Red(Render(soft, mirroredGlow)[0]), Is.EqualTo(p).Within(8));
        });
    }

    // Only what the element draws fades: its own glow stays whole around it.
    [Test]
    public void ASoftEdge_LeavesTheElementsOwnGlowWhole()
    {
        var glow = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
        var (plain, _) = Element(e => e.Aura = glow);
        var (soft, _) = Element(e =>
        {
            e.Aura = glow;
            e.SoftEdge = 8;
        });

        var outside = (24, 2);   // two pixels above the top edge
        Assert.That(Red(Render(soft, outside)[0]), Is.EqualTo(Red(Render(plain, outside)[0])).Within(4));
    }

    [Test]
    public void ASoftEdge_FollowsARectanglesOwnCorners()
    {
        var root = new TestRoot(64, 128);
        var rectangle = new Adamantium.UI.Controls.Shapes.Rectangle
        {
            Fill = Brushes.Red,
            CornerRadius = new ProceduralGeometry.CornerRadius(12),
            SoftEdge = 4
        };
        root.Add(rectangle);
        rectangle.Measure(new Size<double>(40, 40));
        rectangle.Arrange(new Rect(4, 4, 40, 40));

        var px = Render(root, (8, 8), (24, 24));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.InRange(40, 190), "a pixel and a half inside its rounded corner, fading");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "the middle in full");
        });
    }

    [Test]
    public void AReflection_MirrorsTheElementUnderItsBottomEdge_AndFadesAway()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1 });

        // The bottom edge is row 44: the lime half is mirrored first, then the red one.
        var px = Render(root, (24, 46), (24, 70), (24, 86), (24, 100));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.GreaterThan(200), "right under the edge, the lime, nearly as strong");
            Assert.That(Red(px[1]), Is.InRange(60, 200), "further down, the red, fading");
            Assert.That(Red(px[1]), Is.LessThan(Red(Render(Element(e => { }).Root, (24, 10))[0])), "weaker than itself");
            Assert.That(Red(px[2]) + Green(px[2]), Is.LessThan(20), "past its length, gone");
            Assert.That(Blue(px[3]), Is.GreaterThan(240), "and the background below untouched");
        });
    }

    // The floor is the element's own edge, however far its glow reaches below it: with no distance the mirrored element
    // begins right at its edge, and the glow over its top edge is turned over under the mirrored element.
    [Test]
    public void AReflection_BeginsAtTheElementsEdge_ThoughItsGlowReachesLower()
    {
        var glow = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
        var (plain, _) = Element(e => e.Aura = glow);
        var (mirrored, _) = Element(e =>
        {
            e.Aura = glow;
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // Edge at row 44, the floor there: the lime half mirrored to rows 44-64, the red half to 64-84, the glow over
        // the top edge (rows 1-3) to 84-86.
        (int, int)[] rows = [(24, 74), (24, 86)];
        var m = Render(mirrored, rows);
        var p = Render(plain, rows);

        Assert.Multiple(() =>
        {
            Assert.That(Red(m[0]), Is.GreaterThan(200), "the red half, twenty rows under the edge");
            Assert.That(Green(m[0]), Is.LessThan(100), "not pushed down by the glow below the edge");
            Assert.That(Red(m[1]), Is.GreaterThan(Red(p[1]) + 20), "the glow over the top edge, turned over");
        });
    }

    // A shadow thrown down does not push the reflection down either: the mirrored element begins at the element's edge.
    [Test]
    public void AReflection_BeginsAtTheElementsEdge_ThoughItsShadowReachesLower()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetX = 0, OffsetY = 10, BlurRadius = 6, Color = Colors.White, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // Edge at row 44, the floor there: the red half mirrored to rows 64-84.
        var px = Render(root, (24, 74));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(200), "the red half, twenty rows under the edge");
            Assert.That(Green(px[0]), Is.LessThan(100), "not the shadow, nor the lime half pushed down");
        });
    }

    // Right under the edge, beside the element, its glow runs on into the reflection's: a row below the floor no brighter
    // than the row above it, however strong the reflection.
    [Test]
    public void AReflection_MeetsTheGlowWithoutASeam()
    {
        var (root, _) = Element(e =>
        {
            e.Aura = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 0.5 };
        });

        var px = Render(root, (1, 43), (1, 44));

        Assert.That(Red(px[1]), Is.EqualTo(Red(px[0])).Within(12));
    }

    // Raised less than nothing, the floor lies inside the element: what it draws solid stays in front of it.
    [Test]
    public void ANegativeOffsetY_KeepsTheElementWhole()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, OffsetY = -8, OffsetX = 20 });

        var px = Render(root, (24, 42));

        Assert.That(Green(px[0]), Is.GreaterThan(240), "the element's own lime, two rows above its edge");
    }

    [Test]
    public void AReflectionsOffsetX_MovesItSideways()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, OffsetX = 10 });

        var px = Render(root, (50, 54), (6, 54));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.GreaterThan(150), "the lime half, moved past the element's right edge");
            Assert.That(Blue(px[1]), Is.GreaterThan(240), "and none of it where it moved away from");
        });
    }

    [Test]
    public void AReflectionsFade_DecidesHowMuchOfItMelts()
    {
        var (sharp, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 });
        var (melting, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 1 });

        // Thirty rows under the edge, three quarters of the way down the mirrored element; and past its end.
        var px = Render(sharp, (24, 74), (24, 88));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(230), "no fade: shown at full strength");
            Assert.That(Red(Render(melting, (24, 74))[0]), Is.LessThan(120), "faded all the way: mostly gone there");
            Assert.That(Red(px[1]), Is.LessThan(10), "past its end, nothing either way");
        });
    }

    [Test]
    public void AReflectionsOffsetY_LeavesAGapUnderTheEdge()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, OffsetY = 8 });

        var px = Render(root, (24, 47), (24, 54));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.GreaterThan(240), "in the gap, the background");
            Assert.That(Green(px[1]), Is.GreaterThan(150), "the reflection starts below it");
        });
    }

    [Test]
    public void AReflectionSwitchedOff_DrawsNothingUnderTheElement()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, IsEnabled = false });

        var px = Render(root, (24, 46), (24, 24));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.GreaterThan(240), "no reflection");
            Assert.That(Green(px[1]), Is.GreaterThan(240), "the element itself as it was");
        });
    }

    [Test]
    public void AReflectionChangedInPlace_ShowsOnTheNextFrame()
    {
        var reflection = new Reflection { Size = 1, Opacity = 1 };
        var (root, _) = Element(e => e.Reflection = reflection);
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        reflection.OffsetY = 20;
        Assert.That(renderer.RenderFrame(root), Is.True);
        TreeLoop.MarksOf(root).Clear();

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"soft_{Guid.NewGuid():N}.png");
        renderer.Save(path, ImageFileType.Png);
        try
        {
            var px = Image.Load(path).GetPixelBuffer(0, 0).GetPixel<uint>(24, 50);
            Assert.That(Blue(px), Is.GreaterThan(240), "the gap opened");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Test]
    public void AnElementThatClipsToItsBounds_StillShowsItsReflection()
    {
        var (root, _) = Element(e =>
        {
            e.ClipToBounds = true;
            e.Reflection = new Reflection { Size = 1, Opacity = 1 };
        });

        var px = Render(root, (24, 46));

        Assert.That(Green(px[0]), Is.GreaterThan(200), "its own clip does not cut what hangs below it");
    }

    [Test]
    public void AReflectionInsideAnotherLayer_IsNotCutAtItsEdge()
    {
        var root = new TestRoot(64, 128);
        var outer = new TestControl { IsLayer = true };
        outer.Bounds = new Rect(0, 0, 64, 50);
        outer.RenderSize = new Size<double>(64, 50);
        var element = new TestControl
        {
            Reflection = new Reflection { Size = 1, Opacity = 1 },
            RenderAction = s => s.DrawRectangle(Brushes.Lime, new Rect(0, 0, 40, 40))
        };
        element.Bounds = new Rect(4, 4, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        outer.Add(element);
        root.Add(outer);

        var px = Render(root, (24, 56));

        Assert.That(Green(px[0]), Is.GreaterThan(120), "twelve pixels down, still there");
    }

    [Test]
    public void AReflectionSwitchedOff_CostsNoLayer()
    {
        var (root, _) = Element(e => e.Reflection = new Reflection { IsEnabled = false });
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.That(renderer.Cache.LayersRedrawn + renderer.Cache.LayersReused, Is.Zero);
    }

    // Its bands are kept apart while the layer is soft-edged or reflected with a shadow - the reflection lies over it -
    // and given up when it is neither, the layer staying.
    [Test]
    public void ASoftEdgeAndAReflectionTakenAway_GiveUpTheBandsTexturesOfALayerThatStays()
    {
        var (root, element) = Element(e =>
        {
            e.Aura = new Aura { Radius = 8, Color = Colors.White, Opacity = 1 };
            e.Shadow = new Shadow { OffsetY = 6, BlurRadius = 4, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1 };
            e.SoftEdge = 6;
            e.IsLayer = true;
        });
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(renderer.Cache.LayersHoldingBands, Is.EqualTo(1));

        element.SoftEdge = 0;
        Assert.That(renderer.RenderFrame(root), Is.True);
        Assert.That(renderer.Cache.LayersHoldingBands, Is.EqualTo(1), "reflected, it keeps them apart");

        element.Reflection = null;
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.That(renderer.Cache.LayersRedrawn + renderer.Cache.LayersReused, Is.EqualTo(1), "still a layer");
        Assert.That(renderer.Cache.LayersHoldingBands, Is.Zero);
    }

    // The reflection lies on the floor over the element's shadow, adding its light: a shadow takes the light the floor
    // scatters, not what it mirrors. Beside the reflection the floor mirrors only the floor, and the shadow is as before.
    [Test]
    public void AReflection_LiesOverTheShadow()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetX = 10, OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // The floor at row 44: row 54 mirrors the lime row 34, and the shadow falls over rows 34 to 74, columns 14 to 54;
        // at row 70 past the element's columns the reflection shows nothing.
        var px = Render(root, (24, 54), (50, 70));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.GreaterThan(200), "the lime reflection, not darkened by the shadow");
            Assert.That(Blue(px[1]), Is.LessThan(40), "the shadow below the floor beside the reflection, over the blue");
        });
    }

    // A translucent reflection is a floor that half mirrors: the other half scatters, and the shadow darkens that half -
    // so it shows through the reflection, which itself stays as bright as anywhere.
    [Test]
    public void ATranslucentReflection_ShowsTheShadowThroughIt()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 0.5, Fade = 0 };
        });

        // Row 54, under the floor at 44: the lime row 34 mirrored at half over the solid shadow.
        var px = Render(root, (24, 54));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.InRange(100, 160), "half the lime reflection");
            Assert.That(Blue(px[0]), Is.LessThan(20), "the scattering half darkened by the shadow - no floor's blue");
        });
    }

    // A translucent element's reflection is as see-through as the element: the shadow shows through it as it would
    // through the element - no floor beside, no hole.
    [Test]
    public void ATranslucentElementsReflection_LetsItsShadowThroughAsTheElementWould()
    {
        var (root, _) = Element(e =>
        {
            e.RenderAction = s => s.DrawRectangle(new SolidColorBrush(new Color((byte)0, (byte)255, (byte)0, (byte)128)),
                new Rect(0, 0, 40, 40));
            e.Shadow = new Shadow { OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // Row 60, under the floor at 44: half lime mirrored over the solid shadow - no floor's blue through it.
        var px = Render(root, (24, 60));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.InRange(100, 160), "the half lime reflection");
            Assert.That(Blue(px[0]), Is.LessThan(20), "the shadow through it, no hole to the floor");
        });
    }

    // Soft-edged too, the element's reflection lies over its shadow.
    [Test]
    public void ASoftEdgedElementsReflection_LiesOverItsShadow()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
            e.SoftEdge = 2;
        });

        // Row 54 mirrors the lime row 34, deep inside the soft edge.
        var px = Render(root, (24, 54));

        Assert.That(Green(px[0]), Is.GreaterThan(200), "the lime reflection, not darkened by the shadow");
    }

    // Beside the element, its shadow goes on across the floor without a step: under the mirrored glow it shows as much
    // as through the glow above, and the floor does not show through either.
    [TestCase(0.5)]
    [TestCase(1.0)]
    public void TheShadowBesideTheElement_GoesOnAcrossTheFloorWithoutAStep(double opacity)
    {
        var (root, _) = Element(e =>
        {
            e.Aura = new Aura { Radius = 8, Color = Colors.White, Opacity = 0.8 };
            e.Shadow = new Shadow { OffsetX = 10, OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = opacity, Fade = 0 };
        });

        // Columns 46 and 48, in the glow beside the element, over the shadow: one row above the floor at 44, one below.
        var px = Render(root, (46, 43), (46, 45), (48, 43), (48, 45));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[1]), Is.EqualTo(Blue(px[0])).Within(12), "no step at the floor, column 46");
            Assert.That(Blue(px[3]), Is.EqualTo(Blue(px[2])).Within(12), "no step at the floor, column 48");
        });
    }

    // Where a short reflection ends, the shadow beside it goes on: the floor is no less glossy past it.
    [Test]
    public void TheShadowBesideAShortReflection_GoesOnPastItsEnd()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetX = 10, OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 0.3, Opacity = 1, Fade = 0 };
        });

        // The reflection rows 44 to 56; column 50 is past the element's columns, in the shadow, either side of its end.
        var px = Render(root, (50, 54), (50, 58));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.LessThan(40), "the shadow beside the reflection");
            Assert.That(Blue(px[1]), Is.EqualTo(Blue(px[0])).Within(20), "no step where it ends");
        });
    }

    // Moved sideways, the reflection leaves the element's own glow below the floor as it was: it shows nothing there to
    // take its place.
    [TestCase(0.5)]
    [TestCase(1.0)]
    public void AReflectionMovedSideways_LeavesTheGlowBelowTheFloorWhole(double opacity)
    {
        var (root, _) = Element(e =>
        {
            e.Aura = new Aura { Radius = 8, Color = Colors.White, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = opacity, Fade = 0, OffsetX = 12 };
        });
        var (bare, _) = Element(e => e.Aura = new Aura { Radius = 8, Color = Colors.White, Opacity = 1 });

        // Row 47, in the glow three rows under the floor at 44. The reflection begins at column 16 with its own glow,
        // as white, from 8: short of it there is nothing to take the glow's place, across it nothing darker than the glow.
        var at = new[] { (4, 47), (6, 47), (8, 47), (9, 47), (10, 47), (11, 47), (12, 47), (13, 47), (14, 47) };
        var px = Render(root, at);
        var alone = Render(bare, at);

        Assert.Multiple(() =>
        {
            for (var i = 0; i < at.Length; i++)
            {
                Assert.That(Red(px[i]), Is.GreaterThanOrEqualTo(Red(alone[i]) - 2), $"the glow at column {at[i].Item1}");
            }

            Assert.That(Red(px[0]), Is.EqualTo(Red(alone[0])).Within(2), "and no brighter short of the reflection");
        });
    }

    // A clip above cuts the element and its reflection alike: no hole is left in the shadow where the reflection is cut.
    [Test]
    public void AReflectionCutByAClipAbove_LeavesNoHoleInTheShadow()
    {
        var root = new TestRoot(64, 128);
        var viewport = new TestControl { ClipToBounds = true };
        viewport.Bounds = new Rect(0, 0, 64, 60);
        viewport.RenderSize = new Size<double>(64, 60);
        var element = new TestControl
        {
            Shadow = new Shadow { OffsetX = 10, OffsetY = 30, BlurRadius = 1, Color = Colors.Black, Opacity = 1 },
            Reflection = new Reflection { Size = 1, Opacity = 0.5, Fade = 0 },
            RenderAction = s => s.DrawRectangle(Brushes.Lime, new Rect(0, 0, 40, 40))
        };
        element.Bounds = new Rect(4, 4, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        viewport.Add(element);
        root.Add(viewport);

        // The shadow lies over rows 34 to 74, columns 14 to 54; the viewport ends at row 60.
        var px = Render(root, (24, 50), (50, 40), (50, 50), (24, 66), (50, 66));

        Assert.Multiple(() =>
        {
            Assert.That(Green(px[0]), Is.InRange(100, 160), "half the reflection over the shadow");
            Assert.That(Blue(px[0]), Is.LessThan(20), "and the shadow through it");
            Assert.That(Blue(px[1]), Is.EqualTo(Blue(px[2])).Within(12), "the shadow beside it, above the floor and below");
            Assert.That(Blue(px[3]), Is.GreaterThan(240), "past the viewport, nothing");
            Assert.That(Blue(px[4]), Is.GreaterThan(240), "past the viewport, nothing");
        });
    }

    // The reflection mirrors what the element draws, not the shadow it casts: a shadow lies on the floor.
    [Test]
    public void AReflection_DoesNotMirrorTheShadow()
    {
        var (root, _) = Element(e =>
        {
            e.Shadow = new Shadow { OffsetX = 20, OffsetY = -10, BlurRadius = 1, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // The shadow lies over rows -6 to 34, columns 24 to 64, and shows right of the element; all of it above the
        // floor at 44. Mirrored, its row 28 would lie at row 60: there is only the floor's blue.
        var px = Render(root, (54, 28), (54, 60));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.LessThan(40), "the shadow beside the element");
            Assert.That(Blue(px[1]), Is.GreaterThan(200), "no mirrored shadow below the floor");
        });
    }

    // A mask fades the element as one; its shadow, behind it, does not show through where the mask is partial.
    [Test]
    public void AMaskedReflectedElement_DoesNotShowItsShadowThroughItself()
    {
        var (root, _) = Element(e =>
        {
            e.RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 40));
            e.OpacityMask = new LinearGradientBrush([
                new GradientStop(new Color((byte)0, (byte)0, (byte)0, (byte)128), 0),
                new GradientStop(new Color((byte)0, (byte)0, (byte)0, (byte)128), 1)
            ]);
            e.Shadow = new Shadow { BlurRadius = 1, Spread = 4, Color = Colors.Black, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // Inside the element: half its red over the blue, no shadow under it.
        var px = Render(root, (24, 24));

        Assert.That(Blue(px[0]), Is.GreaterThan(115), "half the blue still shows - no shadow darkening it");
    }

    // A whole reflection is all the element draws: the glow above its top edge too, not cut where the element ends.
    [Test]
    public void AWholeReflection_KeepsTheGlowAboveTheElement()
    {
        var (root, _) = Element(e =>
        {
            e.Aura = new Aura { Radius = 10, Color = Colors.White, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // The floor at the element's edge, row 44: row 1, over the top edge, mirrored at row 86.
        var px = Render(root, (24, 1), (24, 86));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(40), "the glow over the element's top edge");
            Assert.That(Red(px[1]), Is.EqualTo(Red(px[0])).Within(12), "and its mirror image, whole");
        });
    }

    // Scrolled half out of a clipping viewport, the element is cut where the viewport ends, its reflection is not: what
    // the viewport hides of the element is mirrored where it can be seen.
    [Test]
    public void AReflection_IsWholeWhenAClipAboveCutsTheElement()
    {
        var root = new TestRoot(64, 128);
        var viewport = new TestControl { ClipToBounds = true };
        viewport.Bounds = new Rect(0, 20, 64, 108);
        viewport.RenderSize = new Size<double>(64, 108);
        var element = new TestControl
        {
            Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 },
            RenderAction = s => s
                .DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 20))
                .DrawRectangle(Brushes.Lime, new Rect(0, 20, 40, 20))
        };
        element.Bounds = new Rect(4, -10, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        viewport.Add(element);
        root.Add(viewport);

        // The element spans rows 10 to 50, the viewport hides it above row 20; the floor at 50 mirrors rows 10 to 20
        // at 80 to 90.
        var px = Render(root, (24, 15), (24, 25), (24, 85));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.GreaterThan(240), "above the viewport, the element is cut");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "inside it, its red top");
            Assert.That(Red(px[2]), Is.GreaterThan(240), "and the hidden part of that red, mirrored");
        });
    }

    // Past the window's top edge too: what lies above the window is drawn into the layer and mirrored into view.
    [Test]
    public void AReflection_IsWholeWhenTheElementGoesPastTheWindow()
    {
        var (root, element) = Element(e => e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 });
        element.Bounds = new Rect(4, -10, 40, 40);

        // The element spans rows -10 to 30; the floor at 30 mirrors rows -10 to 0 at 60 to 70.
        var px = Render(root, (24, 5), (24, 65));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(240), "its red top, in view");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "and the red above the window, mirrored");
        });
    }

    // Drawn whole, the element is still laid down under the rounded clip above it.
    [Test]
    public void AReflectedElement_IsStillCutByARoundedClipAbove()
    {
        var root = new TestRoot(64, 128);
        var rounded = new TestControl { ClipToBounds = true, ClipCornerRadius = new ProceduralGeometry.CornerRadius(16) };
        rounded.Bounds = new Rect(0, 0, 64, 128);
        rounded.RenderSize = new Size<double>(64, 128);
        var element = new TestControl
        {
            Reflection = new Reflection { Size = 1, Opacity = 1 },
            RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 40))
        };
        element.Bounds = new Rect(0, 0, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        rounded.Add(element);
        root.Add(rounded);

        var px = Render(root, (1, 1), (20, 20));

        Assert.Multiple(() =>
        {
            Assert.That(Blue(px[0]), Is.GreaterThan(240), "the rounded corner cuts it");
            Assert.That(Red(px[1]), Is.GreaterThan(240), "inside, the element");
        });
    }

    // What the element's own clip cuts away is not drawn, so the floor is not under it.
    [Test]
    public void AReflection_StandsUnderWhatTheClipLeaves()
    {
        var root = new TestRoot(64, 128);
        var element = new TestControl { ClipToBounds = true, Reflection = new Reflection { Size = 1, Opacity = 1 } };
        element.Bounds = new Rect(4, 4, 40, 40);
        element.RenderSize = new Size<double>(40, 40);
        var tall = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Lime, new Rect(0, 0, 40, 400)) };
        tall.Bounds = new Rect(0, 0, 40, 400);
        tall.RenderSize = new Size<double>(40, 400);
        element.Add(tall);
        root.Add(element);

        var px = Render(root, (24, 50));

        Assert.That(Green(px[0]), Is.GreaterThan(200), "the reflection right under the element's edge");
    }

    // Squeezed across, with a shadow under it, the element is still mirrored about its own edge.
    [Test]
    public void AReflection_UnderASqueezedElement_BeginsAtItsEdge()
    {
        var (root, _) = Element(e =>
        {
            e.RenderTransform = new Transform { ScaleX = 0.5, ScaleY = 1 };
            e.Shadow = new Shadow { OffsetY = 10, BlurRadius = 2, Color = Colors.White, Opacity = 1 };
            e.Reflection = new Reflection { Size = 1, Opacity = 1, Fade = 0 };
        });

        // Edge at row 44, the floor there: the red half mirrored to rows 64-84.
        var px = Render(root, (10, 74));

        Assert.Multiple(() =>
        {
            Assert.That(Red(px[0]), Is.GreaterThan(200), "the red half, twenty rows under the edge");
            Assert.That(Green(px[0]), Is.LessThan(100), "not pushed down by the shadow");
        });
    }

    // A full walk re-records only what changed: a layer that did not change keeps what it draws. It used to lose it, and
    // with nothing else changing no frame came to bring it back - the element was simply gone.
    [TestCase("reflection")]
    [TestCase("soft edge")]
    [TestCase("layer")]
    public void AFullWalk_LeavesAnUnchangedLayerDrawn(string kind)
    {
        var (root, _) = Element(e =>
        {
            e.Reflection = kind == "reflection" ? new Reflection { Size = 1, Opacity = 1 } : null;
            e.SoftEdge = kind == "soft edge" ? 4 : 0;
            e.IsLayer = kind == "layer";
        });

        var px = RenderChanged(root, () => TreeLoop.MarksOf(root).MarkStructural(), (24, 30));

        Assert.That(Green(px[0]), Is.GreaterThan(240), "the lime half, still there");
    }

    [Test]
    public void ASoftEdgeOnAnElementOfNoSize_LeavesWhatItsChildrenDraw()
    {
        var root = new TestRoot(64, 128);
        var holder = new TestControl { SoftEdge = 6 };
        holder.Bounds = new Rect(4, 4, 0, 0);
        holder.RenderSize = new Size<double>(0, 0);
        var bar = new TestControl { RenderAction = s => s.DrawRectangle(Brushes.Red, new Rect(0, 0, 40, 20)) };
        bar.Bounds = new Rect(0, 0, 40, 20);
        bar.RenderSize = new Size<double>(40, 20);
        holder.Add(bar);
        root.Add(holder);

        var px = Render(root, (24, 14));

        Assert.That(Red(px[0]), Is.GreaterThan(240));
    }

    [Test]
    public void WithNeither_TheElementIsNoLayer()
    {
        var (root, _) = Element(e => { });
        var factory = new RenderUnitFactory(_device, new StubResourceFactory());
        using var renderer = new OffscreenTestRenderer(_device, factory, 64, 128) { ClearColor = Colors.Blue };
        Assert.That(renderer.RenderFrame(root), Is.True);

        Assert.That(renderer.Cache.LayersRedrawn + renderer.Cache.LayersReused, Is.Zero);
    }

    private sealed class StubResourceFactory : IResourceFactory
    {
        public uint MaxTextureDimension => uint.MaxValue;
        public uint MaxTextureArrayLayers => uint.MaxValue;

        private FontRenderer _fontRenderer;

        public ITexture CreateTexture(TextureDescription description, byte[] pixelData) => throw new NotSupportedException();
        public ITexture CreateTextureArray(TextureDescription description, System.Collections.Generic.IReadOnlyList<byte[]> layers) => throw new NotSupportedException();
        public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => throw new NotSupportedException();
        public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format, TextureLayout desiredLayout) => throw new NotSupportedException();
        public FontRenderer GetFontRenderer(IGraphicsDevice graphicsDevice) => _fontRenderer ??= new FontRenderer(graphicsDevice);
    }
}
