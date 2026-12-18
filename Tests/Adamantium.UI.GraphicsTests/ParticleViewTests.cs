using System;
using System.Diagnostics;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core.Media;
using Adamantium.UI3D;
using NUnit.Framework;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.UI.GraphicsTests;

/// <summary>A <see cref="ParticleView"/> laid over a dark box standing for a button, under a root over the world's middle:
/// a burst flies out past the box's edges, and is gone a life later.</summary>
[TestFixture]
public class ParticleViewTests
{
    private const uint Size = 256;
    private const float BoxWidth = 60;
    private const float BoxHeight = 20;

    private Universe _universe;
    private OffscreenOutput _output;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService()).WithUI(new GamesUniverseUI());
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        rendering.AttachProcessor(new ControlProcessor());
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
    public void ABurst_FliesOutPastTheBoxItIsLaidOver()
    {
        var sparks = AddBox();
        Draw(TimeSpan.FromSeconds(0.1), "particle-view-idle.png");

        sparks.Burst(150);
        var pixels = Draw(TimeSpan.FromSeconds(0.25), "particle-view-burst.png");

        Assert.That(LitOutsideTheBox(pixels), Is.GreaterThan(20));
    }

    [Test]
    public void NoBurst_DrawsNothing()
    {
        AddBox();

        var pixels = Draw(TimeSpan.FromSeconds(0.25), "particle-view-none.png");

        Assert.That(LitOutsideTheBox(pixels), Is.Zero);
    }

    [Test]
    public void ABurst_IsGone_ALifeLater()
    {
        var sparks = AddBox();
        Draw(TimeSpan.FromSeconds(0.1), "particle-view-before.png");

        sparks.Burst(150);
        var pixels = Draw(TimeSpan.FromSeconds(1.5), "particle-view-after.png");

        Assert.That(LitOutsideTheBox(pixels), Is.Zero);
    }

    // A dark box with the view laid over it in one cell, its root over the world's middle.
    private ParticleView AddBox()
    {
        var sparks = new ParticleView { Width = BoxWidth, Height = BoxHeight, Gravity = new Vector2<double>(0, 0) };
        var cell = new Grid();
        cell.Children.Add(new Border
        {
            Width = BoxWidth, Height = BoxHeight, Background = new SolidColorBrush(Color.FromRgba(30, 30, 30)),
        });
        cell.Children.Add(sparks);
        var entity = new Entity(null, "Button");
        entity.AddComponent(new UIRoot3D { Content = cell });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return sparks;
    }

    // Warm pixels a few beyond the box, which stands centered over the middle with its bottom on it.
    private int LitOutsideTheBox(byte[] pixels)
    {
        var anchor = AnchorPixel(WorldPosition.Zero);
        var left = anchor.X - BoxWidth / 2 - 3;
        var right = anchor.X + BoxWidth / 2 + 3;
        var top = anchor.Y - BoxHeight - 3;
        var bottom = anchor.Y + 3;
        var lit = 0;
        for (var y = 0; y < (int)Size; y++)
        {
            for (var x = 0; x < (int)Size; x++)
            {
                var inside = x >= left && x <= right && y >= top && y <= bottom;
                var at = (y * (int)Size + x) * 4;
                if (!inside && pixels[at] > 120 && pixels[at] > pixels[at + 2] + 40)
                {
                    lit++;
                }
            }
        }

        return lit;
    }

    private Vector2F AnchorPixel(WorldPosition point)
    {
        var camera = _output.Camera;
        var inRender = point.OffsetFrom(camera.WorldPosition);
        var pixel = Vector3F.Project(inRender, 0, 0, Size, Size, 0, 1, camera.ViewProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }

    // The UI's animations keep time by the loop's own clock: frames are run for as long as asked, in real time.
    private byte[] Draw(TimeSpan lasting, string savedAs)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            RunFrame();
        }
        while (clock.Elapsed < lasting);

        RunFrame();
        using var stream = new MemoryStream();
        var picture = _output.ReadFrame();
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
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
