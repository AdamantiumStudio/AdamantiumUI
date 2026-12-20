using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Scenes;
using Adamantium.Engine.Templates;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.GraphicsTests;
using Adamantium.UI3D;
using NUnit.Framework;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

[assembly: StartupHud(typeof(HudSceneTests.CornerHud))]

namespace Adamantium.UI.GraphicsTests;

/// <summary>A game's HUD (<see cref="Hud"/>) drawn by its <see cref="HUDProcessor"/> over an output of a universe: the one
/// the game's code starts with, laid out over the whole output, over the scene whatever stands nearer, its view model
/// taken as a view takes its own.</summary>
[TestFixture]
public class HudSceneTests
{
    private const uint Size = 256;
    private const int Frames = 4;
    private static readonly Color Red = Color.FromRgba(220, 40, 40);

    private Universe _universe;
    private OffscreenOutput _output;
    private HUDProcessor _hud;
    private RenderingService _rendering;

    /// <summary>A red bar in the output's bottom left corner, 80 by 24 points; its view model a <see cref="CornerModel"/>.
    /// </summary>
    public sealed class CornerHud : Hud
    {
        public CornerHud()
        {
            Content = new Border
            {
                Width = 80, Height = 24, Background = new SolidColorBrush(Red),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            };
        }

        public override Type ViewModelType => typeof(CornerModel);
    }

    /// <summary>A red bar in the output's top left corner: a scene's own HUD.</summary>
    public sealed class TopHud : Hud
    {
        public TopHud()
        {
            Content = new Border
            {
                Width = 80, Height = 24, Background = new SolidColorBrush(Red),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
        }
    }

    /// <summary>The view model of <see cref="CornerHud"/>: given the universe it is shown in, to read its world by.</summary>
    public sealed class CornerModel(IUniverse universe)
    {
        public IUniverse Universe { get; } = universe;
    }

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService()).WithUI();
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        _rendering = _universe.CreateRenderService<RenderingService>(_output);
        _rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        _hud = new HUDProcessor();
        _rendering.AttachProcessor(_hud);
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
    public void TheGamesStartupHud_IsDrawnOverTheWholeOutput_InItsCorner()
    {
        GiveCode();

        var pixels = Draw("hud-corner.png");

        Assert.Multiple(() =>
        {
            Assert.That(_hud.Shown, Is.InstanceOf<CornerHud>());
            Assert.That(Shows(pixels, new Vector2F(20, Size - 8), Red), Is.True, Describe(pixels, new Vector2F(20, Size - 8)));
            Assert.That(Shows(pixels, new Vector2F(100, Size - 8), Red), Is.False, "no wider than it is");
            Assert.That(Shows(pixels, new Vector2F(20, Size - 40), Red), Is.False, "no taller than it is");
        });
    }

    [Test]
    public void TheHud_IsOverTheScene_WhateverStandsNearer()
    {
        GiveCode();
        // A wall right before the camera, filling the view.
        var wall = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
        wall.Transform.Position = new WorldPosition(0, 0, -8);
        wall.Transform.ScaleFactor = new Vector3F(6, 6, 0.2f);
        wall.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(wall, _universe.EntityWorld.MainScene);

        var pixels = Draw("hud-over-wall.png");

        Assert.That(Shows(pixels, new Vector2F(20, Size - 8), Red), Is.True, Describe(pixels, new Vector2F(20, Size - 8)));
    }

    [Test]
    public void TheHud_TakesItsViewModel_AsAViewDoes_GivenTheUniverse()
    {
        GiveCode();

        Draw("hud-model.png");

        Assert.That(_hud.Shown?.DataContext, Is.InstanceOf<CornerModel>());
        Assert.That(((CornerModel)_hud.Shown.DataContext).Universe, Is.SameAs(_universe), "the universe it is shown in");
    }

    [Test]
    public void TheScenesOwnHud_IsShown_InPlaceOfTheGames_AndTheGamesAgainOnceItNamesNone()
    {
        GiveCode();
        var scene = _universe.EntityWorld.MainScene;

        scene.Hud = typeof(TopHud).FullName;
        var own = Draw("hud-scene.png");
        var ownShown = _hud.Shown;
        scene.Hud = null;
        var games = Draw("hud-scene-none.png");

        Assert.Multiple(() =>
        {
            Assert.That(ownShown, Is.InstanceOf<TopHud>());
            Assert.That(Shows(own, new Vector2F(20, 8), Red), Is.True, Describe(own, new Vector2F(20, 8)));
            Assert.That(Shows(own, new Vector2F(20, Size - 8), Red), Is.False, "not the game's");
            Assert.That(_hud.Shown, Is.InstanceOf<CornerHud>());
            Assert.That(Shows(games, new Vector2F(20, Size - 8), Red), Is.True, Describe(games, new Vector2F(20, Size - 8)));
        });
    }

    // In an editor's view, the HUD comes with the game played on the scene and goes with it.
    // An editor's view draws its own bars over the scene at its edges: the HUD is laid out clear of them.
    [Test]
    public void AHudInset_IsLaidOutClearOfTheEdges()
    {
        GiveCode();
        _rendering.DetachProcessor(_hud);
        _hud = new HUDProcessor { Inset = new Thickness(0, 0, 0, 40) };
        _rendering.AttachProcessor(_hud);

        var pixels = Draw("hud-inset.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(pixels, new Vector2F(20, Size - 8), Red), Is.False, "nothing in the inset");
            Assert.That(Shows(pixels, new Vector2F(20, Size - 48), Red), Is.True, Describe(pixels, new Vector2F(20, Size - 48)));
        });
    }

    [Test]
    public void AHudShownOnlyWhilePlayed_ComesWithTheGame_AndGoesWithIt()
    {
        GiveCode();
        _rendering.DetachProcessor(_hud);
        _hud = new HUDProcessor { ShowsOnlyWhilePlayed = true };
        _rendering.AttachProcessor(_hud);
        var corner = new Vector2F(20, Size - 8);

        var edited = Draw("hud-edited.png");
        var run = GameRun.Start(_universe.EntityWorld.MainScene);
        var played = Draw("hud-played.png");
        run.Stop();
        var stopped = Draw("hud-stopped.png");

        Assert.Multiple(() =>
        {
            Assert.That(Shows(edited, corner, Red), Is.False, "not while the scene is edited");
            Assert.That(Shows(played, corner, Red), Is.True, Describe(played, corner));
            Assert.That(Shows(stopped, corner, Red), Is.False, "gone once the game stops");
        });
    }

    [Test]
    public void CodeNamingNoHud_DrawsNone()
    {
        var pixels = Draw("hud-none.png");

        Assert.Multiple(() =>
        {
            Assert.That(_hud.Shown, Is.Null);
            Assert.That(Shows(pixels, new Vector2F(20, Size - 8), Red), Is.False);
        });
    }

    [Test]
    public void CodeReplaced_WithOneNamingNoHud_TakesTheHudAway()
    {
        var code = GiveCode();
        Draw("hud-before.png");

        code.Replace([typeof(HudSceneTests).Assembly], [typeof(Universe).Assembly]);
        var pixels = Draw("hud-after.png");

        Assert.Multiple(() =>
        {
            Assert.That(_hud.Shown, Is.Null);
            Assert.That(Shows(pixels, new Vector2F(20, Size - 8), Red), Is.False);
        });
    }

    // The world's code this assembly, which starts with CornerHud.
    private WorldCode GiveCode()
    {
        var code = new WorldCode();
        code.Replace([], [typeof(HudSceneTests).Assembly]);
        _universe.EntityWorld.Satellites.Add<IWorldCode>(code);
        return code;
    }

    private static bool Shows(byte[] pixels, Vector2F pixel, Color color)
    {
        var at = Start(pixel);
        return Math.Abs(pixels[at] - color.R) < 30 && Math.Abs(pixels[at + 1] - color.G) < 30 &&
               Math.Abs(pixels[at + 2] - color.B) < 30;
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
