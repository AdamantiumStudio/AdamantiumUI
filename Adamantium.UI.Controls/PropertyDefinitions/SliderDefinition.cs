using System.Globalization;
using Adamantium.Localization;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>A number picked by eye: over the whole of its line, its name and its value above a rail with a handle, and,
/// where it has them, words under the rail. For a number typed as often as it is moved, a
/// <see cref="NumericDefinition"/>.</summary>
public class SliderDefinition : PropertyDefinition
{
    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(double), typeof(SliderDefinition), new PropertyMetadata(0.0));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(double), typeof(SliderDefinition), new PropertyMetadata(100.0));

    public static readonly AdamantiumProperty StepProperty = AdamantiumProperty.Register(nameof(Step),
        typeof(double), typeof(SliderDefinition), new PropertyMetadata(1.0));

    public static readonly AdamantiumProperty DecimalsProperty = AdamantiumProperty.Register(nameof(Decimals),
        typeof(int), typeof(SliderDefinition), new PropertyMetadata(3));

    public static readonly AdamantiumProperty RailProperty = AdamantiumProperty.Register(nameof(Rail),
        typeof(Brush), typeof(SliderDefinition), new PropertyMetadata(null));

    public static readonly AdamantiumProperty MarksProperty = AdamantiumProperty.Register(nameof(Marks),
        typeof(string), typeof(SliderDefinition), new PropertyMetadata(null, OnWordsChanged));

    public static readonly AdamantiumProperty ValueConverterProperty = AdamantiumProperty.Register(
        nameof(ValueConverter), typeof(IValueConverter), typeof(SliderDefinition),
        new PropertyMetadata(null, OnWordsChanged));

    private DataTemplate editor;
    private DataTemplate display;

    static SliderDefinition()
    {
        SpansRowProperty.OverrideMetadata(typeof(SliderDefinition), new PropertyMetadata(true));
    }

    /// <summary>The value at the start of the rail.</summary>
    public double Minimum
    {
        get => GetValue<double>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>The value at the end of the rail.</summary>
    public double Maximum
    {
        get => GetValue<double>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>What the handle and the arrow keys move the value by; nought for no steps.</summary>
    public double Step
    {
        get => GetValue<double>(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <summary>How many decimals of the value are shown; the property has its own precision.</summary>
    public int Decimals
    {
        get => GetValue<int>(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    /// <summary>What the rail is painted with - the colors the value goes through; null for the theme's own, filled up
    /// to the handle.</summary>
    public Brush Rail
    {
        get => GetValue<Brush>(RailProperty);
        set => SetValue(RailProperty, value);
    }

    /// <summary>Words under the rail with spaces between, as far apart as each other: the first at its start, the last
    /// at its end; null for none.</summary>
    public string Marks
    {
        get => GetValue<string>(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    /// <summary>Makes the text of the value out of it - a time of day of a number of hours; null for the
    /// number.</summary>
    public IValueConverter ValueConverter
    {
        get => GetValue<IValueConverter>(ValueConverterProperty);
        set => SetValue(ValueConverterProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate =>
        editor ??= new DataTemplate(MakeEditor);

    /// <summary>A read-only number: the same, its handle still.</summary>
    protected internal override DataTemplate DefaultValueTemplate =>
        display ??= new DataTemplate(MakeDisplay);

    protected internal override string TextOf(object value)
    {
        if (value is not IConvertible number || number.GetTypeCode() is < TypeCode.SByte or > TypeCode.Decimal)
            return base.TextOf(value);

        if (ValueConverter is { } converter)
            return converter.Convert(value, typeof(string), null, Languages.Culture)?.ToString();

        return NumberOf(number).ToString(Decimals > 0 ? "0." + new string('#', Decimals) : "0", Languages.Culture);
    }

    protected internal override void PrepareEditor(IUIComponent editor, object value) =>
        (editor as SliderEditor)?.Show(this, value);

    protected internal override object ReadEditor(IUIComponent editor) => (editor as SliderEditor)?.Slider.Value;

    internal static double NumberOf(IConvertible value) => Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private static TemplateResult MakeEditor() => new() { RootComponent = new SliderEditor() };

    private TemplateResult MakeDisplay()
    {
        var shown = new SliderEditor { IsEnabled = false, Definition = this };
        var result = new TemplateResult { RootComponent = shown };
        result.AddBinding(shown, nameof(SliderEditor.Value), new Binding { Mode = BindingMode.OneWay });
        return result;
    }
}
