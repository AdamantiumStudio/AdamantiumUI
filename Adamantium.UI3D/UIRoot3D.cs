using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>The root of ordinary 2D controls shown in the scene over an entity: a component of the entity showing its
/// content - controls, or a view model drawn by its template - laid out flat, as in a window. Written in markup as a view
/// is, a file of its own: <see cref="Target"/> or <see cref="TargetId"/> names the entity it goes on, and the universe's
/// UI service puts one on each such entity the world has. Only the root stands in the scene: against its entity's point
/// moved by its <see cref="Offset"/>. Styled by the theme of the universe's instance of the UI, and sized to what it
/// shows.</summary>
public class UIRoot3D : View, IComponent, IEntityOwner
{
    public static readonly AdamantiumProperty OffsetProperty = AdamantiumProperty.Register(nameof(Offset),
        typeof(Vector3F), typeof(UIRoot3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty FacesCameraProperty = AdamantiumProperty.Register(nameof(FacesCamera),
        typeof(bool), typeof(UIRoot3D), new PropertyMetadata(true));

    public static readonly AdamantiumProperty RotationProperty = AdamantiumProperty.Register(nameof(Rotation),
        typeof(Vector3F), typeof(UIRoot3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty ShowsThroughWallsProperty = AdamantiumProperty.Register(
        nameof(ShowsThroughWalls), typeof(bool), typeof(UIRoot3D), new PropertyMetadata(false));

    public static readonly AdamantiumProperty FarthestDistanceProperty = AdamantiumProperty.Register(
        nameof(FarthestDistance), typeof(float), typeof(UIRoot3D), new PropertyMetadata(0f));

    public static readonly AdamantiumProperty TargetProperty = AdamantiumProperty.Register(nameof(Target), typeof(string),
        typeof(UIRoot3D), new PropertyMetadata(null));

    public static readonly AdamantiumProperty TargetIdProperty = AdamantiumProperty.Register(nameof(TargetId),
        typeof(UInt128), typeof(UIRoot3D), new PropertyMetadata(UInt128.Zero));

    public static readonly AdamantiumProperty ComponentProperty = AdamantiumProperty.Register(nameof(Component), typeof(Type),
        typeof(UIRoot3D), new PropertyMetadata(null, OnComponentChanged));

    private Entity _owner;

    /// <summary>The type of its entity's component its controls are bound to (<see cref="UniverseBinding"/>), as a
    /// DataContext is: a binding naming another component of its own takes that one instead; none, and they are bound to
    /// the entity. A plate of the world's code naming no entity (<see cref="Target"/>, <see cref="TargetId"/>) goes on
    /// every entity with that component.</summary>
    [ClassValue]
    public Type Component
    {
        get => GetValue<Type>(ComponentProperty);
        set => SetValue(ComponentProperty, value);
    }

    /// <summary>The name of the entities it goes on: one on each entity of that name, and on each entity of the group of
    /// that name (<see cref="EntityManager.GetGroup"/>).</summary>
    [ClassValue]
    public string Target
    {
        get => GetValue<string>(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <summary>The <see cref="Entity.Uid"/> of the one entity it goes on; zero for none.</summary>
    [ClassValue]
    public UInt128 TargetId
    {
        get => GetValue<UInt128>(TargetIdProperty);
        set => SetValue(TargetIdProperty, value);
    }

    /// <summary>How far from its entity the root stands, in meters of the world, along the world's axes: hidden by what is
    /// nearer than that point, the entity's own mesh too - lift it clear of it, up is -Y.</summary>
    public Vector3F Offset
    {
        get => GetValue<Vector3F>(OffsetProperty);
        set => SetValue(OffsetProperty, value);
    }

    /// <summary>Whether it faces the camera whichever way the camera looks; turned as <see cref="Rotation"/> says when
    /// not. Either way it is as big on the screen near and far.</summary>
    public bool FacesCamera
    {
        get => GetValue<bool>(FacesCameraProperty);
        set => SetValue(FacesCameraProperty, value);
    }

    /// <summary>How it is turned in the world when it does not face the camera (<see cref="FacesCamera"/>): degrees
    /// around the world's X, Y and Z axes, turned around Z first, then X, then Y. Not turned, it is read by a camera
    /// looking along the world's Z axis, its top towards up (-Y).</summary>
    public Vector3F Rotation
    {
        get => GetValue<Vector3F>(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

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

    /// <summary>The type of the component its controls are bound to changed (<see cref="Component"/>).</summary>
    public event EventHandler ComponentChanged;

    private static void OnComponentChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs change) =>
        ((UIRoot3D)component).ComponentChanged?.Invoke(component, EventArgs.Empty);

    /// <summary>Where it stands on the screen - its corner, in points - and how deep, in the scene's depth as the scene's
    /// controls are drawn: set every frame by the processor. Moving it rewrites one matrix: its tree is drawn in its own
    /// space.</summary>
    internal Transform3D Place { get; }

    public UIRoot3D()
    {
        Place = new Transform3D();
        RenderTransform = Place;
        IsRenderMotionNode = true;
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

        Place.TranslateX = x;
        Place.TranslateY = y;
        Place.TranslateZ = depth;
    }
}
