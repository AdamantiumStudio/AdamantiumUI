using Adamantium.Localization;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A date, a time or both, in the picker for the parts <see cref="Format"/> names. What is picked goes back as
/// the type the property holds, each object's own offset or kind preserved.</summary>
public class DateTimeDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty FormatProperty = AdamantiumProperty.Register(nameof(Format),
        typeof(DateTimeFieldFormat?), typeof(DateTimeDefinition), new PropertyMetadata(null, OnFormatChanged));

    public static readonly AdamantiumProperty CustomFormatProperty = AdamantiumProperty.Register(nameof(CustomFormat),
        typeof(String), typeof(DateTimeDefinition), new PropertyMetadata(null, OnFormatChanged));

    private readonly Dictionary<DateTimeFieldFormat, DataTemplate> _editors = new();
    private DataTemplate _display;
    private DateTimeFieldFormat _built = DateTimeFieldFormat.ShortDateTime;

    /// <summary>Which parts are shown and edited, as in <see cref="DateTimeField.Format"/>. Unset, the short date for a
    /// <see cref="DateOnly"/>, the short time for a <see cref="TimeOnly"/>, both otherwise.</summary>
    public DateTimeFieldFormat? Format
    {
        get => GetValue<DateTimeFieldFormat?>(FormatProperty);
        set => SetValue(FormatProperty, value);
    }

    /// <summary>A .NET date and time pattern used when <see cref="Format"/> is <see cref="DateTimeFieldFormat.Custom"/>.</summary>
    public String CustomFormat
    {
        get => GetValue<String>(CustomFormatProperty);
        set => SetValue(CustomFormatProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate
    {
        get
        {
            var format = Format ?? _built;
            if (_editors.TryGetValue(format, out var editor)) return editor;

            editor = new DataTemplate(() => new TemplateResult
            {
                RootComponent = PropertyEditors.Picker(DateTimeValues.PickerFor(format, CustomFormat))
            });
            _editors[format] = editor;
            return editor;
        }
    }

    protected internal override void Meet(Type valueType)
    {
        if (valueType != null && DateTimeValues.IsDate(valueType)) _built = DateTimeValues.FormatFor(valueType);
    }

    protected internal override DataTemplate DefaultValueTemplate =>
        _display ??= new DataTemplate(() =>
        {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var result = new TemplateResult { RootComponent = text };
            result.AddBinding(text, "Text", new Binding { Mode = BindingMode.OneWay, Converter = ValueText });
            return result;
        });

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is DateTimeField field) field.Value = DateTimeValues.ToDateTime(value);
    }

    protected internal override object ReadEditor(IUIComponent editor)
    {
        var field = editor as DateTimeField;
        field?.FinishTyping();
        return field?.Value;
    }

    protected internal sealed override bool TryConvert(object edited, Type target, out object value) =>
        TryConvert(edited, target, null, out value);

    protected internal override bool TryConvert(object edited, Type target, object current, out object value)
    {
        if (edited is string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return base.TryConvert(null, target, out value);

            if (!DateTimeValues.TryParseMoment(text, FormatOf(current), CustomFormat, Languages.Culture, current, out var read))
            {
                value = null;
                return false;
            }

            edited = read;
        }

        if (edited is DateTime { Kind: DateTimeKind.Unspecified } clock)
        {
            value = DateTimeValues.InFrameOf(clock, current);
            return true;
        }

        if (edited is DateTime or DateTimeOffset)
        {
            value = edited;
            return true;
        }

        return base.TryConvert(edited, target, out value);
    }

    protected internal override bool SameAsDefault(object value, object fallback) =>
        value is not null && DateTimeValues.AsMoment(fallback) is { } moment ? DateTimeValues.SameInstant(value, moment)
        : value is not null && DateTimeValues.ToDateTime(value) is { } clock && DateTimeValues.ToDateTime(fallback) is { } said
            ? clock == said
            : SameValue(value, fallback);

    protected internal override bool IsMetInManyWays(object fallback) => DateTimeValues.ToDateTime(fallback) != null;

    protected internal override bool TryReadDefault(Type target, out object value)
    {
        if (DefaultValue is string text && !string.IsNullOrWhiteSpace(text))
        {
            value = null;
            return DateTimeValues.TryParseMoment(text, FormatOf(null), CustomFormat,
                       System.Globalization.CultureInfo.InvariantCulture, null,
                       out var read) && TryConvert(read, target, null, out value);
        }

        return base.TryReadDefault(target, out value);
    }

    protected internal override bool SameValue(object left, object right) =>
        left is DateTimeOffset first && right is DateTimeOffset second ? first.EqualsExact(second)
        : left is DateTime a && right is DateTime b ? a.Kind == b.Kind && a == b
        : left?.GetType() != right?.GetType() && DateTimeValues.AsMoment(left) == null && DateTimeValues.AsMoment(right) == null
          && DateTimeValues.ToDateTime(left) is { } x && DateTimeValues.ToDateTime(right) is { } y
            ? x == y
            : base.SameValue(left, right);

    protected internal override String TextOf(object value) =>
        DateTimeValues.Text(value, FormatOf(value), CustomFormat, Languages.Culture);

    protected internal override String AutomationTextOf(object value) => value == null ? null : TextOf(value);

    private DateTimeFieldFormat FormatOf(object value) =>
        Format ?? (value != null ? DateTimeValues.FormatFor(value.GetType()) : _built);

    private static void OnFormatChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not DateTimeDefinition definition) return;

        definition._editors.Clear();
        definition._display = null;
        definition.Relayout();
    }
}
