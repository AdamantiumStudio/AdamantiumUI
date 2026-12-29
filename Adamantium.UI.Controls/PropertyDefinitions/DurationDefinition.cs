using Adamantium.Localization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A length of time - <see cref="TimeSpan"/> - in a <see cref="DurationField"/>, the parts
/// <see cref="Parts"/> names, between <see cref="Minimum"/> and <see cref="Maximum"/>.</summary>
public class DurationDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty PartsProperty = AdamantiumProperty.Register(nameof(Parts),
        typeof(DurationParts), typeof(DurationDefinition),
        new PropertyMetadata(DurationParts.Hours | DurationParts.Minutes | DurationParts.Seconds, OnPartsChanged));

    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(TimeSpan), typeof(DurationDefinition), new PropertyMetadata(-TimeSpan.MaxValue));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(TimeSpan), typeof(DurationDefinition), new PropertyMetadata(TimeSpan.MaxValue));

    /// <summary>The word that follows the days in the line's text, its tip among them; the theme says it in the
    /// application's language.</summary>
    public static readonly AdamantiumProperty DayUnitProperty = AdamantiumProperty.Register(nameof(DayUnit),
        typeof(String), typeof(DurationDefinition), new PropertyMetadata(null));

    public String DayUnit
    {
        get => GetValue<String>(DayUnitProperty);
        set => SetValue(DayUnitProperty, value);
    }

    private DataTemplate _editor;
    private DataTemplate _display;

    /// <summary>Which parts are shown and edited, as in <see cref="DurationField.Parts"/>.</summary>
    public DurationParts Parts
    {
        get => GetValue<DurationParts>(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    public TimeSpan Minimum
    {
        get => GetValue<TimeSpan>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public TimeSpan Maximum
    {
        get => GetValue<TimeSpan>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Duration() });

    protected internal override DataTemplate DefaultValueTemplate =>
        _display ??= DateTimeValues.DurationTemplate(() => Parts);

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is not DurationField field) return;

        field.Parts = Parts;
        field.Minimum = Minimum;
        field.Maximum = Maximum;
        field.Value = value as TimeSpan?;
    }

    protected internal override object ReadEditor(IUIComponent editor)
    {
        var field = editor as DurationField;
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
            if (!DateTimeValues.TryParseDuration(text, Parts, Languages.Culture, current as TimeSpan?, out var length))
            {
                value = null;
                return false;
            }

            edited = length;
        }

        return base.TryConvert(edited, target, out value);
    }

    protected internal override bool TryReadDefault(Type target, out object value)
    {
        if (DefaultValue is string text && !string.IsNullOrWhiteSpace(text))
        {
            value = null;
            return DateTimeValues.TryParseDuration(text, Parts, System.Globalization.CultureInfo.InvariantCulture, null,
                       out var length) &&
                   base.TryConvert(length, target, out value);
        }

        return base.TryReadDefault(target, out value);
    }

    protected internal override String TextOf(object value)
    {
        return value is TimeSpan length
            ? DateTimeValues.DurationLine(length, Parts, DayUnit, Languages.Culture)
            : base.TextOf(value);
    }

    protected internal override String AutomationTextOf(object value) => value == null ? null : TextOf(value);

    private static void OnPartsChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not DurationDefinition definition) return;

        definition._display = null;
        definition.Relayout();
    }
}
