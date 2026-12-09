using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Templates;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;
using NUnit.Framework;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.UI.GraphicsTests;

/// <summary>Ordinary 2D controls under a <see cref="UIRoot3D"/>, drawn by the 2D renderer into an output of a universe
/// after its scene: over their entity's point, hidden by a cube in front of them unless seen through walls, the nearer
/// root over the farther.</summary>
[TestFixture]
public class UIRoot3DSceneTests
{
    private const uint Size = 256;
    private const float PlateWidth = 112;
    private const float PlateHeight = 8;
    private const int Frames = 4;

    private static readonly Color Red = Color.FromRgba(220, 40, 40);
    private static readonly Color Green = Color.FromRgba(40, 200, 60);

    private Universe _universe;
    private OffscreenOutput _output;
    private RenderingService _rendering;
    private ControlProcessor _controls;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        _rendering = _universe.CreateRenderService<RenderingService>(_output);
        _rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        _controls = new ControlProcessor();
        _rendering.AttachProcessor(_controls);
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    [TearDown]
    public void ShutDown()
    {
        FontAtlasStore.SynchronousFill = false;
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void APlate_IsDrawnOverItsEntitysPoint()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);

        var pixels = Draw("root3d-plate.png");

        Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.True, Describe(pixels, PlatePixel(plate)));
    }

    [Test]
    public void APlate_BehindACube_IsHidden()
    {
        var plate = AddPlate(new WorldPosition(0, 0, 4), Red);
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("root3d-behind.png");

        Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.False, Describe(pixels, PlatePixel(plate)));
    }

    [Test]
    public void APlate_SeenThroughWalls_IsDrawnOverTheCubeInFrontOfIt()
    {
        var plate = AddPlate(new WorldPosition(0, 0, 4), Red);
        plate.ShowsThroughWalls = true;
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("root3d-through.png");

        Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.True, Describe(pixels, PlatePixel(plate)));
    }

    // Taken off the rendering and put back, the processor shows the roots again.
    [Test]
    public void APlate_IsDrawnAgain_WhenItsProcessorIsAttachedAgain()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        Draw("root3d-before-detach.png");

        _rendering.DetachProcessor(_controls);
        RunFrame();
        _rendering.AttachProcessor(_controls);

        var pixels = Draw("root3d-attached-again.png");

        Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.True, Describe(pixels, PlatePixel(plate)));
    }

    // Each root stands at a depth of its own: the nearer covers the farther where both are, whichever was added first.
    [Test]
    public void TheNearerPlate_CoversTheFarther()
    {
        var near = AddPlate(WorldPosition.Zero, Red);
        AddPlate(new WorldPosition(0.3, 0, 6), Green);

        var pixels = Draw("root3d-nearer.png");

        Assert.That(Shows(pixels, PlatePixel(near), Red), Is.True, Describe(pixels, PlatePixel(near)));
    }

    [Test]
    public void ARoot_IsAsBigOnTheScreen_NearAndFar()
    {
        var near = AddPlate(new WorldPosition(-1, -2, 0), Red);
        var far = AddPlate(new WorldPosition(2, 4, 30), Red);

        var pixels = Draw("root3d-near-far.png");

        Assert.Multiple(() =>
        {
            Assert.That(RedWidth(pixels, PlatePixel(near)), Is.EqualTo(PlateWidth).Within(1), "near");
            Assert.That(RedWidth(pixels, PlatePixel(far)), Is.EqualTo(PlateWidth).Within(1), "far");
        });
    }

    // A name, drawn by the 2D renderer's text, in the color set on it.
    [Test]
    public void AName_IsDrawnOverItsEntity()
    {
        FontAtlasStore.SynchronousFill = true;
        var entity = new Entity(null, "Named");
        entity.Transform.Position = WorldPosition.Zero;
        var root = new UIRoot3D
        {
            Child = new TextBlock { Text = "Guard", FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) }
        };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("root3d-name.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        var bright = 0;
        for (var y = (int)anchor.Y - 30; y < (int)anchor.Y; y++)
        {
            for (var x = (int)anchor.X - 40; x < (int)anchor.X + 40; x++)
            {
                var at = Start(new Vector2F(x, y));
                if (pixels[at] > 200 && pixels[at + 1] > 200 && pixels[at + 2] > 200)
                {
                    bright++;
                }
            }
        }

        Assert.That(bright, Is.GreaterThan(20), "white glyph pixels above the entity's point");
    }

    // A name whose letters are made on workers appears by itself as the universe draws its frames - nothing marked,
    // nothing nudged.
    [Test]
    public void AName_WhoseLettersArriveLater_AppearsWithoutANudge()
    {
        FontAtlasStore.SynchronousFill = false;
        var entity = new Entity(null, "Named");
        entity.Transform.Position = WorldPosition.Zero;
        // Letters and a size no other test here asks for: the atlas is shared, and ones it holds land at once.
        var root = new UIRoot3D
        {
            Child = new TextBlock { Text = "Hyx", FontSize = 23, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) }
        };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        // The plate asks for its letters once it is first drawn, a frame or two in; then they are made while frames go on.
        var wereMade = false;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; watch.Elapsed.TotalSeconds < 5 && (frame < Frames || FontAtlasStore.HasPendingGlyphs); frame++)
        {
            RunFrame();
            wereMade |= FontAtlasStore.HasPendingGlyphs;
        }

        var pixels = Draw("root3d-name-later.png");
        var anchor = AnchorPixel(WorldPosition.Zero);
        var bright = 0;
        for (var y = (int)anchor.Y - 30; y < (int)anchor.Y; y++)
        {
            for (var x = (int)anchor.X - 40; x < (int)anchor.X + 40; x++)
            {
                var at = Start(new Vector2F(x, y));
                if (pixels[at] > 200 && pixels[at + 1] > 200 && pixels[at + 2] > 200)
                {
                    bright++;
                }
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(wereMade, Is.True, "precondition: the letters were made on workers, after a frame had drawn");
            Assert.That(FontAtlasStore.HasPendingGlyphs, Is.False, "the letters landed");
            Assert.That(bright, Is.GreaterThan(20), "and, once made, are drawn over the entity");
        });
    }

    // A measure, not a check: frame time and bytes allocated a frame with many named, barred entities - the same scene
    // as SceneControlsTests.Measure_FramesWithManyControls, on ordinary 2D controls - with the camera still, and moving,
    // which moves every root on the screen each frame.
    [Explicit, TestCase(0, false), TestCase(100, false), TestCase(1000, false), TestCase(1000, true)]
    public void Measure_FramesWithManyRoots(int count, bool cameraMoves)
    {
        var random = new Random(1);
        for (var index = 0; index < count; index++)
        {
            var entity = new Entity(null, "Many");
            entity.Transform.Position = new WorldPosition(random.NextDouble() * 16 - 8, random.NextDouble() * 16 - 8,
                random.NextDouble() * 30);
            var plate = new Controls.Panels.StackPanel();
            plate.Children.Add(new TextBlock { Text = "Guard " + index });
            plate.Children.Add(new Controls.ProgressBar { Width = 100, Maximum = 1, Value = random.NextDouble() });
            entity.AddComponent(new UIRoot3D { Child = plate });
            _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        }

        // The first frame lays out and records them all; the atlas draws the glyphs on a worker, and the frames after
        // they land are measured.
        var first = System.Diagnostics.Stopwatch.StartNew();
        RunFrame();
        first.Stop();
        for (var frame = 0; frame < 60; frame++)
        {
            RunFrame();
            System.Threading.Thread.Sleep(10);
        }

        const int Measured = 200;
        var eye = _output.Camera.Owner.Transform;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < Measured; frame++)
        {
            if (cameraMoves)
            {
                eye.Position = new WorldPosition(Math.Sin(frame * 0.05), 0, -10);
            }

            RunFrame();
        }

        clock.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.Progress.WriteLine(
            $"MEASURE {count}{(cameraMoves ? " moving" : "")}: first frame {first.Elapsed.TotalMilliseconds:0.0} ms, {clock.Elapsed.TotalMilliseconds / Measured:0.000} ms a frame, {allocated / Measured} bytes a frame");
    }

    // The name is hidden by a cube in front of it as the plate is - and seen through it when the root says so.
    [TestCase(false, ExpectedResult = false)]
    [TestCase(true, ExpectedResult = true)]
    public bool AName_BehindACube_ShowsOnlyThroughWalls(bool throughWalls)
    {
        FontAtlasStore.SynchronousFill = true;
        var name = AddName(new WorldPosition(0, 0, 4));
        name.ShowsThroughWalls = throughWalls;
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw(throughWalls ? "root3d-name-through.png" : "root3d-name-behind.png");

        return BrightAbove(pixels, new WorldPosition(0, 0, 4)) > 20;
    }

    private UIRoot3D AddName(WorldPosition position)
    {
        var entity = new Entity(null, "Named");
        entity.Transform.Position = position;
        var root = new UIRoot3D
        {
            Child = new TextBlock { Text = "Guard", FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) }
        };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return root;
    }

    // White glyph pixels in a box over the point.
    private int BrightAbove(byte[] pixels, WorldPosition point)
    {
        var anchor = AnchorPixel(point);
        var bright = 0;
        for (var y = (int)anchor.Y - 30; y < (int)anchor.Y; y++)
        {
            for (var x = (int)anchor.X - 40; x < (int)anchor.X + 40; x++)
            {
                var at = Start(new Vector2F(x, y));
                if (pixels[at] > 200 && pixels[at + 1] > 200 && pixels[at + 2] > 200)
                {
                    bright++;
                }
            }
        }

        return bright;
    }

    private UIRoot3D AddPlate(WorldPosition position, Color color)
    {
        var entity = new Entity(null, "Plated");
        entity.Transform.Position = position;
        var root = new UIRoot3D
        {
            Child = new Border { Width = PlateWidth, Height = PlateHeight, Background = new SolidColorBrush(color) }
        };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return root;
    }

    private void AddCube(WorldPosition position, float size)
    {
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
        cube.Transform.Position = position;
        cube.Transform.ScaleFactor = new Vector3F(size, size, size);
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
    }

    // A pixel in the middle of a plate's left half: it stands centered over its entity's point, its bottom on it.
    private Vector2F PlatePixel(UIRoot3D plate)
    {
        var anchor = AnchorPixel(plate.Owner.Transform.Position);
        return new Vector2F(MathF.Round(anchor.X) - PlateWidth / 4, MathF.Round(anchor.Y) - PlateHeight / 2);
    }

    private Vector2F AnchorPixel(WorldPosition point)
    {
        var camera = _output.Camera;
        var inRender = point.OffsetFrom(camera.WorldPosition);
        var pixel = Vector3F.Project(inRender, 0, 0, Size, Size, 0, 1, camera.ViewProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }

    private static bool Shows(byte[] pixels, Vector2F pixel, Color color)
    {
        var at = Start(pixel);
        return Math.Abs(pixels[at] - color.R) < 30 && Math.Abs(pixels[at + 1] - color.G) < 30 &&
               Math.Abs(pixels[at + 2] - color.B) < 30;
    }

    // How many red pixels the row has around the one given.
    private static int RedWidth(byte[] pixels, Vector2F pixel)
    {
        var y = (int)pixel.Y;
        var width = 0;
        for (var x = 0; x < (int)Size; x++)
        {
            if (Math.Abs(x - pixel.X) < PlateWidth && Shows(pixels, new Vector2F(x, y), Red))
            {
                width++;
            }
        }

        return width;
    }

    private static string Describe(byte[] pixels, Vector2F pixel)
    {
        var at = Start(pixel);
        return $"pixel {pixel.X},{pixel.Y}: {pixels[at]} {pixels[at + 1]} {pixels[at + 2]}";
    }

    private static int Start(Vector2F pixel) =>
        (Math.Clamp((int)pixel.Y, 0, (int)Size - 1) * (int)Size + Math.Clamp((int)pixel.X, 0, (int)Size - 1)) * 4;

    private byte[] Draw(string savedAs)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var picture = _output.ReadFrame();
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
