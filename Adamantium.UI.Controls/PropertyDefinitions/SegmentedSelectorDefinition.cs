using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A choice from a few, all in sight as the segments of a <see cref="SegmentedControl"/>: those of the list, or
/// written in an <see cref="PropertyDefinition.EditorTemplate"/> with <see cref="SelectorDefinition.ValuePath"/> naming each one's value.</summary>
public class SegmentedSelectorDefinition : SelectorDefinition
{
    private DataTemplate _editor;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Segments() });

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not SegmentedControl segments)
        {
            return;
        }

        if (ItemTemplate != null)
        {
            segments.ItemTemplate = ItemTemplate;
        }

        if (GetChoices() is { } choices)
        {
            segments.ItemsSource = choices;
        }

        ShowIn(segments, value);
    }

    protected internal override object ReadEditor(IUIComponent editor) => ReadFrom(editor as SegmentedControl);
}
