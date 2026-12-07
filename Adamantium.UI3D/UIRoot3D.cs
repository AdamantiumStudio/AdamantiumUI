using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>The root of ordinary 2D controls shown in the scene over an entity: a component of the entity holding one
/// tree of controls - a <c>Border</c>, a <c>StackPanel</c>, a <c>TextBlock</c> - laid out flat, as in a window. Only the
/// root stands in the scene: against its entity's point moved by its <see cref="Offset"/>; the controls inside have no
/// place of their own in it. The tree is styled by the current application's theme, or by the one
/// <c>ThemeContext.Theme</c> sets on the root, and sized to what it holds.</summary>
public sealed class UIRoot3D : Decorator, IRootVisualComponent, IComponent, IEntityOwner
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

    /// <summary>Lays its tree out: the styles and templates it has yet to take, then a measure without bounds - it is as
    /// big as what it holds - and an arrange at that size. On the thread the scene's controls live on.</summary>
    public void UpdateLayout()
    {
        LayoutManager.GetOrCreate(this).ExecuteLayoutPass();
        Measure(Size<double>.Infinity);
        Arrange(new Rect(DesiredSize));
    }

    // Sized to what it holds: no client size to measure it to.
    public double ClientWidth { get; set; } = double.NaN;

    public double ClientHeight { get; set; } = double.NaN;

    public double Left { get; set; }

    public double Top { get; set; }

    public string Title { get; set; }

    public PixelPoint Position { get; set; }

    public IUIContext UIContext => UIAppContext.Current?.UIContext;

    public void AttachContextAndInitialize(IUIContext context)
    {
    }

    // No window of the system: its own points are the scene's pixels as the processor places them.
    public Vector2<double> PointToClient(PixelPoint point) => new(point.X, point.Y);

    public PixelPoint PointToScreen(Vector2<double> point) => new(point.X, point.Y);
}
