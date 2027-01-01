using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core.Media;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The scene's controls tell an editor which entity a plate stands for: the place it stands at, under a pixel of
/// the output whose camera shows it, or inside a frame drawn there.</summary>
[TestFixture]
public class ControlsPickingTests
{
    private const float PixelsPerPoint = 2;

    private SceneControlsInput _input;
    private Camera _camera;
    private Entity _place;
    private UIRoot3D _plate;

    // A plate 100 by 40 points at 100, 100 of an output two pixels to a point, standing at a place under its lamp.
    [SetUp]
    public void ShowAPlate()
    {
        var ui = new UniverseUI();
        ui.BeginFrame();
        var lamp = new Entity(null, "Lamp");
        _place = ControlsPlace.MakeUnder(lamp, "Game.LampPlate");
        _plate = new UIRoot3D { Content = new Border { Width = 100, Height = 40, Background = Brushes.Gray } };
        lamp.AddComponent(_plate);
        _plate.StandOn(_place, false);
        var overlay = new SceneOverlay { UIContext = ui.UIContext };
        overlay.Children.Add(_plate);
        overlay.UpdateLayout(400, 300);
        _plate.StandAt(100, 100, 0, Matrix4x4<double>.Identity);
        _camera = Eye();
        var output = new TestOutput(PixelsPerPoint) { Camera = _camera };
        _input = new SceneControlsInput(ui, new ControlsInspection(ui.Dispatcher));
        _input.Show(overlay, output);
    }

    [Test]
    public void APixelOnAPlate_PicksTheEntityItStandsAt_AndOneBesideItNone()
    {
        var picked = _input.TryPickAt(_camera, Pixel(150, 120), out var entity);
        var beside = _input.TryPickAt(_camera, Pixel(250, 120), out _);
        var elsewhere = _input.TryPickAt(Eye(), Pixel(150, 120), out _);

        Assert.Multiple(() =>
        {
            Assert.That(picked, Is.True);
            Assert.That(entity, Is.SameAs(_place));
            Assert.That(beside, Is.False);
            Assert.That(elsewhere, Is.False, "another camera's output shows no plate");
        });
    }

    [Test]
    public void AFrame_PicksThePlatesAllInsideIt_AndACrossingOneThoseItTouches()
    {
        var around = new List<Entity>();
        var half = new List<Entity>();
        var crossing = new List<Entity>();

        _input.PickIn(_camera, Pixel(90, 90), Pixel(210, 150), false, around);
        _input.PickIn(_camera, Pixel(150, 90), Pixel(250, 150), false, half);
        _input.PickIn(_camera, Pixel(150, 90), Pixel(250, 150), true, crossing);

        Assert.Multiple(() =>
        {
            Assert.That(around, Is.EqualTo(new[] { _place }));
            Assert.That(half, Is.Empty);
            Assert.That(crossing, Is.EqualTo(new[] { _place }));
        });
    }

    // A press on it opens the list: taken by a tool that moves, the rest of the stack could not be reached. A frame takes
    // all of it.
    [Test]
    public void APlateOfAStack_IsNotPicked_AndAFramePicksAllOfTheStack()
    {
        var under = new Entity(null, "Under");
        var stacked = new UIRoot3D();
        under.AddComponent(stacked);
        _plate.StackedRoots = [stacked];
        var framed = new List<Entity>();

        var picked = _input.TryPickAt(_camera, Pixel(150, 120), out _);
        _input.PickIn(_camera, Pixel(90, 90), Pixel(210, 150), false, framed);

        Assert.Multiple(() =>
        {
            Assert.That(picked, Is.False);
            Assert.That(framed, Is.EqualTo(new[] { _place, under }));
        });
    }

    private static Vector2F Pixel(float x, float y) => new(x * PixelsPerPoint, y * PixelsPerPoint);

    private static Camera Eye() =>
        new CameraTemplate().BuildEntity(null, "Eye", WorldPosition.Zero, Vector3<double>.ForwardLH, -Vector3<double>.Up,
            800, 600, 0.1f, 1000f).GetComponent<Camera>();
}
