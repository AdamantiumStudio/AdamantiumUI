using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI3D;

// A game that uses the scene's controls has them drawn: its universe attaches this processor to its rendering.
[assembly: SceneRenderingProcessor(typeof(ControlProcessor))]

namespace Adamantium.UI3D;

/// <summary>Shows the scene's <see cref="IUIComponent3D"/> trees over their entities, after the scene and before the
/// editor's tools, knowing none of their controls by its kind: each root - a component of its entity - is measured,
/// stood against its entity's point by its alignment - over it by the middle of its bottom edge unless it says
/// otherwise - turned to the camera, as big on the screen however far it is, and asked to draw its tree, at its
/// entity's depth, so what the scene drew in front of it hides it.</summary>
public sealed partial class ControlProcessor : RenderingProcessor
{
    // A root as this frame shows it.
    private readonly record struct Shown(IUIComponent3D Root, Vector3F Pixel);

    private static readonly SizeF Unbounded = new(float.PositiveInfinity, float.PositiveInfinity);

    private readonly List<Shown> _shown = [];
    // The roots shown this frame and the last: those the last had and this one has not let go of their resources.
    private HashSet<IUIComponent3D> _measured = [];
    private HashSet<IUIComponent3D> _measuredBefore = [];
    // What asks the universe for frames.
    private IUniverseWatcher _frames;
    // Pixels a point: the controls' sizes are in points.
    private float _scale = 1;

    /// <summary>After the scene (0) and the editor's tools in it (100): the scene's controls cover icons and handles.
    /// Only what the tools draw on top (the orientation cube) goes over them.</summary>
    public override int Order => 200;

    protected override void CreateDeviceResources()
    {
        DisposeDeviceResources();
        DisposeRootResources();
        _sprites = new SpriteBatch(GraphicsDevice);
        _fonts = new FontRenderer(GraphicsDevice);
        TakeUniverseUI();
        EntityWorld?.Satellites.TryGet(out _frames);
        CreateRootResources();
        base.CreateDeviceResources();
    }

    protected override void OnDetached()
    {
        DisposeDeviceResources();
        DisposeRootResources();
        ForgetRoots();
        ReleaseAll(_measured);
        ReleaseAll(_measuredBefore);
        base.OnDetached();
    }

    public override void Draw(AppTime appTime)
    {
        ActiveCamera = Window.Camera;
        var scene = Scene;
        if (ActiveCamera == null || scene == null)
        {
            return;
        }

        FontAtlasStore.PumpReadyGlyphs();
        _scale = ActiveCamera.PixelsPerPoint;
        Collect(scene);
        if (_shown.Count > 0)
        {
            // The farthest first, so a nearer half-transparent background blends over it: the depth is reversed.
            _shown.Sort(static (one, other) => one.Pixel.Z.CompareTo(other.Pixel.Z));
            RenderAll();
        }

        ReleaseUnmeasured();
        RenderRoots();
        AskForTheLettersStillMade();
    }

    // Letters still being made were left out of this frame's text: a universe drawing on demand draws this output again
    // as they land, as the application's loop does for its windows - else they show only when something else asks.
    private void AskForTheLettersStillMade()
    {
        if ((_shown.Count > 0 || _drawsRoots) && FontAtlasStore.HasPendingGlyphs)
        {
            _frames?.Invalidate(Window);
        }
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // The roots shown last frame and not this one let go of what their trees keep to be drawn.
    private void ReleaseUnmeasured()
    {
        foreach (var root in _measuredBefore)
        {
            if (!_measured.Contains(root))
            {
                root.Release();
            }
        }

        (_measuredBefore, _measured) = (_measured, _measuredBefore);
        _measured.Clear();
    }

    private static void ReleaseAll(HashSet<IUIComponent3D> roots)
    {
        foreach (var root in roots)
        {
            root.Release();
        }

        roots.Clear();
    }

    // Each enabled root of a shown entity the camera sees, measured and placed over its entity's point.
    private void Collect(Scene scene)
    {
        _shown.Clear();
        var camera = ActiveCamera;
        var forward = camera.Forward.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var root in scene.Components.Of<IUIComponent3D>())
        {
            var owner = root.Owner;
            if (!root.IsEnabled || owner == null || !IsShown(owner))
            {
                continue;
            }

            var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
            if (!ScreenPlacement.TryProject(inRender, forward, viewProjection, camera.Width, camera.Height,
                    root.FarthestDistance, out var pixel))
            {
                continue;
            }

            root.Measure(Unbounded, this);
            root.Arrange(ScreenPlacement.Against(new Vector2F(pixel.X, pixel.Y), root.DesiredSize, root.HorizontalAlignment,
                root.VerticalAlignment).Bounds);
            _measured.Add(root);
            _shown.Add(new Shown(root, pixel));
        }
    }

    // Whether the entity and every entity above it is visible, as the scene draws only those.
    private static bool IsShown(Entity entity)
    {
        for (var at = entity; at != null; at = at.Owner)
        {
            if (!at.Visible)
            {
                return false;
            }
        }

        return true;
    }
}
