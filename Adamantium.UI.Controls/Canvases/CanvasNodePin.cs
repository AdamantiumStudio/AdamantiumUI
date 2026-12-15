using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Canvases;

/// <summary>One socket on a <see cref="CanvasNode"/>: its name, side, color and whether a wire is docked (drawn solid, or
/// hollow when free).</summary>
public class CanvasNodePin : AdamantiumComponent
{
    public static readonly AdamantiumProperty NameProperty = AdamantiumProperty.Register(nameof(Name),
        typeof(String), typeof(CanvasNodePin), new PropertyMetadata(String.Empty));

    public static readonly AdamantiumProperty IsInputProperty = AdamantiumProperty.Register(nameof(IsInput),
        typeof(Boolean), typeof(CanvasNodePin), new PropertyMetadata(true));

    public static readonly AdamantiumProperty ColorProperty = AdamantiumProperty.Register(nameof(Color),
        typeof(Brush), typeof(CanvasNodePin), new PropertyMetadata(null, OnLookChanged));

    /// <summary>What flows through this socket, as the application's word ("float", "image"); sockets join when their kinds
    /// agree, and empty means anything. The color is only presentation.</summary>
    public static readonly AdamantiumProperty KindProperty = AdamantiumProperty.Register(nameof(Kind),
        typeof(String), typeof(CanvasNodePin), new PropertyMetadata(String.Empty));

    public static readonly AdamantiumProperty IsConnectedProperty = AdamantiumProperty.Register(nameof(IsConnected),
        typeof(Boolean), typeof(CanvasNodePin), new PropertyMetadata(false, OnLookChanged));

    /// <summary>HOW MANY wires may sit on it, and <c>0</c> for as many as anybody brings. One is what an input usually
    /// is; a wire dropped on a full socket displaces the oldest one there.
    /// <para>On the socket rather than ruled by the gesture, because many-to-one is a real thing a graph may mean - a
    /// flow graph's exec pins, a merge - and only the application knows which of its sockets are like that.</para>
    /// </summary>
    public static readonly AdamantiumProperty CapacityProperty = AdamantiumProperty.Register(nameof(Capacity),
        typeof(Int32), typeof(CanvasNodePin), new PropertyMetadata(1));

    public Int32 Capacity
    {
        get => GetValue<Int32>(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    /// <summary>Whether the node's problem lies at this socket - see <see cref="ICanvasSocket.IsAtFault"/>; the theme
    /// rings it.</summary>
    public static readonly AdamantiumProperty IsAtFaultProperty = AdamantiumProperty.Register(nameof(IsAtFault),
        typeof(Boolean), typeof(CanvasNodePin), new PropertyMetadata(false));

    public Boolean IsAtFault
    {
        get => GetValue<Boolean>(IsAtFaultProperty);
        set => SetValue(IsAtFaultProperty, value);
    }

    public static readonly AdamantiumProperty FillProperty = AdamantiumProperty.Register(nameof(Fill),
        typeof(Brush), typeof(CanvasNodePin), new PropertyMetadata(null));

    public static readonly AdamantiumProperty IsOnRowProperty = AdamantiumProperty.Register(nameof(IsOnRow),
        typeof(Boolean), typeof(CanvasNodePin), new PropertyMetadata(false));

    /// <summary>Whether the socket stands against a row of the node's content - one marked with
    /// <see cref="CanvasNode.InputSocketProperty"/> or <see cref="CanvasNode.OutputSocketProperty"/> - rather than in its
    /// column. Kept by the node.</summary>
    public Boolean IsOnRow
    {
        get => GetValue<Boolean>(IsOnRowProperty);
        internal set => SetValue(IsOnRowProperty, value);
    }

    public static readonly AdamantiumProperty ShapeProperty = AdamantiumProperty.Register(nameof(Shape),
        typeof(CanvasSocketShape), typeof(CanvasNodePin), new PropertyMetadata(CanvasSocketShape.Circle));

    public static readonly AdamantiumProperty WireThicknessProperty = AdamantiumProperty.Register(nameof(WireThickness),
        typeof(Double), typeof(CanvasNodePin), new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty WireDashProperty = AdamantiumProperty.Register(nameof(WireDash),
        typeof(CanvasWireDash), typeof(CanvasNodePin), new PropertyMetadata(CanvasWireDash.Solid));

    /// <summary>The socket's outline, as the theme draws it.</summary>
    public CanvasSocketShape Shape
    {
        get => GetValue<CanvasSocketShape>(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>How thick a wire leaving this socket is, in world units; 0 leaves the wire its own.</summary>
    public Double WireThickness
    {
        get => GetValue<Double>(WireThicknessProperty);
        set => SetValue(WireThicknessProperty, value);
    }

    /// <summary>How a wire leaving this socket is broken up.</summary>
    public CanvasWireDash WireDash
    {
        get => GetValue<CanvasWireDash>(WireDashProperty);
        set => SetValue(WireDashProperty, value);
    }

    /// <summary>What flows through this socket. Empty means anything.</summary>
    public String Kind
    {
        get => GetValue<String>(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Whether a wire may run between this socket and another, as far as WHAT FLOWS is concerned. One of them
    /// saying nothing is a yes: a graph that has never been told about types wires up as it always did.</summary>
    public Boolean Fits(CanvasNodePin other)
    {
        if (other == null) return false;
        if (String.IsNullOrEmpty(Kind) || String.IsNullOrEmpty(other.Kind)) return true;

        return String.Equals(Kind, other.Kind, StringComparison.Ordinal);
    }

    /// <summary>What the socket is called, beside it.</summary>
    public String Name
    {
        get => GetValue<String>(NameProperty);
        set => SetValue(NameProperty, value);
    }

    /// <summary>Which side it sits on: an input is on the left and takes a connection, an output is on the right and
    /// gives one.</summary>
    public Boolean IsInput
    {
        get => GetValue<Boolean>(IsInputProperty);
        set => SetValue(IsInputProperty, value);
    }

    /// <summary>The color of the socket - its ring always, and its middle once something is docked. Null takes the
    /// node's own, which is what an editor with only one kind of connection wants.</summary>
    public Brush Color
    {
        get => GetValue<Brush>(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>Whether anything is docked here. False leaves the socket hollow - a ring with the node showing through
    /// it - and true fills it in.</summary>
    public Boolean IsConnected
    {
        get => GetValue<Boolean>(IsConnectedProperty);
        set => SetValue(IsConnectedProperty, value);
    }

    /// <summary>What paints the INSIDE of the socket: the color when something is docked, and nothing at all when the
    /// socket is empty. Derived from <see cref="Color"/> and <see cref="IsConnected"/> - setting it directly is
    /// overwritten by the next change to either.</summary>
    public Brush Fill
    {
        get => GetValue<Brush>(FillProperty);
        private set => SetValue(FillProperty, value);
    }

    private static void OnLookChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is CanvasNodePin pin) pin.Fill = pin.IsConnected ? pin.Color : null;
    }
}
