using Adamantium.UI.Core;

namespace Adamantium.UI.Controls;

/// <summary>A property that holds other properties: a vector, a color, a nested object. It has no value of its own -
/// it opens.</summary>
public class CompositeDefinition : PropertyDefinition
{
    /// <summary>A short line shown beside the name while it is folded, so the value is readable without opening it:
    /// <c>(12, 0, 4)</c>. Optional.</summary>
    public static readonly AdamantiumProperty SummaryProperty = AdamantiumProperty.Register(nameof(Summary),
        typeof(String), typeof(CompositeDefinition), new PropertyMetadata(null, OnWordsChanged));

    public static readonly AdamantiumProperty IsExpandedProperty = AdamantiumProperty.Register(nameof(IsExpanded),
        typeof(bool), typeof(CompositeDefinition), new PropertyMetadata(false));

    public String Summary
    {
        get => GetValue<String>(SummaryProperty);
        set => SetValue(SummaryProperty, value);
    }

    /// <summary>Whether the children are shown. Lives on the DEFINITION rather than on the row, so folding survives the
    /// row being rebuilt - and so a view-model can state it.</summary>
    public bool IsExpanded
    {
        get => GetValue<bool>(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>How many steps its lines are indented from its own.</summary>
    internal virtual int LinesDepth => 1;

    /// <summary>Whether its lines are shown, while it is open, with <paramref name="value"/> held.</summary>
    internal virtual bool ShowsLines(object value) => true;
}
