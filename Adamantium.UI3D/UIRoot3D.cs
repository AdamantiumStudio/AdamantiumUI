using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI3D;

/// <summary>The root of ordinary 2D controls shown in the scene over an entity: a component of the entity holding one
/// tree of controls - a <c>Border</c>, a <c>StackPanel</c>, a <c>TextBlock</c> - laid out flat, as in a window. Only the
/// root stands in the scene: against its entity's point moved by its <see cref="Offset"/>; the controls inside have no
/// place of their own in it. The tree is styled by the current application's theme, or by the one
/// <c>ThemeContext.Theme</c> sets on the root, and sized to what it holds.</summary>
public sealed class UIRoot3D : Decorator, IComponent, IEntityOwner
{
    public static readonly AdamantiumProperty OffsetProperty = AdamantiumProperty.Register(nameof(Offset),
        typeof(Vector3F), typeof(UIRoot3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty ShowsThroughWallsProperty = AdamantiumProperty.Register(
        nameof(ShowsThroughWalls), typeof(bool), typeof(UIRoot3D), new PropertyMetadata(false));

    public static readonly AdamantiumProperty FarthestDistanceProperty = AdamantiumProperty.Register(
        nameof(FarthestDistance), typeof(float), typeof(UIRoot3D), new PropertyMetadata(0f));

    private Entity _owner;

    /// <summary>How far from its entity the root stands, in meters of the world, along the world's axes: hidden by what is
    /// nearer than that point, the entity's own mesh too - lift it clear of it, up is -Y.</summary>
    public Vector3F Offset
    {
        get => GetValue<Vector3F>(OffsetProperty);
        set => SetValue(OffsetProperty, value);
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
    /// <paramref name="depth"/>.</summary>
    internal void StandAt(double x, double y, double depth)
    {
        Place.TranslateX = x;
        Place.TranslateY = y;
        Place.TranslateZ = depth;
    }
}
