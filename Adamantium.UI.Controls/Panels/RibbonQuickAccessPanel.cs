using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Panels;

/// <summary>The items host of a <see cref="RibbonQuickAccess"/>: lays out as many commands as fit and hands the rest to
/// the bar to offer under its chevron.</summary>
public class RibbonQuickAccessPanel : OverflowPanel
{
    private RibbonQuickAccess Owner => this.GetLogicalAncestors().OfType<RibbonQuickAccess>().FirstOrDefault();

    /// <summary>How much width the buttons may take: the caption hands the bar an Auto column (infinity), so the limit
    /// has to come from its own MaxWidth. The chevron's width is reserved always, as the template gives it a column of
    /// that width.</summary>
    protected override double Budget(double available, double wanted)
    {
        var owner = Owner;
        if (owner == null) return available;

        if (double.IsPositiveInfinity(available) && owner.MaxWidth > 0 && !double.IsPositiveInfinity(owner.MaxWidth))
        {
            available = owner.MaxWidth;
        }

        return double.IsPositiveInfinity(available)
            ? available
            : Math.Max(0, available - owner.OverflowButtonWidth);
    }

    protected override void PublishOverflow(IReadOnlyList<object> hidden) => Owner?.SetOverflow(hidden);
}
