using System;
using System.Globalization;
using Adamantium.Core.TypeParsing;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A value typed as markup writes it - "4, 0, 4, 0" for a thickness - and read by the type's own parser, the one
/// markup uses (<see cref="TypeParserAttribute"/>); text that does not parse is refused.</summary>
public abstract class MarkupTextDefinition : PropertyDefinition
{
    private DataTemplate _editor;

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Field() });

    protected internal override bool EditorCanShowNothing => true;

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is TextBox box) box.Text = value == null ? string.Empty : TextOf(value);
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as TextBox)?.Text;

    /// <summary>A number as markup writes it, whatever the machine's culture: the parser reads it back the same way.</summary>
    protected static string WriteNumber(double value) => value.ToString(CultureInfo.InvariantCulture);

    protected internal override bool TryConvert(object edited, Type target, out object value)
    {
        value = edited;
        if (edited is not string text || target == null) return base.TryConvert(edited, target, out value);

        try
        {
            value = TypeParser.Parse(text, target);
            return value != null;
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException or IndexOutOfRangeException
                                      or InvalidOperationException)
        {
            return false;
        }
    }
}
