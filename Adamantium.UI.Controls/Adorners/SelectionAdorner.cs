using System;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls.Adorners;

/// <summary>A selection frame, drawn just inside the adorned element's bounds so an element touching the window edge does
/// not lose it off-window. No corner handles: nothing is dragged by its corners.</summary>
public class SelectionAdorner : Adorner
{
    private const double FrameThickness = 4;

    public SelectionAdorner(IUIComponent adornedElement) : base(adornedElement)
    {
    }

    /// <summary>Frame color. Default a designer blue.</summary>
    public Brush Stroke { get; set; } = new SolidColorBrush(Colors.CornflowerBlue);

    // The theme's SelectionAdorner template wraps the whole element; the stage sizes it to the adorned bounds.
    public override bool FillsAdornedBounds => true;

    protected override void OnRender(IDrawingContext context)
    {
        if (Template != null) return;   // a themed template draws the frame - this OnRender is the no-theme fallback

        // Inset the frame by half the stroke so the whole 4px line sits within the bounds (never clipped at a window edge).
        var b = AdornedBounds;
        var half = FrameThickness / 2.0;
        var frame = new Rect(b.X + half, b.Y + half,
            Math.Max(0, b.Width - FrameThickness), Math.Max(0, b.Height - FrameThickness));
        var session = context.ForControl(this);
        var pen = new Pen(Stroke, FrameThickness);

        // Outlined frame (transparent fill = outline only).
        session.DrawRectangle(Brushes.Transparent, frame, pen);
    }
}
