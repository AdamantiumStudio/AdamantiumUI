using Adamantium.Mathematics;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A group of a section's lines under a heading across the whole width, folded and opened by it. Bound to a
/// flag, the heading has a switch, and with it off the lines are not shown. A group in a group is a foldable line of it.
/// </summary>
public class GroupDefinition : CompositeDefinition
{
    /// <summary>A color shown beside the heading; null for none.</summary>
    public static readonly AdamantiumProperty SwatchProperty = AdamantiumProperty.Register(nameof(Swatch),
        typeof(Color?), typeof(GroupDefinition), new PropertyMetadata(null, OnWordsChanged));

    private DataTemplate _editor;
    private bool? _metOn;

    public Color? Swatch
    {
        get => GetValue<Color?>(SwatchProperty);
        set => SetValue(SwatchProperty, value);
    }

    protected internal override bool EditsWhole => Binding != null;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Switch() });

    /// <summary>Whether it is a group in another: a line of it that folds.</summary>
    internal bool IsNested
    {
        get
        {
            for (var parent = AsWritten.LogicalParent; parent is PropertyDefinition; parent = parent.LogicalParent)
            {
                if (parent is GroupDefinition) return true;
            }

            return false;
        }
    }

    internal override int LinesDepth => IsNested ? 1 : 0;

    internal override bool ShowsLines(object value) => value is not false;

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not ToggleButton toggle) return;

        toggle.IsThreeState = value is not bool;
        toggle.IsChecked = value as bool?;
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as ToggleButton)?.IsChecked;

    // Switched on or off since the row last read it: the lines come or go.
    protected internal override void MeetValue(object value)
    {
        var on = ShowsLines(value);
        var changed = _metOn is { } met && met != on;
        _metOn = on;
        if (changed) Relayout();
    }
}
