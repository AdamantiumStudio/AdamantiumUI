using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Panels;

/// <summary>A row of commands that shows as many as fit and hands the rest to its owner, which offers them in a
/// menu.</summary>
public abstract class OverflowPanel : Panel
{
    private List<object> _published;
    private readonly Dictionary<IMeasurableComponent, double> _naturalWidth = new();

    /// <summary>How much width the commands may take of <paramref name="available"/>, when all of them together want
    /// <paramref name="wanted"/>. It must not depend on whether the menu's button is shown now: the answer decides
    /// that, and the row would flicker.</summary>
    protected abstract double Budget(double available, double wanted);

    /// <summary>Tells the owner which items had no room; called only when they change.</summary>
    protected abstract void PublishOverflow(IReadOnlyList<object> hidden);

    protected override Size<double> MeasureOverride(Size<double> availableSize)
    {
        double width = 0, height = 0;
        var overflow = new List<object>();
        Forget();

        var wanted = Children.Sum(child => NaturalWidth(child, availableSize.Height));
        var budget = Budget(availableSize.Width, wanted);

        foreach (var child in Children)
        {
            var childWidth = _naturalWidth[child];
            if (child.Visibility == Visibility.Visible)
            {
                height = Math.Max(height, child.DesiredSize.Height);
            }

            if (!double.IsPositiveInfinity(budget) && width + childWidth > budget)
            {
                overflow.Add(ItemOf(child));
                child.Visibility = Visibility.Collapsed;
                continue;
            }

            child.Visibility = Visibility.Visible;
            width += childWidth;
        }

        // Publishing is a write, and a write from inside layout asks for another pass - only a changed set is worth it.
        // A new panel - a template's change - publishes its first set whatever it is: the owner still has the last one's.
        if (_published == null || !overflow.SequenceEqual(_published))
        {
            _published = overflow;
            PublishOverflow(overflow);
        }

        return new Size<double>(width, height);
    }

    protected override Size<double> ArrangeOverride(Size<double> finalSize)
    {
        double x = 0;
        foreach (var child in Children)
        {
            if (child.Visibility != Visibility.Visible)
            {
                continue;
            }

            var width = child.DesiredSize.Width;
            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        return new Size<double>(x, finalSize.Height);
    }

    private object ItemOf(IUIComponent container)
    {
        // The item, not its container: the menu draws it through its own template, and a container has one place.
        var index = ItemsOwner?.ItemContainerGenerator.IndexFromContainer(container) ?? -1;
        return index >= 0 && index < ItemsOwner.Items.Count ? ItemsOwner.Items[index] : container;
    }

    private double NaturalWidth(IMeasurableComponent child, double height)
    {
        // A collapsed one measures to zero, so the width it had while it was still in the row is remembered: what decides
        // who fits must not be produced BY that decision, or the last command flickers in and out for ever.
        if (child.Visibility == Visibility.Collapsed && _naturalWidth.TryGetValue(child, out var remembered))
        {
            return remembered;
        }

        child.Measure(new Size<double>(double.PositiveInfinity, height));
        var width = child.DesiredSize.Width;
        _naturalWidth[child] = width;
        return width;
    }

    private void Forget()
    {
        if (_naturalWidth.Count <= Children.Count) return;

        foreach (var gone in _naturalWidth.Keys.Where(x => !Children.Contains(x)).ToList())
        {
            _naturalWidth.Remove(gone);
        }
    }
}
