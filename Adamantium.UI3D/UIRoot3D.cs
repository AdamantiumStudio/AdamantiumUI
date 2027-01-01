using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Adorners;
using Adamantium.UI.Core.Markup.HotReload;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>The root of ordinary 2D controls shown in the scene over an entity: a component of the entity showing its
/// content - controls, or a view model drawn by its template - laid out flat, as in a window. Written in markup as a view
/// is, a file of its own; the world's code maps it to the entities it goes on (<see cref="UIRoot3DMap"/>), and the
/// universe's UI service puts one on each such entity the world has. Only the root stands in the scene: against its entity's point
/// moved by its <see cref="Offset"/>. Styled by the theme of the universe's instance of the UI, and sized to what it
/// shows.</summary>
public class UIRoot3D : View, IComponent, IEntityOwner, IPopupHost, IAdornerHost, IMarkupEdited
{
    public static readonly AdamantiumProperty OffsetProperty = AdamantiumProperty.Register(nameof(Offset),
        typeof(Vector3F), typeof(UIRoot3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty FacesCameraProperty = AdamantiumProperty.Register(nameof(FacesCamera),
        typeof(bool), typeof(UIRoot3D), new PropertyMetadata(true));

    public static readonly AdamantiumProperty RotationProperty = AdamantiumProperty.Register(nameof(Rotation),
        typeof(Vector3F), typeof(UIRoot3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty WorldSizeProperty = AdamantiumProperty.Register(nameof(WorldSize),
        typeof(Vector2F), typeof(UIRoot3D), new PropertyMetadata(Vector2F.Zero));

    public static readonly AdamantiumProperty ShowsThroughWallsProperty = AdamantiumProperty.Register(
        nameof(ShowsThroughWalls), typeof(bool), typeof(UIRoot3D), new PropertyMetadata(false));

    public static readonly AdamantiumProperty FarthestDistanceProperty = AdamantiumProperty.Register(
        nameof(FarthestDistance), typeof(float), typeof(UIRoot3D), new PropertyMetadata(0f));

    public static readonly AdamantiumProperty ComponentProperty = AdamantiumProperty.Register(nameof(Component), typeof(Type),
        typeof(UIRoot3D), new PropertyMetadata(null, OnComponentChanged));

    public static readonly AdamantiumProperty KindProperty = AdamantiumProperty.Register(nameof(Kind), typeof(string),
        typeof(UIRoot3D), new PropertyMetadata(null));

    public static readonly AdamantiumProperty CameraDistanceProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(CameraDistance), typeof(double), typeof(UIRoot3D), new PropertyMetadata(0d));

    public static readonly AdamantiumProperty PointsPerMeterProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(PointsPerMeter), typeof(double), typeof(UIRoot3D), new PropertyMetadata(0d));

    public static readonly AdamantiumProperty CanStackProperty = AdamantiumProperty.Register(nameof(CanStack),
        typeof(bool), typeof(UIRoot3D), new PropertyMetadata(false));

    public static readonly AdamantiumProperty StackedRootsProperty = AdamantiumProperty.RegisterReadOnly(
        nameof(StackedRoots), typeof(IReadOnlyList<UIRoot3D>), typeof(UIRoot3D),
        new PropertyMetadata(Array.Empty<UIRoot3D>()));

    private Entity _owner;
    private Entity _anchor;
    // What its markup set and its place carries: an edit of the markup is applied over them.
    private Vector3F _givenOffset;
    private Vector3F _givenRotation;

    /// <summary>The type of its entity's component its controls are bound to (<see cref="UniverseBinding"/>), as a
    /// DataContext is: a binding naming another component of its own takes that one instead; none, and they are bound to
    /// the entity.</summary>
    public Type Component
    {
        get => GetValue<Type>(ComponentProperty);
        set => SetValue(ComponentProperty, value);
    }

    /// <summary>How far from its entity the root stands, in meters of the world, along the world's axes: hidden by what is
    /// nearer than that point, the entity's own mesh too - lift it clear of it, up is -Y.</summary>
    public Vector3F Offset
    {
        get => GetValue<Vector3F>(OffsetProperty);
        set => SetValue(OffsetProperty, value);
    }

    /// <summary>Whether it faces the camera whichever way the camera looks: its canvas in the screen's plane. Not, it is
    /// turned as its entity is and by <see cref="Rotation"/>. How big it is is <see cref="WorldSize"/>'s: the same on the
    /// screen near and far, or meters of the world.</summary>
    public bool FacesCamera
    {
        get => GetValue<bool>(FacesCameraProperty);
        set => SetValue(FacesCameraProperty, value);
    }

    /// <summary>How it is turned when it does not face the camera (<see cref="FacesCamera"/>): degrees around its
    /// entity's X, Y and Z axes, turned around Z first, then X, then Y, and then with its entity. Neither turned, it is
    /// read by a camera looking along the world's Z axis, its top towards up (-Y).</summary>
    public Vector3F Rotation
    {
        get => GetValue<Vector3F>(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

    /// <summary>How big it stands in the world, in meters, width and height: a screen of the world - a console's display -
    /// seen in perspective, hidden by what stands before it, its own size in points (its controls' canvas) stretched
    /// over it. It stands at its entity's point by its alignment - stretched, above it, as a plate stands - facing the
    /// camera or turned with its entity, as <see cref="FacesCamera"/> says: facing it by default, a sign of the world
    /// turned to the player; a console's display sets <see cref="FacesCamera"/> false. A height of 0 is the width's share of its
    /// canvas, as its canvas is shaped. Zero, it is a plate as big on the screen near and far.</summary>
    public Vector2F WorldSize
    {
        get => GetValue<Vector2F>(WorldSizeProperty);
        set => SetValue(WorldSizeProperty, value);
    }

    /// <summary>Whether it is a screen of the world (<see cref="WorldSize"/>).</summary>
    public bool IsWorldScreen => WorldSize.X > 0;

    /// <summary>Whether the tree is seen through what stands between it and the camera.</summary>
    public bool ShowsThroughWalls
    {
        get => GetValue<bool>(ShowsThroughWallsProperty);
        set => SetValue(ShowsThroughWallsProperty, value);
    }

    /// <summary>The farthest from the camera the tree is shown, in meters; 0 for any distance.</summary>
    public float FarthestDistance
    {
        get => GetValue<float>(FarthestDistanceProperty);
        set => SetValue(FarthestDistanceProperty, value);
    }

    /// <summary>The kind of root it is - a label of planets, say: the roots of a kind are shown or hidden together
    /// (<see cref="UIRoot3DKinds"/>). Given by the map entry that put it on its entity, when the entry names one
    /// (<see cref="UIRoot3DMapEntry.Kind"/>). None, it is always shown.</summary>
    public string Kind
    {
        get => GetValue<string>(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>How far its entity's point is from the camera of the view showing it, in meters: followed each frame it is
    /// shown, for what it says to say it.</summary>
    public double CameraDistance
    {
        get => GetValue<double>(CameraDistanceProperty);
        internal set => SetReadOnlyValue(CameraDistanceProperty, value);
    }

    /// <summary>How many points of the view showing it a meter across the screen covers at its entity's point: how big
    /// the thing it marks looks there. Followed each frame it is shown.</summary>
    public double PointsPerMeter
    {
        get => GetValue<double>(PointsPerMeterProperty);
        internal set => SetReadOnlyValue(PointsPerMeterProperty, value);
    }

    /// <summary>Whether it gathers with the others of its type that do into a stack where they overlap on the screen:
    /// one of them is shown, for all (<see cref="StackedRoots"/>).</summary>
    public bool CanStack
    {
        get => GetValue<bool>(CanStackProperty);
        set => SetValue(CanStackProperty, value);
    }

    /// <summary>The roots stacked under it, not shown while they are; none while it stands alone.</summary>
    public IReadOnlyList<UIRoot3D> StackedRoots
    {
        get => GetValue<IReadOnlyList<UIRoot3D>>(StackedRootsProperty);
        internal set => SetReadOnlyValue(StackedRootsProperty, value);
    }

    /// <summary>Which of a stack is the one shown: the highest, of equals the nearest.</summary>
    public virtual double StackRank => 0;

    /// <summary>How much of its width, in points, says what is stacked under it - a count, say. No part of what overlaps:
    /// shown, it would gather more, and gone, let them go again. At its end, away from its point.</summary>
    public virtual double StackMarkWidth => 0;

    /// <summary>Whether what it marks is covered from the camera, as the root itself finds it: it hides then, unless
    /// the universe is told otherwise (<see cref="UIRoot3DOptions.HidesCovered"/>).</summary>
    public bool IsCovered { get; protected set; }

    /// <summary>The output showing it - one at a time, as an element stands in one tree; null while none does.</summary>
    public UniverseOutput Output { get; internal set; }

    /// <summary>The entity whose component it is.</summary>
    public Entity Owner
    {
        get => _owner;
        set
        {
            if (_owner == value)
            {
                return;
            }

            var old = _owner;
            _owner = value;
            OwnerChanged?.Invoke(this, new OwnerChangedEventArgs(old, value));
        }
    }

    public event EventHandler<OwnerChangedEventArgs> OwnerChanged;

    /// <summary>The entity it stands at, moved by <see cref="Offset"/> and turned by <see cref="Rotation"/>: its place
    /// under its entity (<see cref="ControlsPlace"/>), moved in an editor, or else its entity itself.</summary>
    public Entity Anchor => _anchor ?? _owner;

    /// <summary>Stands it at <paramref name="place"/> under its entity, which carries its <see cref="Offset"/> and
    /// <see cref="Rotation"/> from here on: put where they say when <paramref name="movesPlace"/>, else left as it stands.
    /// </summary>
    internal void StandOn(Entity place, bool movesPlace)
    {
        _anchor = place;
        _givenOffset = Offset;
        _givenRotation = Rotation;
        if (movesPlace)
        {
            MovePlace();
        }

        Offset = Vector3F.Zero;
        Rotation = Vector3F.Zero;
    }

    void IMarkupEdited.BeginMarkupEdit()
    {
        if (StandsOnPlace)
        {
            Offset = _givenOffset;
            Rotation = _givenRotation;
        }
    }

    void IMarkupEdited.EndMarkupEdit()
    {
        if (StandsOnPlace)
        {
            var isMoved = Offset != _givenOffset || Rotation != _givenRotation;
            StandOn(_anchor, isMoved && _anchor.GetComponent<ControlsPlace>() is { IsSaved: false });
        }
    }

    private bool StandsOnPlace => _anchor != null && _owner != null;

    // The offset is along the world's axes, whichever way its entity is turned and scaled.
    private void MovePlace()
    {
        var toOwn = Matrix4x4<double>.Invert(_owner.Transform.GetWorldPose().Linear);
        _anchor.Transform.Position = new WorldPosition(Vector3<double>.TransformNormal(Offset.As<double>(), toOwn));
        var degrees = Rotation;
        _anchor.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(double.DegreesToRadians(degrees.Y),
            double.DegreesToRadians(degrees.X), double.DegreesToRadians(degrees.Z));
    }

    /// <summary>The type of the component its controls are bound to changed (<see cref="Component"/>).</summary>
    public event EventHandler ComponentChanged;

    private static void OnComponentChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs change) =>
        ((UIRoot3D)component).ComponentChanged?.Invoke(component, EventArgs.Empty);

    /// <summary>Where it stands on the screen - its corner, in points - and how deep, in the scene's depth as the scene's
    /// controls are drawn: set every frame by the processor. Moving it rewrites one matrix: its tree is drawn in its own
    /// space.</summary>
    internal Transform3D Place { get; }

    /// <summary>The popups its controls open - drop-downs, menus: drawn in its plane, turned and in perspective with it,
    /// staying inside the camera's view as a window keeps them inside itself. The layer is told it is this plate's: what it
    /// hosts finds the way back out, and stands in its plane - see PopupLayer.Owner.</summary>
    public PopupLayer PopupLayer { get; }

    /// <summary>What decorates its controls - a drop's insertion line: drawn over it, in its plane, under its popups, as a
    /// window draws its own over its content.</summary>
    public AdornerLayer AdornerLayer { get; } = new();

    public UIRoot3D()
    {
        PopupLayer = new PopupLayer { Owner = this };
        Place = new Transform3D();
        RenderTransform = Place;
        IsRenderMotionNode = true;
    }

    /// <summary>Stands a screen of the world by <paramref name="place"/>: a point of its canvas to the overlay's space,
    /// through the world and the scene's camera - drawn as the scene is.</summary>
    internal void StandInWorld(Matrix4x4<double> place)
    {
        if (Place.Turn != place)
        {
            Place.Turn = place;
        }

        // Back from where the layout put its corner: off the overlay's by its margin.
        Place.TranslateX = -Bounds.X;
        Place.TranslateY = -Bounds.Y;
        Place.TranslateZ = 0;
    }

    /// <summary>Stands it with its corner at <paramref name="x"/>, <paramref name="y"/> points and at
    /// <paramref name="depth"/>, turned in depth by <paramref name="turn"/>.</summary>
    internal void StandAt(double x, double y, double depth, Matrix4x4<double> turn)
    {
        // Written only when it changes: one facing the camera keeps the identity it has, every frame.
        if (Place.Turn != turn)
        {
            Place.Turn = turn;
        }

        // Moved from where the layout put its corner: off the overlay's by its margin.
        Place.TranslateX = x - Bounds.X;
        Place.TranslateY = y - Bounds.Y;
        Place.TranslateZ = depth;
    }
}
