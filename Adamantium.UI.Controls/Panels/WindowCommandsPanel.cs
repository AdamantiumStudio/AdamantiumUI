using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Panels;

/// <summary>The items host of a caption's right commands: lays out as many as the <see cref="TitleBar"/> has room for
/// and hands it the rest to offer under its "..." button.</summary>
public class WindowCommandsPanel : OverflowPanel
{
    private TitleBar Owner => this.GetVisualAncestors().OfType<TitleBar>().FirstOrDefault();

    protected override double Budget(double available, double wanted)
    {
        var owner = Owner;
        if (owner == null) return available;

        var room = Math.Min(available, owner.RightCommandsRoom);
        return wanted <= room ? double.PositiveInfinity : Math.Max(0, room - owner.OverflowButtonWidth);
    }

    protected override void PublishOverflow(IReadOnlyList<object> hidden) => Owner?.SetOverflow(hidden);
}
