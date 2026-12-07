using Adamantium.ProceduralGeometry;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Controls;

/// <summary>The themed card hosting tooltip content (a string or an element), shown by
/// <see cref="ToolTipService"/>.</summary>
public class ToolTip : ContentControl
{
    // One card, shared: what it shows is each element's own tip in turn.
    internal override bool ShowsLentContent => true;

    static ToolTip()
    {
        FontSizeProperty.OverrideMetadata(typeof(ToolTip),
            new PropertyMetadata(12.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ToolTipAutomationPeer(this);
}
