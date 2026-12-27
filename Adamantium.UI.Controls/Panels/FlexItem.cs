using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Panels;

/// <summary>A child of a <see cref="FlexPanel"/> with what it asks of the line and the length it got.</summary>
internal sealed class FlexItem(IMeasurableComponent element, int index, double basis, double minLength, int priority, double grow)
{
    public IMeasurableComponent Element => element;

    public int Index => index;

    public double Basis => basis;

    public double MinLength => minLength;

    public int Priority => priority;

    public double Grow => grow;

    public double Length { get; set; }
}
