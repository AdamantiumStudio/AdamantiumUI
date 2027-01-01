using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.EntityServices;
using Adamantium.UI.Rendering;
using Serilog;

namespace Adamantium.UI3D;

// The scene's UIRoot3D trees: ordinary 2D controls, laid out and drawn by the 2D renderer as one window's content is -
// one tree, one layout, one drawing - each root standing over its entity at its own depth. They live in the universe's
// own instance of the UI, laid out, recorded and drawn in its frames, on its thread.
public sealed partial class ControlProcessor
{
    // How far in the projection's depth a turned root whose depth is not followed reaches back for each point of it.
    private const float UnfollowedDepthPerPoint = 1e-6f;
    // The nearest depth a root stands at, short of 1, the nearest the overlay's projection keeps.
    private const float NearestDepth = 0.999f;

    private readonly HashSet<UIRoot3D> _inView = [];
    // The overlay's children, as the roots they are. The trees' thread's.
    private readonly List<UIRoot3D> _roots = [];
    private readonly List<ShownRoot> _shownRoots = [];
    private readonly List<UIRoot3D> _hiddenRoots = [];
    private readonly RootStacks _stacks = new();
    // Of the overlay's instance once the overlay claims them.
    private RenderDirtyScope _rootMarks = new();
    // Where this frame sees the shown roots' entities' points.
    private readonly List<RootPoint> _points = [];
    private SceneOverlay _overlay;
    // The instance of the UI the universe was given as it was made: none, and no root is drawn.
    private IUniverseUI _ui;
    // Hands the output's mouse to the roots, given with the instance.
    private SceneControlsInput _input;
    // Which kinds of root are shown, given with the instance; none, every root is.
    private UIRoot3DKinds _kinds;
    // How the roots share the screen, given with the instance.
    private UIRoot3DOptions _options = new();
    // What the roots' trees are built with and stored in: drawn against the scene's depth.
    private RenderUnitFactory _rootUnits;
    private RenderCache _rootDrawing;
    private volatile bool _drawsRoots;
    // The plates' popups: drawn after the plates, from marks of their own, as a window draws its popups.
    private RenderDirtyScope _popupMarks = new();
    private PopupDrawing _popupDrawing;
    private volatile bool _drawsPopups;
    // The pictures of the roots' elements - a drag's ghost -, recorded and drawn in this frame's pass before rendering.
    private VisualRenderer _snapshots;

    // The instance of the UI the universe was given as it was made (WithUI), taken as the processor is attached.
    private void TakeUniverseUI()
    {
        if (_ui != null || EntityWorld == null)
        {
            return;
        }

        if (EntityWorld.Satellites.TryGet(out IUniverseUI ui))
        {
            _ui = ui;
            EntityWorld.Satellites.TryGet(out _input);
            EntityWorld.Satellites.TryGet(out _kinds);
            if (EntityWorld.Satellites.TryGet(out UIRoot3DOptions options))
            {
                _options = options;
            }

            return;
        }

        Log.Logger.Warning("The universe was made with no instance of the UI (WithUI): its scene's controls are not drawn");
    }

    private void CreateRootResources()
    {
        _rootUnits = new RenderUnitFactory(GraphicsDevice, new ResourceFactory(GraphicsDeviceService),
            UIDepthTest.Scene);
        _rootDrawing = new RenderCache(new DrawingContext(), _rootUnits) { Dirty = _rootMarks };
        // A new drawing has recorded nothing: the next record is the whole tree.
        _rootMarks.MarkStructural();
        _popupDrawing = new PopupDrawing(new RenderUnitFactory(GraphicsDevice, new ResourceFactory(GraphicsDeviceService),
            UIDepthTest.Scene), _popupMarks);
        _snapshots = new VisualRenderer(GraphicsDeviceService, new ResourceFactory(GraphicsDeviceService));
        if (_overlay != null)
        {
            _overlay.Snapshots = _snapshots;
        }
    }

    private void DisposeRootResources()
    {
        _rootDrawing?.DisposeDeviceResources();
        _rootUnits?.Dispose();
        _rootDrawing = null;
        _rootUnits = null;
        _drawsRoots = false;
        _popupDrawing?.Dispose();
        _popupDrawing = null;
        _drawsPopups = false;
        _snapshots?.Dispose();
        _snapshots = null;
    }

    // The roots let go of, on the universe's thread - they can stand in another drawing - and the marks with them: attached
    // again, the processor gathers them anew under marks of its own.
    private void ForgetRoots()
    {
        var overlay = _overlay;
        var marks = _rootMarks;
        var popupMarks = _popupMarks;
        _rootMarks = new RenderDirtyScope();
        _popupMarks = new RenderDirtyScope();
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

        var input = _input;
        ui.Dispatcher.Invoke(() =>
        {
            // The output's mouse reaches it no more, and what the pointer was over or held in it lets go.
            if (overlay != null)
            {
                input?.Forget(overlay);
            }

            overlay?.Children.Clear();
            if (ReferenceEquals(_overlay, overlay))
            {
                _overlay = null;
                foreach (var root in _roots)
                {
                    _stacks.Forget(root);
                    root.Output = null;
                }

                _roots.Clear();
            }

            marks.Retire();
            popupMarks.Retire();
        });
    }

    /// <summary>Sees where the roots' entities stand, has the roots laid out, stood over them and recorded in the frame of
    /// the universe's instance of the UI, and readies what was recorded to be drawn, before the frame's rendering begins.
    /// At a breakpoint only the last record is drawn.</summary>
    public override void PreRender()
    {
        var camera = Window?.Camera;
        var scene = Scene;
        if (camera == null || scene == null || _rootDrawing == null)
        {
            return;
        }

        var drawing = _rootDrawing;
        // At a breakpoint the roots stand as the game's last frame left them, as the rest of the game does: the record
        // that frame applied is drawn, and nothing of the instance's trees is read or changed from the drawing thread.
        if (EntityWorld.ServiceManager.DrawsAtBreakpoint)
        {
            drawing.PreRender();
            _popupDrawing?.PreRenderAsApplied();
            return;
        }

        if (_ui is { } ui)
        {
            See(scene, camera);
            // Working as the instance's loop while it lays out and records: what is made there answers there.
            var before = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(ui.UIContext.SynchronizationContext);
            try
            {
                LayOut(camera, ui);
                // Outside the render pass, on the thread the trees live on: a picture asked for is taken in this frame.
                _snapshots?.RecordPendingSnapshots();
                _snapshots?.DrawPendingSnapshots();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }
        }

        drawing.ApplyFrame();
        if (drawing.NeedsTransformRebake)
        {
            drawing.ProcessCommands(drawing.AppliedProjection, camera.PixelsPerPoint);
        }

        drawing.PreRender();
        _popupDrawing?.PreRender(camera.PixelsPerPoint);
    }

    // The roots of the shown entities, where their points fall on the screen and how deep.
    private void See(Scene scene, Camera camera)
    {
        _points.Clear();
        var forward = camera.Forward.As<float>();
        var right = camera.Right.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var root in scene.Components.Of<UIRoot3D>())
        {
            // A root of a kind switched off is not of the view: it leaves the overlay, and the pointer, with it.
            if (root.Anchor is not { } owner || !IsShown(owner) || _kinds?.IsShown(root.Kind) == false)
            {
                continue;
            }

            var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
            var seen = ScreenPlacement.TryProject(inRender, forward, viewProjection, camera.Width, camera.Height,
                root.FarthestDistance, out var pixel);
            var depthPerPixel = seen && !root.FacesCamera && !root.ShowsThroughWalls
                ? ScreenPlacement.DepthPerPixel(inRender, right, forward, viewProjection, camera.Width, camera.Height)
                : 0;
            _points.Add(new RootPoint(root, seen ? new Vector2F(pixel.X, pixel.Y) : null,
                root.ShowsThroughWalls ? 1 : pixel.Z, depthPerPixel));
        }
    }

    // The roots of the view made the overlay's children, laid out, each stood over its point at its depth - or hidden
    // where the camera does not see it - and recorded. On the universe's thread.
    private void LayOut(Camera camera, IUniverseUI ui)
    {
        var drawing = _rootDrawing;
        var shows = drawing != null && Gather(ui, camera);
        if (drawing == null || _overlay == null)
        {
            _drawsRoots = false;
            return;
        }

        // Laid out even with nothing in it: a theme swap waits for the layout of what it restyles to settle.
        var scale = camera.PixelsPerPoint;
        _overlay.RenderScale = scale;
        _overlay.UpdateLayout(camera.Width / scale, camera.Height / scale);
        if (!shows)
        {
            _drawsRoots = false;
            _drawsPopups = false;
            return;
        }

        Stand(scale, camera);
        // Where the plates stand now is where their popups are fitted inside the camera's view.
        _overlay.LayoutPopups();
        _overlay.FollowCaret();
        // The roots moved under a still mouse: what it is over decided anew, as a window does after its layout.
        ui.UIContext.Pointers.RefreshPointerOver(_overlay);
        drawing.RecordFrame(_overlay);
        _drawsRoots = _shownRoots.Count > 0;
        RecordPopups(ui, scale);
    }

    // The plates' popups recorded when they could look other than last time, as a window's are.
    private void RecordPopups(IUniverseUI ui, float scale)
    {
        if (_popupDrawing is not { } popups)
        {
            return;
        }

        var roots = new List<IUIComponent>();
        var painted = new List<IUIComponent>();
        foreach (var plate in _overlay.PlatesBackToFront)
        {
            PaintOver(plate, roots, painted);
        }

        popups.Record(ui.UIContext, roots, painted, scale, _overlay.GetProjectionMatrix());
        _drawsPopups = roots.Count > 0;
    }

    // What is drawn over a plate, as a window draws it over its content: the decorations of its controls, then its
    // popups, each followed by the decorations of what it holds.
    private static void PaintOver(UIRoot3D plate, List<IUIComponent> roots, List<IUIComponent> painted)
    {
        var popups = plate.PopupLayer.Roots;
        var adorners = plate.AdornerLayer.Adorners;
        foreach (var adorner in adorners)
        {
            if (!popups.Any(popup => PopupRenderProcessor.AdornsSomethingIn(adorner, popup)))
            {
                roots.Add(adorner);
                AdornerRenderProcessor.Collect(adorner, painted);
            }
        }

        foreach (var popup in popups)
        {
            roots.Add(popup);
            RenderCache.FlattenInPaintOrder(popup, painted);
            foreach (var adorner in adorners)
            {
                if (PopupRenderProcessor.AdornsSomethingIn(adorner, popup))
                {
                    roots.Add(adorner);
                    AdornerRenderProcessor.Collect(adorner, painted);
                }
            }
        }
    }

    // The overlay's children made the view's roots: those gone taken out, the new put in, each told its view and how far
    // its point is from the view's camera; whether there are any.
    private bool Gather(IUniverseUI ui, Camera camera)
    {
        _inView.Clear();
        foreach (var point in _points)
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
            _overlay = new SceneOverlay { UIContext = ui.UIContext, Snapshots = _snapshots };
            _overlay.ClaimRenderScope(_rootMarks);
            ui.Show(_overlay);
            _input?.Show(_overlay, Window);
        }

        for (var index = _roots.Count - 1; index >= 0; index--)
        {
            var root = _roots[index];
            if (!_inView.Remove(root))
            {
                _overlay.Children.Remove(root);
                _roots.RemoveAt(index);
                _stacks.Forget(root);
                if (ReferenceEquals(root.Output, Window))
                {
                    root.Output = null;
                }
            }
        }

        // What is left is new.
        foreach (var root in _inView)
        {
            _overlay.Children.Add(root);
            _roots.Add(root);
        }

        var right = camera.Right.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var root in _roots)
        {
            root.Output = Window;
            if (root.Anchor is { } owner)
            {
                root.CameraDistance = (owner.Transform.WorldPosition - camera.WorldPosition).Length();
                var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
                root.PointsPerMeter = ScreenPlacement.PixelsPerMeter(inRender, right, viewProjection, camera.Width,
                    camera.Height) / camera.PixelsPerPoint;
            }
        }

        return _roots.Count > 0;
    }

    // Each root against its point by its alignment, at the point's depth - one not facing the camera turned there as it
    // stands in the world - and drawn in order: those seen through walls first, so a nearer one behind a wall still covers
    // them where it shows; then the farthest first, so a nearer one covers it, as the depth is not written. One whose
    // entity is covered is hidden, and those stacked under another.
    private void Stand(float scale, Camera camera)
    {
        _shownRoots.Clear();
        _hiddenRoots.Clear();
        var view = camera.ViewMatrix;
        var projection = _overlay.GetProjectionMatrix();
        foreach (var point in _points)
        {
            var root = point.Root;
            if (!ReferenceEquals(root.VisualParent, _overlay))
            {
                continue;
            }

            if (root.IsCovered && _options.HidesCovered)
            {
                _hiddenRoots.Add(root);
                continue;
            }

            if (root.IsWorldScreen)
            {
                if (WorldPlace(root, camera, projection, out var screenDepth) is { } inWorld)
                {
                    root.StandInWorld(inWorld);
                    _shownRoots.Add(new ShownRoot(root, root.ShowsThroughWalls, screenDepth,
                        root.TransformBoundsToVisual(_overlay), _shownRoots.Count));
                }
                else
                {
                    _hiddenRoots.Add(root);
                }

                continue;
            }

            if (point.Pixel is not { } pixel)
            {
                _hiddenRoots.Add(root);
                continue;
            }

            // The root itself, its margin apart: that only moves it off its point, and is no part of what stands there.
            var size = root.Bounds.Size;
            var margin = root.EffectiveMargin;
            var place = ScreenPlacement.Against(pixel,
                new SizeF((float)size.Width * scale, (float)size.Height * scale), root.HorizontalAlignment,
                root.VerticalAlignment, new Thickness(margin.Left * scale, margin.Top * scale, margin.Right * scale,
                    margin.Bottom * scale)).InPoints(scale);
            // Short of the nearest the projection keeps: what a tree draws a little in front of itself - its text - is not
            // clipped.
            var depth = MathF.Min(point.Depth, NearestDepth);
            var turn = root.FacesCamera
                ? Matrix4x4<double>.Identity
                : Turn(root, view, place.Anchor, DepthPerPoint(point.DepthPerPixel, scale, projection), camera);
            // Its entity scaled to nothing has no turn to give it: hidden, as a screen of the world is.
            if (turn is not { } standing)
            {
                _hiddenRoots.Add(root);
                continue;
            }

            root.StandAt(place.Bounds.X, place.Bounds.Y, MoveInDepthTo(depth, projection), standing);
            _shownRoots.Add(new ShownRoot(root, root.ShowsThroughWalls, point.Depth,
                new Rect(place.Bounds.X, place.Bounds.Y, size.Width - root.StackMarkWidth, size.Height),
                _shownRoots.Count));
        }

        // Told after this frame's layout: what the stacks say of themselves shows in the next one.
        if (_stacks.Gather(_shownRoots, _hiddenRoots, _options.Stacks))
        {
            _frames?.Invalidate(Window);
        }

        foreach (var root in _hiddenRoots)
        {
            root.Visibility = Visibility.Hidden;
        }

        var byDistance = _options.SortsByDistance;
        _shownRoots.Sort((one, other) => ShownRoot.Compare(one, other, byDistance));
        for (var rank = 0; rank < _shownRoots.Count; rank++)
        {
            _shownRoots[rank].Root.Visibility = Visibility.Visible;
            _shownRoots[rank].Root.ZIndex = rank;
        }
    }

    // A screen of the world's place: a point of its canvas, in points, from its alignment's point at its entity, stretched
    // to its size in meters, laid in the screen's plane when it faces the camera or else turned by its own Rotation in its
    // entity's axes and then with its entity, moved to its entity against the camera,
    // through the scene's camera and back out of the overlay's projection - drawn as the scene is, in perspective and at
    // its depth. Null when the camera sees none of it, or it is farther than it is shown.
    internal static Matrix4x4<double>? WorldPlace(UIRoot3D root, Camera camera, Matrix4x4F overlayProjection,
        out float depth)
    {
        depth = 0;
        var canvas = root.Bounds.Size;
        var margin = root.EffectiveMargin;
        var size = root.WorldSize;
        if (canvas.Width <= 0 || canvas.Height <= 0 || root.Anchor is not { } owner)
        {
            return null;
        }

        var at = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
        if (root.FarthestDistance > 0 && at.Length() > root.FarthestDistance)
        {
            return null;
        }

        var pivot = new Vector2<double>(Along(root.HorizontalAlignment, canvas.Width, margin),
            AlongDown(root.VerticalAlignment, canvas.Height, margin));
        // Facing the camera, its canvas lies in the screen's plane, as near or far as its entity; else turned as it stands.
        Matrix4x4<double> turn;
        if (root.FacesCamera)
        {
            turn = FacingCamera(camera);
        }
        else if (TurnInWorld(root, camera) is { } inWorld)
        {
            turn = inWorld;
        }
        else
        {
            return null;
        }

        var metersPerPoint = size.X / canvas.Width;
        var tall = size.Y > 0 ? size.Y / canvas.Height : metersPerPoint;
        var toWorld = Matrix4x4.CreateTranslation<double>(-pivot.X, -pivot.Y, 0) *
                      Matrix4x4.CreateScale<double>(metersPerPoint, tall, metersPerPoint) * turn *
                      Matrix4x4.CreateTranslation<double>(at.X, at.Y, at.Z);
        var toClip = toWorld * camera.ViewProjectionMatrix.As<double>();
        if (NearestSeen(toClip, canvas) is not { } nearest)
        {
            return null;
        }

        depth = (float)(nearest.Z / nearest.W);
        if (root.ShowsThroughWalls)
        {
            // Seen through walls, all of it at the nearest depth the projection keeps, as a plate seen through them.
            toClip.M13 = NearestDepth * toClip.M14;
            toClip.M23 = NearestDepth * toClip.M24;
            toClip.M33 = NearestDepth * toClip.M34;
            toClip.M43 = NearestDepth * toClip.M44;
            depth = NearestDepth;
        }

        // Scaled to a divisor of one at its corner nearest the eye - the same place, a homogeneous point not minding a
        // positive factor - as a tree's transform is near its element: what is worked out from it without the divide
        // stays near right there.
        return toClip * Matrix4x4<double>.Invert(overlayProjection.As<double>()) * (1 / nearest.W);
    }

    // How a root not facing the camera is turned in the world: by its own Rotation in its entity's axes, then with its
    // entity, as worked out for the camera this frame - none for an entity scaled to nothing, which has no turn to give.
    private static Matrix4x4<double>? TurnInWorld(UIRoot3D root, CameraBase camera)
    {
        if (root.Anchor is not { } owner)
        {
            return OwnTurn(root);
        }

        return TurnOf(owner.Transform.GetWorldPose(camera).Linear) is { } entityTurn
            ? OwnTurn(root) * entityTurn : null;
    }

    // A root's own Rotation: degrees about X, Y and Z, turned about Z first, then X, then Y.
    private static Matrix4x4<double> OwnTurn(UIRoot3D root)
    {
        var degrees = root.Rotation;
        return Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromYawPitchRoll(double.DegreesToRadians(degrees.Y),
            double.DegreesToRadians(degrees.X), double.DegreesToRadians(degrees.Z)));
    }

    // The turn that lays a canvas in the screen's plane: the camera's own, its view's turn taken back - across as the
    // screen's right, down as its down.
    private static Matrix4x4<double> FacingCamera(Camera camera)
    {
        var view = camera.ViewMatrix.As<double>();
        return new Matrix4x4<double>(view.M11, view.M21, view.M31, 0, view.M12, view.M22, view.M32, 0,
            view.M13, view.M23, view.M33, 0, 0, 0, 0, 1);
    }

    // An entity's turn alone, its scale taken out - a root is as big as it says: its axes made square to each other and
    // turned the way a turn is, a mirrored or sheared entity giving the turn nearest it, not its mirror. Null for an
    // entity scaled to nothing along an axis, which has no turn to give.
    private static Matrix4x4<double>? TurnOf(Matrix4x4<double> world)
    {
        var acrossAxis = new Vector3<double>(world.M11, world.M12, world.M13);
        var downAxis = new Vector3<double>(world.M21, world.M22, world.M23);
        var depthAxis = new Vector3<double>(world.M31, world.M32, world.M33);
        if (!(acrossAxis.Length() > 0) || !(downAxis.Length() > 0) || !(depthAxis.Length() > 0))
        {
            return null;
        }

        var across = Vector3.Normalize(acrossAxis);
        var squareDown = downAxis - across * Vector3<double>.Dot(downAxis, across);
        if (!(squareDown.Length() > 0))
        {
            return null;
        }

        var down = Vector3.Normalize(squareDown);
        var inDepth = Vector3<double>.Cross(across, down);
        return new Matrix4x4<double>(across.X, across.Y, across.Z, 0, down.X, down.Y, down.Z, 0,
            inDepth.X, inDepth.Y, inDepth.Z, 0, 0, 0, 0, 1);
    }

    // The canvas's corner nearest the eye, in clip space, when the camera sees any of the canvas: not all its corners
    // behind the eye, nor all past one edge of the view. Null when it sees none.
    private static Vector4<double>? NearestSeen(Matrix4x4<double> toClip, Size<double> canvas)
    {
        Span<Vector4<double>> corners = stackalloc Vector4<double>[4];
        corners[0] = Vector4.Transform(new Vector4<double>(0, 0, 0, 1), toClip);
        corners[1] = Vector4.Transform(new Vector4<double>(canvas.Width, 0, 0, 1), toClip);
        corners[2] = Vector4.Transform(new Vector4<double>(0, canvas.Height, 0, 1), toClip);
        corners[3] = Vector4.Transform(new Vector4<double>(canvas.Width, canvas.Height, 0, 1), toClip);
        bool behind = true, left = true, right = true, above = true, below = true;
        var nearest = corners[0];
        foreach (var corner in corners)
        {
            behind &= corner.W <= 0;
            left &= corner.X < -corner.W;
            right &= corner.X > corner.W;
            above &= corner.Y < -corner.W;
            below &= corner.Y > corner.W;
            if (corner.W > 0 && (nearest.W <= 0 || corner.W < nearest.W))
            {
                nearest = corner;
            }
        }

        return behind || left || right || above || below || !double.IsFinite(nearest.W) ? null : nearest;
    }

    // Where along its width the alignment puts the point it stands at, its margin keeping it off the point.
    private static double Along(HorizontalAlignment alignment, double width, Thickness margin) => alignment switch
    {
        HorizontalAlignment.Left => width + margin.Right,
        HorizontalAlignment.Right => -margin.Left,
        _ => (width - margin.Left + margin.Right) / 2
    };

    // Where down its height the alignment puts the point it stands at: stretched, its bottom, standing above the point as
    // a plate does (ScreenPlacement.Against).
    private static double AlongDown(VerticalAlignment alignment, double height, Thickness margin) => alignment switch
    {
        VerticalAlignment.Bottom => -margin.Top,
        VerticalAlignment.Center => (height - margin.Top + margin.Bottom) / 2,
        _ => height + margin.Bottom
    };

    /// <summary>The nearest depth a plate stands at in the overlay's <paramref name="projection"/>.</summary>
    internal static double NearestDepthIn(Matrix4x4F projection) => MoveInDepthTo(NearestDepth, projection);

    // The move in depth that lands on a depth: the projection gives a point z * M33 + M43.
    private static double MoveInDepthTo(float depth, Matrix4x4F projection) =>
        (depth - projection.M43) / projection.M33;

    // How far in the projection's depth a point reaching back moves, the scene's depth changing as given for each pixel.
    private static float DepthPerPoint(float depthPerPixel, float scale, Matrix4x4F projection) =>
        depthPerPixel * scale / projection.M33;

    // A root turned as it stands in the world, seen by the camera: around the point it stands against (in its own points),
    // its depth stretched so each point it reaches back moves it in depth as far as the scene's depth moves there. The
    // camera's view keeps its axes as the screen's - X right, Y down - so the turn needs no other change.
    internal static Matrix4x4<double>? Turn(UIRoot3D root, Matrix4x4F view, Vector2F pivot, float depthPerPoint,
        CameraBase camera = null)
    {
        if (TurnInWorld(root, camera) is not { } inWorld)
        {
            return null;
        }

        // Its depth not followed - seen through walls, or none to follow - it reaches back next to nothing in depth: not
        // flattened, which would leave its place a matrix nothing can turn back, nor reaching past the projection's range.
        if (depthPerPoint == 0)
        {
            depthPerPoint = UnfollowedDepthPerPoint;
        }

        var seen = view.As<double>();
        seen.M41 = 0;
        seen.M42 = 0;
        seen.M43 = 0;
        return Matrix4x4.CreateTranslation<double>(-pivot.X, -pivot.Y, 0) * inWorld *
               seen * Matrix4x4.CreateScale<double>(1, 1, depthPerPoint) *
               Matrix4x4.CreateTranslation<double>(pivot.X, pivot.Y, 0);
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
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        var depthCompare = device.DepthCompareFunction;
        var blend = device.ColorBlendEnabled;
        var blendEquation = device.ColorBlendEquation;
        var colorWrite = device.ColorComponentFlags;
        var topology = device.PrimitiveTopology;
        var restart = device.PrimitiveRestartEnable;
        try
        {
            // For the draws that set no depth state of their own.
            DepthTesting.Apply(device, UIDepthTest.Scene);
            drawing.Render(device, scissor);
            // Over the plates, each in its plate's plane.
            if (_drawsPopups && _popupDrawing is { } popups)
            {
                popups.Render(device, scissor);
            }
        }
        finally
        {
            device.SetScissors(scissor);
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
            device.DepthCompareFunction = depthCompare;
            device.ColorBlendEnabled = blend;
            device.ColorBlendEquation = blendEquation;
            device.ColorComponentFlags = colorWrite;
            device.PrimitiveTopology = topology;
            device.PrimitiveRestartEnable = restart;
        }
    }
}
