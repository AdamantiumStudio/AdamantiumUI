using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Rendering;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI3D;

// The scene's UIRoot3D trees: ordinary 2D controls, laid out and drawn by the 2D renderer as one window's content is -
// one tree, one layout, one drawing - each root standing over its entity at its own depth. They live in the universe's
// own instance of the UI, laid out, recorded and drawn in its frames, on its thread.
public sealed partial class ControlProcessor
{
    // Where a shown root's entity's point fell on the screen, in the viewport's pixels, at what depth - null pixel when the
    // camera does not see it.
    private readonly record struct RootPoint(UIRoot3D Root, Vector2F? Pixel, float Depth);

    // What this thread saw of the scene for one layout: the shown roots and the camera's view.
    private sealed class SceneView
    {
        public readonly List<RootPoint> Points = [];
        public float Width;
        public float Height;
        public float Scale;
    }

    // A root drawn this layout, and the order it is drawn in: those seen through walls first, then the farthest.
    private readonly record struct ShownRoot(UIRoot3D Root, bool ThroughWalls, float Depth);

    // The nearest depth a root stands at, short of 1, the nearest the overlay's projection keeps.
    private const float NearestDepth = 0.999f;

    private readonly HashSet<UIRoot3D> _inView = [];
    // The overlay's children, as the roots they are. The trees' thread's.
    private readonly List<UIRoot3D> _roots = [];
    private readonly List<ShownRoot> _shownRoots = [];
    private readonly Rect2D _keptScissor = new() { Offset = new Offset2D(), Extent = new Extent2D() };
    // Of the overlay's instance once the overlay claims them.
    private RenderDirtyScope _rootMarks = new();
    // What this frame sees of the scene.
    private readonly SceneView _view = new();
    // Held while the drawing records or is made again: a device change may make it again on another thread.
    private readonly Lock _drawingGate = new();
    private SceneOverlay _overlay;
    // The universe's instance of the UI, once a root was first shown: until then nothing is laid out.
    private UniverseUI _ui;
    // What the roots' trees are built with and kept in: drawn against the scene's depth.
    private RenderUnitFactory _rootUnits;
    private RenderCache _rootDrawing;
    private volatile bool _drawsRoots;

    private void CreateRootResources()
    {
        lock (_drawingGate)
        {
            _rootUnits = new RenderUnitFactory(GraphicsDevice, new ResourceFactory(GraphicsDeviceService),
                UIDepthTest.Scene);
            _rootDrawing = new RenderCache(new DrawingContext(), _rootUnits) { Dirty = _rootMarks };
            // A new drawing has recorded nothing: the next record is the whole tree.
            _rootMarks.MarkStructural();
        }
    }

    private void DisposeRootResources()
    {
        lock (_drawingGate)
        {
            _rootDrawing?.DisposeUnits();
            _rootDrawing?.DisposeDeviceResources();
            _rootUnits?.Dispose();
            _rootDrawing = null;
            _rootUnits = null;
            _drawsRoots = false;
        }
    }

    // The roots let go of, on the universe's thread - they can stand in another drawing - and the marks with them: attached
    // again, the processor gathers them anew under marks of its own.
    private void ForgetRoots()
    {
        var overlay = _overlay;
        var marks = _rootMarks;
        _rootMarks = new RenderDirtyScope();
        var ui = _ui;
        if (ui == null)
        {
            return;
        }

        // Forgotten by the instance at once: a theme swap restyles it no more, though the loop may not run again.
        if (overlay != null)
        {
            ui.Forget(overlay);
        }

        ui.Dispatcher.Loop.RunOnLoop(() =>
        {
            lock (_drawingGate)
            {
                overlay?.Children.Clear();
                if (ReferenceEquals(_overlay, overlay))
                {
                    _overlay = null;
                    _roots.Clear();
                }
            }

            marks.Retire();
        });
    }

    /// <summary>Sees where the roots' entities stand, has the roots laid out, stood over them and recorded in the
    /// universe's frame, and readies what was recorded to be drawn, before the frame's rendering begins.</summary>
    public override void PreRender()
    {
        var camera = Window?.Camera;
        var scene = Scene;
        if (camera == null || scene == null || _rootDrawing == null)
        {
            return;
        }

        See(scene, camera, _view);
        // Made once a root is first shown - or already, by the game asking for it to change its theme.
        if (_ui == null && _view.Points.Count > 0)
        {
            _ui = UniverseUI.Of(EntityWorld);
        }

        if (_ui is { } ui)
        {
            ui.BeginFrame();
            try
            {
                LayOut(_view, ui);
            }
            finally
            {
                ui.EndFrame();
            }
        }

        var drawing = _rootDrawing;
        drawing.ApplyFrame();
        if (drawing.NeedsTransformRebake)
        {
            drawing.ProcessCommands(drawing.AppliedProjection, camera.PixelsPerPoint);
        }

        drawing.PreRender();
    }

    // The roots of the shown entities, where their points fall on the screen and how deep.
    private static void See(Scene scene, Camera camera, SceneView view)
    {
        view.Points.Clear();
        view.Scale = camera.PixelsPerPoint;
        view.Width = camera.Width;
        view.Height = camera.Height;
        var forward = camera.Forward.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var root in scene.Components.Of<UIRoot3D>())
        {
            if (root.Owner is not { } owner || !IsShown(owner))
            {
                continue;
            }

            var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
            var seen = ScreenPlacement.TryProject(inRender, forward, viewProjection, camera.Width, camera.Height,
                root.FarthestDistance, out var pixel);
            view.Points.Add(new RootPoint(root, seen ? new Vector2F(pixel.X, pixel.Y) : null,
                root.ShowsThroughWalls ? 1 : pixel.Z));
        }
    }

    // The roots of the view made the overlay's children, laid out, each stood over its point at its depth - or hidden
    // where the camera does not see it - and recorded. On the universe's thread.
    private void LayOut(SceneView view, UniverseUI ui)
    {
        lock (_drawingGate)
        {
            var drawing = _rootDrawing;
            var shows = drawing != null && Gather(view, ui);
            if (drawing == null || _overlay == null)
            {
                _drawsRoots = false;
                return;
            }

            // Laid out even with nothing in it: a theme swap waits for the layout of what it restyles to settle.
            var scale = view.Scale;
            _overlay.UpdateLayout(view.Width / scale, view.Height / scale);
            if (!shows)
            {
                _drawsRoots = false;
                return;
            }

            Stand(view, scale);
            drawing.RecordFrame(_overlay);
            _drawsRoots = _shownRoots.Count > 0;
        }
    }

    // The overlay's children made the view's roots: those gone taken out, the new put in; whether there are any.
    private bool Gather(SceneView view, UniverseUI ui)
    {
        _inView.Clear();
        foreach (var point in view.Points)
        {
            // A root another view of the scene already shows stays there: an element stands in one tree.
            if (point.Root.VisualParent is { } parent && !ReferenceEquals(parent, _overlay))
            {
                continue;
            }

            _inView.Add(point.Root);
        }

        if (_overlay == null)
        {
            if (_inView.Count == 0)
            {
                return false;
            }

            // A root of the universe's instance: the trees under it take its dispatcher.
            _overlay = new SceneOverlay { Dispatcher = ui.Dispatcher };
            _overlay.ClaimRenderScope(_rootMarks);
            ui.Show(_overlay);
        }

        for (var index = _roots.Count - 1; index >= 0; index--)
        {
            var root = _roots[index];
            if (!_inView.Remove(root))
            {
                _overlay.Children.Remove(root);
                _roots.RemoveAt(index);
            }
        }

        // What is left is new.
        foreach (var root in _inView)
        {
            _overlay.Children.Add(root);
            _roots.Add(root);
        }

        return _roots.Count > 0;
    }

    // Each root against its point by its alignment, at the point's depth, and drawn in order: those seen through walls
    // first, so a nearer one behind a wall still covers them where it shows; then the farthest first, so a nearer one
    // covers it, as the depth is not written.
    private void Stand(SceneView view, float scale)
    {
        _shownRoots.Clear();
        var projection = _overlay.GetProjectionMatrix();
        foreach (var point in view.Points)
        {
            var root = point.Root;
            if (!ReferenceEquals(root.VisualParent, _overlay))
            {
                continue;
            }

            if (point.Pixel is not { } pixel)
            {
                root.Visibility = Visibility.Hidden;
                continue;
            }

            var size = root.DesiredSize;
            var corner = ScreenPlacement.Against(pixel,
                new SizeF((float)size.Width * scale, (float)size.Height * scale), root.HorizontalAlignment,
                root.VerticalAlignment);
            // The depth the projection gives a point is z * M33 + M43: the move in depth that lands on the point's. Short of
            // the nearest the projection keeps: what a tree draws a little in front of itself - its text - is not clipped.
            var depth = MathF.Min(point.Depth, NearestDepth);
            root.StandAt(corner.X / scale, corner.Y / scale, (depth - projection.M43) / projection.M33);
            root.Visibility = Visibility.Visible;
            _shownRoots.Add(new ShownRoot(root, root.ShowsThroughWalls, point.Depth));
        }

        _shownRoots.Sort(static (one, other) => one.ThroughWalls != other.ThroughWalls
            ? other.ThroughWalls.CompareTo(one.ThroughWalls)
            : one.Depth.CompareTo(other.Depth));
        for (var rank = 0; rank < _shownRoots.Count; rank++)
        {
            _shownRoots[rank].Root.ZIndex = rank;
        }
    }

    // The roots drawn in the scene's open pass, against its depth; the device given back as found.
    private void RenderRoots()
    {
        var drawing = _rootDrawing;
        if (!_drawsRoots || drawing == null)
        {
            return;
        }

        var device = GraphicsDevice;
        var scissor = device.CurrentScissors[0];
        _keptScissor.Offset.X = scissor.Offset.X;
        _keptScissor.Offset.Y = scissor.Offset.Y;
        _keptScissor.Extent.Width = scissor.Extent.Width;
        _keptScissor.Extent.Height = scissor.Extent.Height;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        var depthCompare = device.DepthCompareFunction;
        var blend = device.ColorBlendEnabled;
        var blendEquation = device.ColorBlendEquation;
        try
        {
            // For the draws that set no depth state of their own.
            DepthTesting.Apply(device, UIDepthTest.Scene);
            drawing.Render(device, _keptScissor);
        }
        finally
        {
            device.SetScissors(_keptScissor);
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
            device.DepthCompareFunction = depthCompare;
            device.ColorBlendEnabled = blend;
            device.ColorBlendEquation = blendEquation;
        }
    }
}
