using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>The layer a node's template stands its row sockets with (<see cref="CanvasNode.RowPins"/>): each drawn by
/// <see cref="SocketTemplate"/>, on the node's edge - an input on the left, an output on the right - level with the
/// middle of the content row it belongs to. Laid over the node's rows, as wide as they are; takes no room of its own and
/// no press - only its sockets are hit.</summary>
public class CanvasNodeRowSocketPanel : Panel
{
    private ObservableCollection<CanvasNodePin> _watched;

    /// <summary>The sockets to stand - the node's <see cref="CanvasNode.RowPins"/>.</summary>
    public static readonly AdamantiumProperty PinsProperty = AdamantiumProperty.Register(nameof(Pins),
        typeof(ObservableCollection<CanvasNodePin>), typeof(CanvasNodeRowSocketPanel),
        new PropertyMetadata(null, OnPinsChanged));

    /// <summary>What a socket is drawn as; its data is the <see cref="CanvasNodePin"/>.</summary>
    public static readonly AdamantiumProperty SocketTemplateProperty = AdamantiumProperty.Register(
        nameof(SocketTemplate), typeof(DataTemplate), typeof(CanvasNodeRowSocketPanel),
        new PropertyMetadata(null, OnPinsChanged));

    public ObservableCollection<CanvasNodePin> Pins
    {
        get => GetValue<ObservableCollection<CanvasNodePin>>(PinsProperty);
        set => SetValue(PinsProperty, value);
    }

    public DataTemplate SocketTemplate
    {
        get => GetValue<DataTemplate>(SocketTemplateProperty);
        set => SetValue(SocketTemplateProperty, value);
    }

    // Laid over the whole node: never hit itself, or it takes every press meant for the rows under it - the socket
    // grips among them. An items control here would be hit the same way, which is why the panel makes its own.
    public override bool HitTestCore(Vector2<double> localPoint) => false;

    private static void OnPinsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not CanvasNodeRowSocketPanel panel) return;

        panel.Watch(panel.IsAttachedToVisualTree ? panel.Pins : null);
        panel.Refill();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        Watch(Pins);
        Refill();
    }

    // Off the tree - a template swapped away - it lets go of the node's list, which outlives it.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);

        base.OnDetachedFromVisualTree(e);
    }

    private void Watch(ObservableCollection<CanvasNodePin> pins)
    {
        if (ReferenceEquals(_watched, pins)) return;

        if (_watched != null) _watched.CollectionChanged -= OnPinListChanged;

        _watched = pins;

        if (_watched != null) _watched.CollectionChanged += OnPinListChanged;
    }

    private void OnPinListChanged(object sender, NotifyCollectionChangedEventArgs e) => Refill();

    // A handful of sockets at most: made again whole.
    private void Refill()
    {
        Children.Clear();

        if (Pins == null || SocketTemplate == null) return;

        foreach (var pin in Pins)
        {
            Children.Add(new ContentPresenter { Content = pin, ContentTemplate = SocketTemplate });
        }
    }

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var any = new Size<double>(double.PositiveInfinity, double.PositiveInfinity);

        foreach (var child in Children) child.Measure(any);

        return new Size<double>();
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        var node = Node();

        foreach (var child in Children)
        {
            var size = child.DesiredSize;

            if (child is not ContentPresenter { Content: CanvasNodePin pin } || node?.RowOf(pin) is not { } row ||
                row.RenderSize.Height <= 0)
            {
                // A socket whose row is not laid out yet stands nowhere it could be aimed at.
                child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }

            var middle = row.TranslatePoint(new Vector2<double>(0, row.RenderSize.Height / 2), this);
            var x = pin.IsInput ? 0 : finalSize.Width;

            child.Arrange(new Rect(x - size.Width / 2, middle.Y - size.Height / 2, size.Width, size.Height));
        }

        return finalSize;
    }

    private CanvasNode Node()
    {
        for (var at = VisualParent; at != null; at = at.VisualParent)
        {
            if (at is CanvasNode node) return node;
        }

        return null;
    }
}
