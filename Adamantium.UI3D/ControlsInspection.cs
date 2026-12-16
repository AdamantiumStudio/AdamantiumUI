using Adamantium.UI.Controls.Adorners;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI3D;

/// <summary>The scene's controls looked into: the hovered and the chosen framed in the decorations of their plates, as a
/// window's designer frames them (<see cref="AdornerLayer"/>).</summary>
internal sealed class ControlsInspection(IDispatcher dispatcher) : IControlsInspection
{
    private volatile bool _isPicking;
    private volatile IUIComponent _hovered;
    private volatile IUIComponent _chosen;

    /// <inheritdoc />
    public bool IsPicking
    {
        get => _isPicking;
        set
        {
            _isPicking = value;
            if (!value)
            {
                Hover(null);
            }
        }
    }

    /// <inheritdoc />
    public IUIComponent Hovered => _hovered;

    /// <inheritdoc />
    public IUIComponent Chosen => _chosen;

    /// <inheritdoc />
    public event EventHandler ChosenChanged;

    /// <inheritdoc />
    public void Choose(IUIComponent control) => dispatcher.Post(() => Take(control));

    /// <inheritdoc />
    public void Hover(IUIComponent control) => dispatcher.Post(() => Frame(control));

    // The hover frame moved to the control, or taken down for null.
    private void Frame(IUIComponent control)
    {
        var hovered = _hovered;
        if (ReferenceEquals(control, hovered))
        {
            return;
        }

        FrameIn(hovered, layer => layer.SetHover(null));
        _hovered = control;
        FrameIn(control, layer => layer.SetHover(control));
    }

    // The selection frame moved to the control, or taken down for null; told.
    private void Take(IUIComponent control)
    {
        var chosen = _chosen;
        if (ReferenceEquals(control, chosen))
        {
            return;
        }

        // The hover frame put again once the choice is framed: the layer draws none over what it has selected.
        var hovered = _hovered;
        Frame(null);
        FrameIn(chosen, layer => layer.SetSelection(null));
        _chosen = control;
        FrameIn(control, layer => layer.SetSelection([control]));
        Frame(hovered);
        ChosenChanged?.Invoke(this, EventArgs.Empty);
    }

    // The decorations of the plate the control stands in, changed; a control no plate holds any more has none.
    private static void FrameIn(IUIComponent control, Action<AdornerLayer> change)
    {
        if (control != null && IAdornerHost.TryFind(control, out var host))
        {
            change(host.AdornerLayer);
        }
    }
}
