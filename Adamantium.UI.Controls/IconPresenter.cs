using Adamantium.Core.TypeParsing;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Shapes;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.RoutedEvents;
using Path = Adamantium.UI.Controls.Shapes.Path;

namespace Adamantium.UI.Controls;

/// <summary>Draws an icon of either kind: path data - a <see cref="Geometry"/>, or its text - stroked with
/// <see cref="Stroke"/>, or an <see cref="ImageSource"/> such as a <c>DrawingImage</c>, which carries its own colors
/// except where it says <c>CurrentColor</c> - that is the presenter's Foreground.</summary>
public class IconPresenter : Decorator
{
    /// <summary>The icon: path data or a picture.</summary>
    public static readonly AdamantiumProperty IconProperty = AdamantiumProperty.Register(nameof(Icon),
        typeof(object), typeof(IconPresenter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, IconChanged));

    /// <summary>The color path data is stroked in; null, the default, for the Foreground. A picture keeps its own.</summary>
    public static readonly AdamantiumProperty StrokeProperty = AdamantiumProperty.Register(nameof(Stroke),
        typeof(Brush), typeof(IconPresenter), new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, StrokeChanged));

    /// <summary>The width of the stroke path data is drawn with, in the path's own units.</summary>
    public static readonly AdamantiumProperty StrokeThicknessProperty = AdamantiumProperty.Register(nameof(StrokeThickness),
        typeof(double), typeof(IconPresenter), new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsRender));

    /// <summary>The side of the square path data was drawn on, 24 for most sets of icons: from it the icon and its stroke
    /// are scaled to the presenter's size, as a picture is. NaN, the default, draws path data in its own units.</summary>
    public static readonly AdamantiumProperty PathSizeProperty = AdamantiumProperty.Register(nameof(PathSize),
        typeof(double), typeof(IconPresenter),
        new PropertyMetadata(double.NaN, PropertyMetadataOptions.AffectsMeasure, IconChanged));

    private Path _path;

    public object Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Brush Stroke
    {
        get => GetValue<Brush>(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue<double>(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double PathSize
    {
        get => GetValue<double>(PathSizeProperty);
        set => SetValue(PathSizeProperty, value);
    }

    private static void IconChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is IconPresenter presenter)
        {
            presenter._path = null;
            presenter.Child = presenter.Draw(presenter.Icon);
        }
    }

    private static void StrokeChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        (component as IconPresenter)?.BindStroke();
    }

    private void BindStroke() => _path?.SetBinding(nameof(Path.Stroke),
        new Binding(Stroke == null ? nameof(Foreground) : nameof(Stroke)) { Source = this });

    private IMeasurableComponent Draw(object icon)
    {
        switch (icon)
        {
            case ImageSource picture:
                return new Image { Source = picture };
            case Geometry geometry:
                return Outline(geometry);
            case string { Length: > 0 } text:
                return Outline(TypeParser.Parse<Geometry>(text));
            default:
                return null;
        }
    }

    private IMeasurableComponent Outline(Geometry geometry)
    {
        _path = new Path
        {
            Data = geometry,
            Fill = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        BindStroke();
        _path.SetBinding(nameof(Path.StrokeThickness), new Binding(nameof(StrokeThickness)) { Source = this });
        if (!(PathSize > 0))
        {
            return _path;
        }

        _path.Width = PathSize;
        _path.Height = PathSize;
        return new Viewbox { Child = _path };
    }
}
