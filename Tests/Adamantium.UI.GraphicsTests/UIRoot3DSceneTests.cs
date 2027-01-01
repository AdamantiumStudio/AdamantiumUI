using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Scenes;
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
using Adamantium.UI.Themes.FluentTheme;
using Adamantium.UI.Themes.GraphiteTheme;
using Adamantium.UI3D;
using NUnit.Framework;
using ColorWriteMask = Adamantium.Graphics.Core.ColorWriteMask;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using RectangleF = Adamantium.Mathematics.Rectangle<float>;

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
    private SharedDeviceService _devices;
    private OffscreenOutput _output;
    private RenderingService _rendering;
    private ControlProcessor _controls;
    private GamesUniverseUI _given;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        // Given its instance of the UI as it is made, as a game makes its universe: one extending the default.
        _given = new GamesUniverseUI();
        _devices = new SharedDeviceService();
        _universe = new Universe(UniverseMode.Slave, false, container, _devices).WithUI(_given);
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
    public void APlate_IsStillDrawn_AfterTheDevicesAreMadeAgain()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        var before = Draw("root3d-device-before.png");

        _devices.RemakeDevices();
        var after = Draw("root3d-device-after.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(before, PlatePixel(plate), Red), Is.True, Describe(before, PlatePixel(plate)));
            Assert.That(Shows(after, PlatePixel(plate), Red), Is.True, Describe(after, PlatePixel(plate)));
        });
    }

    [Test]
    public void APlateOfAKindSwitchedOff_IsNotDrawn_AndIsShownAgainSwitchedOn()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        plate.Kind = "Beacons";
        var kinds = _universe.Satellites.Get<UIRoot3DKinds>();

        kinds.Show("Beacons", false);
        var off = Draw("root3d-kind-off.png");
        var outputWhileOff = plate.Output;
        kinds.Show("Beacons", true);
        var on = Draw("root3d-kind-on.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(off, PlatePixel(plate), Red), Is.False, Describe(off, PlatePixel(plate)));
            Assert.That(outputWhileOff, Is.Null, "no view shows it");
            Assert.That(Shows(on, PlatePixel(plate), Red), Is.True, Describe(on, PlatePixel(plate)));
            Assert.That(plate.Output, Is.SameAs(_output), "the view showing it again");
        });
    }

    [Test]
    public void AShownPlate_KnowsHowFarItsPointIsFromTheViewsCamera()
    {
        var plate = AddPlate(new WorldPosition(3, 0, 0), Red);

        Draw("root3d-distance.png");

        Assert.That(plate.CameraDistance, Is.EqualTo(Math.Sqrt(3 * 3 + 10 * 10)).Within(1e-9));
    }

    // Twice as far, a meter is half as long on the screen; the output's pixels are its points.
    [Test]
    public void AShownPlate_KnowsHowLongAMeterIsOnTheScreenAtItsPoint()
    {
        var near = AddPlate(WorldPosition.Zero, Red);
        var far = AddPlate(new WorldPosition(0, 0, 10), Red);

        Draw("root3d-points-per-meter.png");

        Assert.Multiple(() =>
        {
            Assert.That(near.PointsPerMeter, Is.EqualTo(PixelsPerMeter(WorldPosition.Zero)).Within(1), "near");
            Assert.That(far.PointsPerMeter, Is.EqualTo(near.PointsPerMeter / 2).Within(0.5).Percent, "far");
        });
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

    // A stage after the controls - the tools drawn on top - finds the device as it would with no root at all: a root of
    // rounded borders and text drawn faded through walls leaves no state of its own, its primitives' topology included.
    [TestCase(1.0)]
    [TestCase(0.5)]
    [TestCase(0.0)]
    public void ARoot_LeavesTheDeviceAsItFoundIt(double opacity)
    {
        var probe = new DeviceStateProbe();
        _rendering.AttachProcessor(probe);
        Draw("root3d-state-none.png");
        var before = probe.State;

        var entity = new Entity(null, "Labeled");
        var ring = new Border
        {
            Width = 16, Height = 16, CornerRadius = new Adamantium.ProceduralGeometry.CornerRadius(8), BorderThickness = new Thickness(1.5, 1.5),
            BorderBrush = new SolidColorBrush(Color.FromRgba(255, 255, 255))
        };
        var text = new TextBlock { Text = "Planet", FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) };
        var plate = new Border
        {
            CornerRadius = new Adamantium.ProceduralGeometry.CornerRadius(4), BorderThickness = new Thickness(1, 1),
            BorderBrush = new SolidColorBrush(Color.FromRgba(255, 255, 255)),
            Background = new SolidColorBrush(Color.FromRgba(20, 20, 20, 200)), Child = text
        };
        var panel = new Adamantium.UI.Controls.Panels.StackPanel { Orientation = Adamantium.UI.Core.Controls.Orientation.Horizontal };
        panel.Children.Add(ring);
        panel.Children.Add(plate);
        entity.AddComponent(new UIRoot3D { Content = panel, FacesCamera = true, ShowsThroughWalls = true, Opacity = opacity });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        Draw("root3d-state-label.png");

        Assert.That(probe.State.Split('\n').Except(before.Split('\n')), Is.Empty);
    }

    // The plates draw writing alpha; a stage after them gets the frame's mask back, which leaves alpha alone.
    [Test]
    public void APlate_GivesTheFramesColorMaskBack()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        var probe = new DeviceStateProbe();
        _rendering.AttachProcessor(probe);

        var pixels = Draw("root3d-mask.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.True, "the plate was drawn");
            Assert.That(probe.ColorWrite,
                Is.EqualTo(ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue));
        });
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

    // Those seen through walls are drawn first: a farther one of them does not cover a nearer plate.
    [Test]
    public void AFartherPlateSeenThroughWalls_DoesNotCoverTheNearer()
    {
        var near = AddPlate(WorldPosition.Zero, Red);
        var far = AddPlate(new WorldPosition(0.3, 0, 6), Green);
        far.ShowsThroughWalls = true;

        var pixels = Draw("root3d-nearer-through.png");

        Assert.That(Shows(pixels, PlatePixel(near), Red), Is.True, Describe(pixels, PlatePixel(near)));
    }

    // All of them at one depth: the distance alone tells which covers, whichever was added first.
    [Test]
    public void OfPlatesSeenThroughWalls_TheNearerCoversTheFarther()
    {
        var near = AddPlate(WorldPosition.Zero, Red);
        var far = AddPlate(new WorldPosition(0.3, 0, 6), Green);
        near.ShowsThroughWalls = true;
        far.ShowsThroughWalls = true;

        var pixels = Draw("root3d-both-through.png");

        Assert.That(Shows(pixels, PlatePixel(near), Red), Is.True, Describe(pixels, PlatePixel(near)));
    }

    // One stands for both: the other is not drawn, and is again once the stacks are switched off.
    [Test]
    public void PlatesThatStack_ShowOne_WhereTheyOverlap()
    {
        var near = AddPlate(WorldPosition.Zero, Red);
        var far = AddPlate(new WorldPosition(0.3, 0, 6), Green);
        near.CanStack = true;
        far.CanStack = true;

        Draw("root3d-stacked.png");
        var stacked = far.Visibility;
        var under = near.StackedRoots;
        _universe.Satellites.Get<UIRoot3DOptions>().Stacks = false;
        Draw("root3d-unstacked.png");

        Assert.Multiple(() =>
        {
            Assert.That(stacked, Is.EqualTo(Visibility.Hidden));
            Assert.That(under, Is.EqualTo(new[] { far }));
            Assert.That(far.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(near.StackedRoots, Is.Empty);
        });
    }

    // The count makes the plate touch a third of a higher rank: gathered under it, it would lose the count and part again.
    [Test]
    public void AStack_StaysAsItIs_WhenItsCountReachesAnotherPlate()
    {
        var probe = AddPlate(WorldPosition.Zero, Red);
        Draw("root3d-count-probe.png");
        var meter = probe.PointsPerMeter;
        probe.CanStack = false;
        var low = AddCounted(-20 / meter, 0);
        var middle = AddCounted(0, 1);
        var high = AddCounted(50 / meter, 2);
        Draw("root3d-count.png");
        var counts = new List<(int Middle, int High)>();

        for (var frame = 0; frame < 6; frame++)
        {
            RunFrame();
            counts.Add((middle.StackedRoots.Count, high.StackedRoots.Count));
        }

        Assert.Multiple(() =>
        {
            Assert.That(middle.StackedRoots, Is.EqualTo(new[] { low }));
            Assert.That(counts.Distinct().ToArray(), Is.EqualTo(new[] { (1, 0) }), "the same every frame");
        });
    }

    [Test]
    public void APlateOfWhatIsCovered_Hides_UnlessToldNotTo()
    {
        var plate = AddCounted(0, 0);
        plate.Cover();
        Draw("root3d-covered.png");
        var hidden = plate.Visibility;
        _universe.Satellites.Get<UIRoot3DOptions>().HidesCovered = false;
        Draw("root3d-covered-shown.png");

        Assert.Multiple(() =>
        {
            Assert.That(hidden, Is.EqualTo(Visibility.Hidden));
            Assert.That(plate.Visibility, Is.EqualTo(Visibility.Visible));
        });
    }

    [Test]
    public void APlateOfAHiddenEntity_IsNotDrawn()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        plate.Owner.Visible = false;

        var pixels = Draw("root3d-hidden.png");

        Assert.That(Shows(pixels, PlatePixel(plate), Red), Is.False, Describe(pixels, PlatePixel(plate)));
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

    // Not facing the camera, a plate stands turned as its rotation says: a quarter turn around the view's axis stands it
    // on end.
    [Test]
    public void APlateTurnedAroundTheAxisTheCameraLooksAlong_StandsOnEnd()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        plate.FacesCamera = false;
        plate.Rotation = new Vector3F(0, 0, 90);

        var pixels = Draw("root3d-turned-on-end.png");
        var box = RedBox(pixels);

        Assert.Multiple(() =>
        {
            Assert.That(box.Width, Is.EqualTo(PlateHeight).Within(2), "across");
            Assert.That(box.Height, Is.EqualTo(PlateWidth).Within(2), "up");
        });
    }

    // Turned away around up, it is seen narrower, as wide as its turn lets the camera see it; as tall.
    [Test]
    public void APlateTurnedAwayAroundUp_IsSeenNarrower()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        plate.FacesCamera = false;
        plate.Rotation = new Vector3F(0, 60, 0);

        var pixels = Draw("root3d-turned-away.png");
        var box = RedBox(pixels);

        Assert.Multiple(() =>
        {
            Assert.That(box.Width, Is.EqualTo(PlateWidth / 2).Within(2), "across: cos 60");
            Assert.That(box.Height, Is.EqualTo(PlateHeight).Within(1), "up");
        });
    }

    // Turned through a wall's face, the part in front of the face shows and the part behind it is hidden - parted where
    // the plate, as big in the world as it is on the screen there, passes through the face.
    [Test]
    public void APlateTurnedThroughAWall_ShowsInFrontOfItsFace_AndNotBehind()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        plate.FacesCamera = false;
        plate.Rotation = new Vector3F(0, 60, 0);
        // The face at z = 0.5, across the whole plate on the screen.
        AddCube(new WorldPosition(0, 0, 2), 3);

        var pixels = Draw("root3d-turned-through-wall.png");

        // The plate's own X axis in the world, and how long a point of it is there.
        var along = Vector3F.Transform(Vector3F.UnitX,
            Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(60), 0, 0));
        var metersPerPixel = 1 / PixelsPerMeter(WorldPosition.Zero);
        var away = along.Z > 0 ? 1f : -1f;
        var crossing = 0.5f / MathF.Abs(along.Z);
        var inFront = PlateMiddle(along * away * (crossing - 0.3f));
        var behind = PlateMiddle(along * away * (crossing + 0.3f));
        Assert.That(crossing + 0.3f, Is.LessThan(PlateWidth / 2 * metersPerPixel), "both stay on the plate");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, inFront, Red), Is.True, "in front: " + Describe(pixels, inFront));
            Assert.That(Shows(pixels, behind, Red), Is.False, "behind: " + Describe(pixels, behind));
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
            Content = new TextBlock { Text = "Guard", FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) }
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
        // Text drawn before makes the pipelines: in a frame that makes them the letters have time to land.
        var before = new Entity(null, "Before");
        before.AddComponent(new UIRoot3D { Content = new TextBlock { Text = "a", FontSize = 23 } });
        _universe.EntityWorld.EntityManager.AddEntity(before, _universe.EntityWorld.MainScene);
        Draw("root3d-name-before.png");
        _universe.EntityWorld.EntityManager.RemoveEntity(before);

        FontAtlasStore.SynchronousFill = false;
        var entity = new Entity(null, "Named");
        entity.Transform.Position = WorldPosition.Zero;
        // Letters and a size no other test here asks for: the atlas is shared, and ones it holds land at once. Many of
        // them, or they are all made within the frame that asks.
        var root = new UIRoot3D
        {
            Content = new TextBlock
            {
                Text = "ABCDEFGIJKLMNOPQRSTUVWXYZHyxbcdefghijklmnopqrstuvwz0123456789@#%&", FontSize = 23,
                Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255))
            }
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

    // Drawn where a debugger holds the game, a root stands as the game's last frame left it - recorded red, laid out at
    // its width - though it was changed since: nothing of its tree is laid out or recorded from the drawing thread. The
    // game's next frame shows the change.
    [Test]
    public void AtABreakpoint_ARootStandsAsTheLastFrameLeftIt()
    {
        var plate = AddPlate(WorldPosition.Zero, Red);
        Draw("root3d-before-breakpoint.png");
        var border = (Border)plate.Content;
        var width = border.ActualWidth;
        border.Background = new SolidColorBrush(Green);
        border.Width = PlateWidth * 2;

        Assert.That(_universe.DrawAtBreakpoint(false), Is.True, "drawn at the breakpoint");
        var atBreakpoint = Pixels(_output.ReadFrame(), "root3d-at-breakpoint.png");
        var widthAtBreakpoint = border.ActualWidth;
        var after = Draw("root3d-after-breakpoint.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(atBreakpoint, PlatePixel(plate), Red), Is.True, Describe(atBreakpoint, PlatePixel(plate)));
            Assert.That(widthAtBreakpoint, Is.EqualTo(width), "not laid out at the breakpoint");
            Assert.That(Shows(after, PlatePixel(plate), Green), Is.True, Describe(after, PlatePixel(plate)));
        });
    }

    // A universe's instance starts on the theme the application wears, as a theme of its own, and the application's theme
    // changing leaves it as it is - the scene is the game's.
    [Test]
    public void AUniversesInstance_StartsOnTheApplicationsTheme_AsItsOwn()
    {
        var before = UIAppContext.Current;
        var platform = UIAppContext.PlatformService;
        var application = HeadlessApplication.Start<Graphite>();
        try
        {
            var ui = new UniverseUI();
            ui.BeginFrame();
            ui.EndFrame();
            var started = ui.ThemeManager.CurrentTheme;

            application.UseTheme(new Fluent());

            Assert.Multiple(() =>
            {
                Assert.That(ui.ThemeManager, Is.Not.SameAs(application.ThemeManager), "not the application's themes");
                Assert.That(started.Name, Is.EqualTo("Graphite"), "started on the application's");
                Assert.That(ui.ThemeManager.CurrentTheme, Is.SameAs(started), "and still there when the application's changed");
            });
        }
        finally
        {
            UIAppContext.Replace(before, platform);
        }
    }

    // A theme told before it starts wins over the application's: the editor's debugged game starts on the theme the
    // editor's scene wears.
    [Test]
    public void AUniversesInstance_ToldATheme_StartsOnIt_NotOnTheApplications()
    {
        var before = UIAppContext.Current;
        var platform = UIAppContext.PlatformService;
        HeadlessApplication.Start<Graphite>();
        try
        {
            var ui = new UniverseUI { StartupThemeName = "Fluent" };
            ui.BeginFrame();
            ui.EndFrame();

            Assert.That(ui.ThemeManager.CurrentTheme, Is.InstanceOf<Fluent>());
        }
        finally
        {
            UIAppContext.Replace(before, platform);
        }
    }

    // The scene's theme changes by its own command, as the game says: the plates take it once the swap - which waits a
    // frame for its busy look - is done in the universe's frames.
    [Test]
    public void TheScenesTheme_ChangesByItsOwnCommand_InTheUniversesFrames()
    {
        var root = AddPlate(WorldPosition.Zero, Red);
        Draw("root3d-theme-before.png");
        var themes = _given.ThemeManager;
        var other = themes.Themes.First(theme => !ReferenceEquals(theme, themes.CurrentTheme));

        themes.SetTheme(other);
        for (var frame = 0; frame < 10 && themes.IsThemeChanging; frame++)
        {
            RunFrame();
        }

        Assert.Multiple(() =>
        {
            Assert.That(themes.IsThemeChanging, Is.False, "the swap was done in the universe's frames");
            Assert.That(root.ThemeManager.CurrentTheme, Is.SameAs(other), "and the plate wears it");
        });
    }

    // A theme asked for once the plates are gone still comes in: the universe's frames go on for its instance, shown or
    // not.
    [Test]
    public void TheScenesTheme_Changes_WithNoPlateShownAnyMore()
    {
        var root = AddPlate(WorldPosition.Zero, Red);
        Draw("root3d-theme-plate.png");
        _universe.EntityWorld.EntityManager.RemoveEntity(root.Owner);
        RunFrame();
        var themes = _given.ThemeManager;
        var other = themes.Themes.First(theme => !ReferenceEquals(theme, themes.CurrentTheme));

        themes.SetTheme(other);
        for (var frame = 0; frame < 10 && themes.IsThemeChanging; frame++)
        {
            RunFrame();
        }

        Assert.Multiple(() =>
        {
            Assert.That(themes.IsThemeChanging, Is.False);
            Assert.That(themes.CurrentTheme, Is.SameAs(other));
        });
    }

    // Laid out in the universe's frame, its thread works as the loop of the universe's instance: what a plate makes there
    // - a picture to read, a timer - answers there.
    [Test]
    public void APlate_IsLaidOut_OnItsInstancesLoop()
    {
        var entity = new Entity(null, "Probed");
        entity.Transform.Position = WorldPosition.Zero;
        var probe = new LoopProbe { Width = PlateWidth, Height = PlateHeight, Background = new SolidColorBrush(Red) };
        var root = new UIRoot3D { Content = probe };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        Draw("root3d-probe.png");

        Assert.Multiple(() =>
        {
            Assert.That(probe.MeasuredOn, Is.Not.Null, "on a loop");
            Assert.That(probe.MeasuredOn, Is.SameAs(root.Dispatcher), "the instance's");
        });
    }

    // The instance runs by the universe's frames, once each, however many outputs draw its plates.
    [Test]
    public void TheInstance_RunsOncePerUniverseFrame_WithTwoOutputs()
    {
        AddPlate(WorldPosition.Zero, Red);
        var second = new OffscreenOutput(Size, Size);
        _universe.AddOutput(second);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(second);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        rendering.AttachProcessor(new ControlProcessor());
        second.Camera.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        second.Camera.SetFreeLookAt(WorldPosition.Zero);
        RunFrame();
        var begun = _given.FramesBegun;
        var ended = _given.FramesEnded;

        for (var frame = 0; frame < 5; frame++)
        {
            RunFrame();
        }

        Assert.Multiple(() =>
        {
            Assert.That(_given.FramesBegun - begun, Is.EqualTo(5), "begun once a universe frame");
            Assert.That(_given.FramesEnded - ended, Is.EqualTo(5), "and ended once");
        });
    }

    // The universe is given its instance as it is made - here one extending the default -, and its plates live there.
    [Test]
    public void APlate_LivesInTheInstanceTheUniverseWasGiven()
    {
        var root = AddPlate(WorldPosition.Zero, Red);

        Draw("root3d-given-instance.png");

        Assert.Multiple(() =>
        {
            Assert.That(_universe.EntityWorld.Satellites.Get<IUniverseUI>(), Is.SameAs(_given));
            Assert.That(root.ThemeManager, Is.SameAs(_given.ThemeManager));
        });
    }

    [Test]
    public void ARootsViewModel_IsDrawnByTheTemplateItsMapsResourcesGive()
    {
        var code = new WorldCode();
        _universe.EntityWorld.Satellites.Add<IWorldCode>(code);
        code.Replace([], [typeof(GreenRoot).Assembly]);
        var entity = new Entity(null, "Green");
        entity.Transform.Position = WorldPosition.Zero;
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        RunFrame();
        // The game gives the root its view model; the map's resources draw it.
        var root = entity.GetComponent<GreenRoot>();
        root.Content = new GreenPlate();

        var pixels = Draw("root3d-map-template.png");

        Assert.That(Shows(pixels, PlatePixel(root), Green), Is.True, Describe(pixels, PlatePixel(root)));
    }

    [Test]
    public void APlateTheWorldsCodeWrites_IsPutOnTheEntityItNames_AndDrawn()
    {
        var code = new WorldCode();
        _universe.EntityWorld.Satellites.Add<IWorldCode>(code);
        code.Replace([], [typeof(OrcPlate).Assembly]);
        var orc = new Entity(null, "Orc");
        orc.Transform.Position = WorldPosition.Zero;
        _universe.EntityWorld.EntityManager.AddEntity(orc, _universe.EntityWorld.MainScene);

        var pixels = Draw("root3d-placed-by-name.png");
        var plate = orc.GetComponent<OrcPlate>();

        Assert.That(plate, Is.Not.Null, "put on the entity it names");
        Assert.That(Shows(pixels, PlatePixel(plate), Green), Is.True, Describe(pixels, PlatePixel(plate)));
    }

    // A measure, not a check: frame time and bytes allocated a frame with many named, barred entities, with the
    // camera still, and moving, which moves every root on the screen each frame; and turned in the world, each turned anew as the camera moves.
    [Explicit, TestCase(0, false, false), TestCase(100, false, false), TestCase(1000, false, false),
     TestCase(1000, true, false), TestCase(1000, true, true)]
    public void Measure_FramesWithManyRoots(int count, bool cameraMoves, bool turned)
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
            entity.AddComponent(new UIRoot3D
            {
                Content = plate,
                FacesCamera = !turned,
                Rotation = new Vector3F(0, random.NextSingle() * 120 - 60, 0),
            });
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
            $"MEASURE {count}{(cameraMoves ? " moving" : "")}{(turned ? " turned" : "")}: first frame {first.Elapsed.TotalMilliseconds:0.0} ms, {clock.Elapsed.TotalMilliseconds / Measured:0.000} ms a frame, {allocated / Measured} bytes a frame");
    }

    // A measure, not a check: 1000 plates, each a name and a bar whose value changes every frame - set on the bar, or on
    // a component of the entity the bar is bound to (UniverseBinding), with the name bound to the entity too.
    [Explicit, TestCase(false), TestCase(true)]
    public void Measure_FramesWithManyChangingRoots(bool bound)
    {
        const int Count = 1000;
        var random = new Random(1);
        var bars = new List<Controls.ProgressBar>();
        var hitpoints = new List<Hitpoints>();
        for (var index = 0; index < Count; index++)
        {
            var entity = new Entity(null, "Guard " + index);
            entity.Transform.Position = new WorldPosition(random.NextDouble() * 16 - 8, random.NextDouble() * 16 - 8,
                random.NextDouble() * 30);
            var left = new Hitpoints { Left = random.NextDouble() };
            entity.AddComponent(left);
            hitpoints.Add(left);
            var name = new TextBlock();
            var bar = new Controls.ProgressBar { Width = 100, Maximum = 1 };
            bars.Add(bar);
            if (bound)
            {
                name.SetBinding(nameof(TextBlock.Text), new UniverseBinding(nameof(Entity.Name)));
                bar.SetBinding(nameof(Controls.ProgressBar.Value),
                    new UniverseBinding(nameof(Hitpoints.Left)) { Component = typeof(Hitpoints) });
            }
            else
            {
                name.Text = entity.Name;
                bar.Value = left.Left;
            }

            var plate = new Controls.Panels.StackPanel();
            plate.Children.Add(name);
            plate.Children.Add(bar);
            entity.AddComponent(new UIRoot3D { Content = plate });
            _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        }

        for (var frame = 0; frame < 60; frame++)
        {
            RunFrame();
            System.Threading.Thread.Sleep(10);
        }

        const int Measured = 200;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var universeFrame = new System.Diagnostics.Stopwatch();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < Measured; frame++)
        {
            for (var index = 0; index < Count; index++)
            {
                var value = (frame + index) % 100 / 100.0;
                if (bound)
                {
                    hitpoints[index].Left = value;
                }
                else
                {
                    bars[index].Value = value;
                }
            }

            _output.Camera?.Update(default);
            universeFrame.Start();
            _universe.RunOnce(default(AppTime));
            universeFrame.Stop();
            _universe.Submit();
        }

        clock.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.Progress.WriteLine(
            $"MEASURE changing {(bound ? "bound" : "set")}: {clock.Elapsed.TotalMilliseconds / Measured:0.000} ms a frame, " +
            $"{universeFrame.Elapsed.TotalMilliseconds / Measured:0.000} ms of it the universe's frame before submitting, " +
            $"{allocated / Measured} bytes a frame");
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
            Content = new TextBlock { Text = "Guard", FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgba(255, 255, 255)) }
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
            Content = new Border { Width = PlateWidth, Height = PlateHeight, Background = new SolidColorBrush(color) }
        };
        entity.AddComponent(root);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return root;
    }

    // Starting at its point, which stands so many meters to the right on the screen.
    private CountedPlate AddCounted(double right, double rank)
    {
        var across = _output.Camera.Right;
        var entity = new Entity(null, "Counted");
        entity.Transform.Position = new WorldPosition(across.X * right, across.Y * right, across.Z * right);
        var plate = new CountedPlate(rank);
        entity.AddComponent(plate);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return plate;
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

    // The pixel half a plate's height above the point of the plate standing at the world's middle that is the given
    // meters along it.
    private Vector2F PlateMiddle(Vector3F along)
    {
        var at = AnchorPixel(new WorldPosition(along.X, along.Y, along.Z));
        return new Vector2F(MathF.Round(at.X), MathF.Round(at.Y) - PlateHeight / 2);
    }

    // How many pixels across the screen a meter across is at <paramref name="point"/>.
    private float PixelsPerMeter(WorldPosition point)
    {
        var at = AnchorPixel(point);
        var across = AnchorPixel(new WorldPosition(point.X + 1, point.Y, point.Z));
        return MathF.Abs(across.X - at.X);
    }

    // The box round every red pixel.
    private static RectangleF RedBox(byte[] pixels)
    {
        var left = int.MaxValue;
        var top = int.MaxValue;
        var right = -1;
        var bottom = -1;
        for (var y = 0; y < (int)Size; y++)
        {
            for (var x = 0; x < (int)Size; x++)
            {
                if (!Shows(pixels, new Vector2F(x, y), Red))
                {
                    continue;
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        return right < 0 ? new RectangleF(0, 0, 0, 0) : new RectangleF(left, top, right - left + 1, bottom - top + 1);
    }

    // A screen of the world stands in it as the scene does: a meter wide, half a meter tall, its middle at its entity -
    // its edges where the camera puts those points of the world, smaller farther off, hidden past the view.
    [Test]
    public void AScreenOfTheWorld_StandsWhereTheCameraSeesItsPoints()
    {
        var entity = new Entity(null, "Console");
        entity.Transform.Position = WorldPosition.Zero;
        entity.AddComponent(new UIRoot3D
        {
            VerticalAlignment = VerticalAlignment.Center,
            WorldSize = new Vector2F(1f, 0.5f),
            Content = new Border { Width = 200, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Draw("root3d-world-screen.png");
        var middle = AnchorPixel(WorldPosition.Zero);
        var inside = AnchorPixel(new WorldPosition(0.45, 0.2, 0));
        var outside = AnchorPixel(new WorldPosition(0.55, 0, 0));
        var below = AnchorPixel(new WorldPosition(0, 0.3, 0));

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, middle, Green), Is.True, "its middle at its entity");
            Assert.That(Shows(pixels, inside, Green), Is.True, "and as far as its corner reaches in the world");
            Assert.That(Shows(pixels, outside, Green), Is.False, "not past its half a meter to the side");
            Assert.That(Shows(pixels, below, Green), Is.False, "nor past its quarter of a meter down");
        });
    }

    // Turned with its entity, a screen of the world is turned in perspective: its points are where the camera sees the
    // turned points of the world - its far edge shorter than its near one.
    [Test]
    public void AScreenOfTheWorld_TurnsWithItsEntity()
    {
        var entity = new Entity(null, "Console");
        entity.Transform.Position = WorldPosition.Zero;
        var turn = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(60), 0f, 0f);
        entity.Transform.Rotation = turn.As<double>();
        entity.AddComponent(new UIRoot3D
        {
            FacesCamera = false,
            VerticalAlignment = VerticalAlignment.Center,
            WorldSize = new Vector2F(2f, 1f),
            Content = new Border { Width = 200, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Draw("root3d-world-screen-turned.png");
        WorldPosition Turned(float x, float y)
        {
            var point = Vector3F.Transform(new Vector3F(x, y, 0), turn);
            return new WorldPosition(point.X, point.Y, point.Z);
        }

        var nearEdge = AnchorPixel(Turned(-0.9f, 0));
        var farEdge = AnchorPixel(Turned(0.9f, 0));
        var nearTop = AnchorPixel(Turned(-1f, -0.5f));
        var nearBottom = AnchorPixel(Turned(-1f, 0.5f));
        var farTop = AnchorPixel(Turned(1f, -0.5f));
        var farBottom = AnchorPixel(Turned(1f, 0.5f));
        var past = AnchorPixel(Turned(1.2f, 0));

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, nearEdge, Green), Is.True, "near its one edge");
            Assert.That(Shows(pixels, farEdge, Green), Is.True, "near its other");
            Assert.That(Shows(pixels, past, Green), Is.False, "not past it");
            Assert.That(System.Math.Abs(nearTop.Y - nearBottom.Y), Is.Not.EqualTo(System.Math.Abs(farTop.Y - farBottom.Y)).Within(1),
                "precondition: one edge nearer the camera than the other");
        });
    }

    // Standing right of its entity's point, moved back over it: a mark at its start is on the point.
    [Test]
    public void ARootsNegativeMargin_MovesItOverItsPoint()
    {
        var entity = new Entity(null, "Label");
        entity.Transform.Position = WorldPosition.Zero;
        entity.AddComponent(new UIRoot3D
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(-30, 0, 0, 0),
            Content = new Border { Width = 100, Height = 20, Background = new SolidColorBrush(Red) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var box = RedBox(Draw("root3d-margin.png"));
        var point = AnchorPixel(WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(box.X, Is.EqualTo(point.X - 30).Within(1));
            Assert.That(box.Width, Is.EqualTo(100).Within(1));
            Assert.That(box.Y, Is.EqualTo(point.Y - 10).Within(1));
        });
    }

    // Its 200 points a meter wide, its margin of -50 points is a quarter of a meter: in its own plane, turned with it.
    [Test]
    public void AScreenOfTheWorld_IsMovedByItsMargin_InItsOwnPlane()
    {
        var entity = new Entity(null, "Console");
        entity.Transform.Position = WorldPosition.Zero;
        var turn = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(40), 0f, 0f);
        entity.Transform.Rotation = turn.As<double>();
        entity.AddComponent(new UIRoot3D
        {
            FacesCamera = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(-50, 0, 0, 0),
            WorldSize = new Vector2F(1f, 0.5f),
            Content = new Border { Width = 200, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("root3d-world-margin.png");

        Assert.Multiple(() =>
        {
            Assert.That(ShowsAt(-0.2f), Is.True, "over its point as far as the margin moves it");
            Assert.That(ShowsAt(-0.35f), Is.False, "not farther");
            Assert.That(ShowsAt(0.65f), Is.True, "a meter wide all the same");
            Assert.That(ShowsAt(0.9f), Is.False, "not wider");
        });

        bool ShowsAt(float along)
        {
            var point = Vector3F.Transform(new Vector3F(along, 0, 0), turn);
            return Shows(pixels, AnchorPixel(new WorldPosition(point.X, point.Y, point.Z)), Green);
        }
    }

    // A screen of the world behind a cube is hidden by it, as the scene's own surfaces are; a part that clears it shows.
    [Test]
    public void AScreenOfTheWorld_BehindACube_IsHiddenWhereTheCubeIs()
    {
        var entity = new Entity(null, "Console");
        entity.Transform.Position = new WorldPosition(0, 0, 4);
        entity.AddComponent(new UIRoot3D
        {
            VerticalAlignment = VerticalAlignment.Center,
            WorldSize = new Vector2F(8f, 2f),
            Content = new Border { Width = 400, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("root3d-world-screen-behind.png");
        var behind = AnchorPixel(new WorldPosition(0, 0, 4));
        var clear = AnchorPixel(new WorldPosition(3.6, 0, 4));

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, behind, Green), Is.False, "hidden where the cube stands before it");
            Assert.That(Shows(pixels, clear, Green), Is.True, "shown where it clears the cube");
        });
    }

    // Seen through walls, a screen of the world is drawn over the cube before it, as a plate seen through them is.
    [Test]
    public void AScreenOfTheWorld_SeenThroughWalls_IsDrawnOverTheCube()
    {
        var entity = new Entity(null, "Console");
        entity.Transform.Position = new WorldPosition(0, 0, 4);
        entity.AddComponent(new UIRoot3D
        {
            VerticalAlignment = VerticalAlignment.Center,
            WorldSize = new Vector2F(8f, 2f),
            ShowsThroughWalls = true,
            Content = new Border { Width = 400, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("root3d-world-screen-through.png");

        Assert.That(Shows(pixels, AnchorPixel(new WorldPosition(0, 0, 4)), Green), Is.True, "over the cube before it");
    }

    // A screen of the world facing the camera lies in the screen's plane however its entity is turned and wherever the
    // camera looks from: its edges along the camera's right, as tall as each other.
    [Test]
    public void AScreenOfTheWorld_FacingTheCamera_IgnoresItsEntitysTurn()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(6, -2, -8);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var entity = new Entity(null, "Sign");
        entity.Transform.Position = WorldPosition.Zero;
        entity.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(60), 0f, 0f).As<double>();
        entity.AddComponent(new UIRoot3D
        {
            FacesCamera = true,
            VerticalAlignment = VerticalAlignment.Center,
            WorldSize = new Vector2F(2f, 1f),
            Content = new Border { Width = 200, Height = 100, Background = new SolidColorBrush(Green) }
        });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("root3d-world-screen-facing.png");
        var right = eye.Right;
        var down = -eye.Up;
        WorldPosition Along(double across, double below) =>
            new(right.X * across + down.X * below, right.Y * across + down.Y * below, right.Z * across + down.Z * below);
        var leftTop = AnchorPixel(Along(-1, -0.5));
        var leftBottom = AnchorPixel(Along(-1, 0.5));
        var rightTop = AnchorPixel(Along(1, -0.5));
        var rightBottom = AnchorPixel(Along(1, 0.5));

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, AnchorPixel(Along(-0.9, 0)), Green), Is.True, "its left edge, along the camera's right");
            Assert.That(Shows(pixels, AnchorPixel(Along(0.9, 0)), Green), Is.True, "its right edge");
            Assert.That(Shows(pixels, AnchorPixel(Along(1.15, 0)), Green), Is.False, "not past them");
            Assert.That(leftBottom.Y - leftTop.Y, Is.EqualTo(rightBottom.Y - rightTop.Y).Within(1.5),
                "its edges as tall as each other: in the screen's plane");
        });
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

        return Pixels(_output.ReadFrame(), savedAs);
    }

    private static byte[] Pixels(Image picture, string savedAs)
    {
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
