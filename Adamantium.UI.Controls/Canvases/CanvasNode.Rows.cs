using System.Collections.Generic;
using System.Collections.ObjectModel;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

// SOCKETS ON CONTENT ROWS: a row of the node's content marked with the name of a socket has that socket standing on
// the node's edge against it - a knob for a frequency with the frequency's input beside it - instead of in the column.
public partial class CanvasNode
{
    private readonly ObservableCollection<CanvasNodePin> _rowPins = new();
    private readonly Dictionary<CanvasNodePin, IUIComponent> _rowOf = new();
    private readonly Dictionary<CanvasNodePin, IUIComponent> _found = new();
    private readonly Stack<IUIComponent> _walk = new();

    /// <summary>Put on a row of the node's content: the INPUT socket of that name stands on the node's left edge
    /// against the row rather than in the column. Null, the default, marks nothing.</summary>
    public static readonly AdamantiumProperty InputSocketProperty = AdamantiumProperty.RegisterAttached("InputSocket",
        typeof(String), typeof(AdamantiumComponent), new PropertyMetadata(null, OnRowMarkChanged));

    /// <summary>...and the OUTPUT socket of that name on the right edge.</summary>
    public static readonly AdamantiumProperty OutputSocketProperty = AdamantiumProperty.RegisterAttached("OutputSocket",
        typeof(String), typeof(AdamantiumComponent), new PropertyMetadata(null, OnRowMarkChanged));

    /// <summary>The sockets standing against content rows, inputs first. What a template stands them on the edges
    /// with - see <see cref="CanvasNodeRowSocketPanel"/>.</summary>
    public static readonly AdamantiumProperty RowPinsProperty = AdamantiumProperty.Register(nameof(RowPins),
        typeof(ObservableCollection<CanvasNodePin>), typeof(CanvasNode),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure));

    public static void SetInputSocket(AdamantiumComponent element, String value) =>
        element?.SetValue(InputSocketProperty, value);

    public static String GetInputSocket(AdamantiumComponent element) => element?.GetValue<String>(InputSocketProperty);

    public static void SetOutputSocket(AdamantiumComponent element, String value) =>
        element?.SetValue(OutputSocketProperty, value);

    public static String GetOutputSocket(AdamantiumComponent element) => element?.GetValue<String>(OutputSocketProperty);

    /// <summary>The sockets standing against content rows.</summary>
    public ObservableCollection<CanvasNodePin> RowPins => _rowPins;

    /// <summary>The content row a socket stands against, or null for one in its column.</summary>
    public IUIComponent RowOf(CanvasNodePin pin) => pin != null && _rowOf.TryGetValue(pin, out var row) ? row : null;

    // The marks are found once the content is MEASURED - that is when its template has made the rows - and a socket
    // that moved to a row or back changes what the columns hold, so they are measured again in the same pass.
    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        var size = base.MeasureOverride(availableSize);

        return FindRows() ? base.MeasureOverride(availableSize) : size;
    }

    // Which sockets the content's rows are marked with. True when that is not what it was.
    private bool FindRows()
    {
        _found.Clear();
        _walk.Clear();

        if (_content != null) _walk.Push(_content);

        while (_walk.Count > 0)
        {
            var at = _walk.Pop();

            if (at.Visibility != Visibility.Visible) continue;

            if (at is AdamantiumComponent marked)
            {
                Mark(_inputs, GetInputSocket(marked), at);
                Mark(_outputs, GetOutputSocket(marked), at);
            }

            foreach (var child in at.VisualChildren)
            {
                if (child is IUIComponent visual) _walk.Push(visual);
            }
        }

        if (Same()) return false;

        _rowOf.Clear();
        _rowPins.Clear();

        foreach (var (pin, row) in _found) _rowOf[pin] = row;

        Stand(_inputs);
        Stand(_outputs);

        return true;
    }

    private void Mark(ObservableCollection<CanvasNodePin> pins, string name, IUIComponent row)
    {
        if (string.IsNullOrEmpty(name)) return;

        foreach (var pin in pins)
        {
            if (pin.Name != name || _found.ContainsKey(pin)) continue;

            _found[pin] = row;
            return;
        }
    }

    private bool Same()
    {
        if (_found.Count != _rowOf.Count) return false;

        foreach (var (pin, row) in _found)
        {
            if (!_rowOf.TryGetValue(pin, out var was) || !ReferenceEquals(was, row)) return false;
        }

        // A pin taken off the node since keeps no row.
        foreach (var pin in _rowPins)
        {
            if (!_found.ContainsKey(pin)) return false;
        }

        return true;
    }

    private void Stand(ObservableCollection<CanvasNodePin> pins)
    {
        foreach (var pin in pins)
        {
            var on = _rowOf.ContainsKey(pin);

            if (pin.IsOnRow != on) pin.IsOnRow = on;
            if (on) _rowPins.Add(pin);
        }
    }

    // A mark changed on a row already standing in a node: that node looks again. One not in a node yet is found when
    // the node is next measured.
    private static void OnRowMarkChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        for (var at = component as IUIComponent; at != null; at = at.VisualParent)
        {
            if (at is not CanvasNode node) continue;

            node.InvalidateMeasure();
            return;
        }
    }

    // A socket renamed may now be the one a row is marked with, or no longer be.
    private void Watch(CanvasNodePin pin) => pin.PropertyChanged += OnPinChanged;

    private void Unwatch(CanvasNodePin pin)
    {
        pin.PropertyChanged -= OnPinChanged;

        if (pin.IsOnRow) InvalidateMeasure();
    }

    private void OnPinChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == CanvasNodePin.NameProperty) InvalidateMeasure();
    }
}
