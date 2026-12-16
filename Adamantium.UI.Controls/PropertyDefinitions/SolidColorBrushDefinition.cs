using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A <see cref="SolidColorBrush"/> edited with the color swatch: a color picked puts a new brush in the property,
/// and the one it held, which others may hold too, stays as it was.</summary>
public class SolidColorBrushDefinition : PropertyDefinition
{
    private DataTemplate _editor;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Swatch() });

    // A swatch showing nothing is still a swatch to press: putting ONE color on several objects that disagree is what the
    // line is for. It must not show a color none of them holds, which is what IsIndeterminate says.
    protected internal override bool EditorCanShowNothing => true;

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not ColorPickerButton swatch) return;

        swatch.IsIndeterminate = value is not SolidColorBrush;

        if (value is SolidColorBrush brush) swatch.SelectedColor = brush.Color;
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as ColorPickerButton)?.SelectedColor;

    // What the line shows of a brush is its COLOR, so that is what "the same" means here: two brushes of one color
    // differ in nothing anybody can see.
    protected internal override bool SameValue(object left, object right) =>
        left is SolidColorBrush first && right is SolidColorBrush second
            ? first.Color == second.Color
            : base.SameValue(left, right);

    // As strong as the brush held, which the swatch does not show - unless that one was not seen at all.
    protected internal override bool TryConvert(object edited, Type target, object current, out object value)
    {
        if (edited is Color color)
        {
            value = new SolidColorBrush(color, current is SolidColorBrush { Opacity: > 0 } held ? held.Opacity : 1);
            return true;
        }

        return base.TryConvert(edited, target, current, out value);
    }
}
