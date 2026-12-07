using Adamantium.UI.Core;

namespace Adamantium.UI.Rendering.Retained;

/// <summary>The box around the shapes waiting for the next flush.</summary>
internal struct PendingArea
{
    private double _left, _top, _right, _bottom;
    private bool _any;

    public void Add(Rect bounds)
    {
        if (!_any)
        {
            _left = bounds.X; _top = bounds.Y; _right = bounds.Right; _bottom = bounds.Bottom;
            _any = true;
            return;
        }

        if (bounds.X < _left) _left = bounds.X;
        if (bounds.Y < _top) _top = bounds.Y;
        if (bounds.Right > _right) _right = bounds.Right;
        if (bounds.Bottom > _bottom) _bottom = bounds.Bottom;
    }

    public readonly bool Overlaps(Rect bounds)
        => _any && bounds.X < _right && _left < bounds.Right && bounds.Y < _bottom && _top < bounds.Bottom;
}
