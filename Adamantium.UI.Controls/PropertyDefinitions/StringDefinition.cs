using Adamantium.Graphics.Fonts;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>Text. The plain case, and the one everything else is measured against.</summary>
public class StringDefinition : PropertyDefinition
{
    /// <summary>Whether the text runs over several lines - a note rather than a name: Enter starts a new line, long lines
    /// wrap, and the field shows a few lines however short the text is.</summary>
    public static readonly AdamantiumProperty IsMultilineProperty = AdamantiumProperty.Register(nameof(IsMultiline),
        typeof(bool), typeof(StringDefinition), new PropertyMetadata(false));

    private DataTemplate _editor;
    private DataTemplate _noteEditor;

    public bool IsMultiline
    {
        get => GetValue<bool>(IsMultilineProperty);
        set => SetValue(IsMultilineProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate => IsMultiline
        ? _noteEditor ??= new DataTemplate(() => new TemplateResult { RootComponent = Note() })
        : _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Field() });

    private static TextBox Note()
    {
        var field = PropertyEditors.Field();
        field.AcceptsReturn = true;
        field.TextWrapping = TextWrapping.WrapByWords;
        field.MinLines = 3;
        return field;
    }

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is TextBox box) box.Text = value?.ToString() ?? String.Empty;
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as TextBox)?.Text;
}
